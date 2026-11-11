namespace Nickelony.Toolkit.MessageBox;

/// <summary>The keys a button answers, which a window maps to its default and cancel buttons.</summary>
[Flags]
public enum MessageBoxButtonRoles
{
	/// <summary>The button answers no key.</summary>
	None = 0,

	/// <summary>The button answers Enter.</summary>
	Default = 1,

	/// <summary>The button answers Escape and the close button of the window.</summary>
	Cancel = 2,
}
