using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Collaborator.EditorTools.Net;

/// <summary>
/// Talks to one Collaborator server over HTTP (docs/http-api.md). Every call runs off the main
/// thread and returns the envelope's <c>result</c>; failures throw <see cref="CollabException"/>
/// with the server's error code. Safe to use from any thread.
/// </summary>
public sealed class CollabClient
{
	// Redirects are never followed: a request body can hold a server key or device code, which would be
	// sent on to wherever the redirect points.
	private static readonly HttpClient Http = new( new SocketsHttpHandler
	{
		AllowAutoRedirect = false,
		PooledConnectionLifetime = TimeSpan.FromMinutes( 5 ),
		AutomaticDecompression = DecompressionMethods.All,
	} )
	{ Timeout = TimeSpan.FromSeconds( 20 ) };

	/// <summary>Long-lived requests (the event stream) must not hit the normal timeout.</summary>
	internal static readonly HttpClient StreamHttp = new( new SocketsHttpHandler
	{
		AllowAutoRedirect = false,
		PooledConnectionLifetime = TimeSpan.FromMinutes( 30 ),
	} )
	{ Timeout = Timeout.InfiniteTimeSpan };

	public string BaseUrl { get; }
	public string Token { get; set; }

	/// <summary>The editor's agent session, sent as <c>X-Collab-Agent</c> so calls count as heartbeats.</summary>
	public string AgentId { get; set; }

	/// <summary>Notices the server attached to the last responses (unread blockers, breaking changes).</summary>
	public event Action<List<string>> Notices;

	public CollabClient( string baseUrl, string token = null )
	{
		BaseUrl = baseUrl.TrimEnd( '/' );
		Token = token;
	}

	/// <summary>
	/// Turns what a person typed (<c>mcp.example.com</c>, <c>192.168.1.5:8080</c>, a full URL) into
	/// a base URL. HTTPS, except that plain HTTP is allowed when the person wrote it and the address
	/// is local (<see cref="IsLocalAddress"/>): the access key travels with every request.
	/// </summary>
	public static string NormalizeAddress( string input )
	{
		var text = (input ?? "").Trim().TrimEnd( '/' );
		if ( text.Length == 0 )
			return null;
		if ( !text.Contains( "://" ) )
			text = "https://" + text;
		if ( !Uri.TryCreate( text, UriKind.Absolute, out var uri ) || (uri.Scheme != "https" && uri.Scheme != "http") )
			return null;
		if ( uri.Scheme == "http" && !IsLocalAddress( uri.Host ) )
			return null;
		var path = uri.AbsolutePath.TrimEnd( '/' );
		return $"{uri.Scheme}://{uri.Authority}{path}";
	}

	/// <summary>
	/// Localhost, or an IP address that isn't reachable over the internet: loopback, private,
	/// link-local, or shared address space (100.64.0.0/10, used by Tailscale).
	/// </summary>
	public static bool IsLocalAddress( string host )
	{
		if ( host == "localhost" )
			return true;
		if ( !IPAddress.TryParse( host.Trim( '[', ']' ), out var ip ) )
			return false;
		if ( ip.IsIPv4MappedToIPv6 )
			ip = ip.MapToIPv4();
		if ( IPAddress.IsLoopback( ip ) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal )
			return true;
		if ( ip.AddressFamily != AddressFamily.InterNetwork )
			return false;
		var b = ip.GetAddressBytes();
		return b[0] == 10
			|| (b[0] == 172 && b[1] is >= 16 and <= 31)
			|| (b[0] == 192 && b[1] == 168)
			|| (b[0] == 169 && b[1] == 254)
			|| (b[0] == 100 && b[1] is >= 64 and <= 127);
	}

	// ------------------------------------------------------------------ requests

	public Task<T> GetAsync<T>( string path, CancellationToken cancel = default )
		=> SendAsync<T>( HttpMethod.Get, path, null, cancel );

	public Task<T> PostAsync<T>( string path, object body, CancellationToken cancel = default )
		=> SendAsync<T>( HttpMethod.Post, path, body ?? new { }, cancel );

	/// <summary>Calls a tool over HTTP: <c>POST /api/tools/&lt;name&gt;</c> with the tool's arguments.</summary>
	public Task<T> ToolAsync<T>( string tool, object args = null, CancellationToken cancel = default )
		=> SendAsync<T>( HttpMethod.Post, $"/api/tools/{tool}", args ?? new { }, cancel );

