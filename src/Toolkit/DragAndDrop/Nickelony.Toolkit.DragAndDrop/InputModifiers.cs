namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>The modifier keys held during a click, a key press or a drag.</summary>
[Flags]
public enum InputModifiers
{
	/// <summary>No modifier is held.</summary>
	None = 0,

	/// <summary>
	/// The Control key; on macOS the adapters report the Command key here for selection and Option for copying.
	/// </summary>
	Control = 1,

	/// <summary>The Shift key.</summary>
	Shift = 2,

	/// <summary>The Alt key, which is Option on macOS.</summary>
	Alt = 4,

	/// <summary>The Windows key on Windows, the Super key on Linux and the Control key on macOS.</summary>
	Meta = 8,
}
