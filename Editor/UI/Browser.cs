using Collaborator.EditorTools.Session;

namespace Collaborator.EditorTools.UI;

/// <summary>
/// Opens web links in the system browser. Links come from the server and teammates, and the shell
/// would just as happily run a program or open a network share, so anything but http(s) is refused.
/// </summary>
public static class Browser
{
	public static void Open( string url )
	{
		if ( WebAddress( url ) is not { } address )
		{
			if ( !string.IsNullOrEmpty( url ) )
				CollabSession.SetStatus( "That link isn't a web address, so it wasn't opened.", Theme.Yellow );
			return;
		}
		try
		{
			System.Diagnostics.Process.Start( new System.Diagnostics.ProcessStartInfo( address ) { UseShellExecute = true } );
		}
		catch ( Exception e )
		{
			CollabSession.SetStatus( $"Couldn't open the browser: {e.Message}", Theme.Red );
		}
	}

	/// <summary>The escaped http(s) address, or null when <paramref name="url"/> is anything else.</summary>
	internal static string WebAddress( string url )
		=> Uri.TryCreate( url, UriKind.Absolute, out var uri ) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri.AbsoluteUri : null;
}