	private async Task<T> SendAsync<T>( HttpMethod method, string path, object body, CancellationToken cancel )
	{
		using var request = new HttpRequestMessage( method, BaseUrl + path );
		Authorize( request );
		if ( body is not null )
			request.Content = new StringContent( CollabJson.Serialize( body ), Encoding.UTF8, "application/json" );

		HttpResponseMessage response;
		try
		{
			response = await Http.SendAsync( request, cancel ).ConfigureAwait( false );
		}
		catch ( OperationCanceledException ) when ( !cancel.IsCancellationRequested )
		{
			throw new CollabException( "timeout", "The server did not answer in time.", 0 );
		}
		catch ( HttpRequestException e )
		{
			throw new CollabException( "network", $"Can't reach the server ({e.GetBaseException().Message}).", 0 );
		}

		using ( response )
		{
			if ( (int)response.StatusCode is >= 300 and < 400 )
				throw new CollabException( "redirect", $"This address redirects to {response.Headers.Location?.ToString() ?? "another one"}. Use the server's own address.", (int)response.StatusCode );
			var text = await response.Content.ReadAsStringAsync( cancel ).ConfigureAwait( false );
			return Unwrap<T>( response.StatusCode, text );
		}
	}

	internal void Authorize( HttpRequestMessage request )
	{
		if ( !string.IsNullOrEmpty( Token ) )
			request.Headers.Authorization = new AuthenticationHeaderValue( "Bearer", Token );
		if ( !string.IsNullOrEmpty( AgentId ) )
			request.Headers.TryAddWithoutValidation( "X-Collab-Agent", AgentId );
		request.Headers.TryAddWithoutValidation( "X-Collab-Client", "sbox-editor" );
	}

	/// <summary>Reads the <c>{ ok, result, error, notices }</c> envelope.</summary>
	private T Unwrap<T>( HttpStatusCode status, string text )
	{
		JsonDocument doc;
		try
		{
			doc = JsonDocument.Parse( string.IsNullOrWhiteSpace( text ) ? "{}" : text );
		}
		catch ( JsonException )
		{
			// A proxy error page, or not a Collaborator server at all.
			var code = (int)status;
			throw new CollabException( code >= 500 ? "internal" : "bad_response",
				code is >= 200 and < 300 ? "The server's answer was not understood. Is this a Collaborator server?" : $"The server answered HTTP {code}.", code );
		}

		using ( doc )
		{
			var root = doc.RootElement;
			var ok = root.ValueKind == JsonValueKind.Object && root.TryGetProperty( "ok", out var okProp ) && okProp.ValueKind == JsonValueKind.True;

			if ( root.ValueKind == JsonValueKind.Object && root.TryGetProperty( "notices", out var notices ) && notices.ValueKind == JsonValueKind.Array && notices.GetArrayLength() > 0 )
			{
				var list = notices.EnumerateArray().Where( n => n.ValueKind == JsonValueKind.String ).Select( n => n.GetString() ).ToList();
				if ( list.Count > 0 )
					Notices?.Invoke( list );
			}

			if ( ok && (int)status < 400 )
			{
				if ( !root.TryGetProperty( "result", out var result ) )
					return default;
				try
				{
					return CollabJson.Deserialize<T>( result );
				}
				catch ( JsonException e )
				{
					throw new CollabException( "bad_response", $"Unexpected answer from the server: {e.Message}", (int)status );
				}
			}

			var errorCode = "error";
			var message = $"The server answered HTTP {(int)status}.";
			JsonElement details = default;
			if ( root.ValueKind == JsonValueKind.Object && root.TryGetProperty( "error", out var error ) && error.ValueKind == JsonValueKind.Object )
			{
				if ( error.TryGetProperty( "code", out var c ) && c.ValueKind == JsonValueKind.String )
					errorCode = c.GetString();
				if ( error.TryGetProperty( "message", out var m ) && m.ValueKind == JsonValueKind.String )
					message = m.GetString();
				if ( error.TryGetProperty( "details", out var d ) )
					details = d.Clone();
			}
			throw new CollabException( errorCode, message, (int)status, details );
		}
	}
}
