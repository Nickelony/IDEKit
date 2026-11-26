namespace Nickelony.Toolkit.Modal;

/// <summary>The keys a button answers, which a modal maps to its default and cancel buttons.</summary>
[Flags]
public enum ModalButtonRoles
{
	/// <summary>The button answers no key.</summary>
	None = 0,

	/// <summary>The button answers Enter.</summary>
	Default = 1,

	/// <summary>The button answers Escape and the close button of the window.</summary>
	Cancel = 2,
}
