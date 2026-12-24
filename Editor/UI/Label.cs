namespace Collaborator.EditorTools.UI;

/// <summary>
/// The label used throughout this library: shows text as written. The engine's label renders
/// anything that looks like HTML, and most of what is shown here was written by someone else.
/// </summary>
public sealed class Label : Editor.Label
{
	public Label( string text, Widget parent ) : base( UiStyle.Literal( text ), parent )
	{
	}

	public new string Text
	{
		get => base.Text;
		set => base.Text = UiStyle.Literal( value );
	}
}
