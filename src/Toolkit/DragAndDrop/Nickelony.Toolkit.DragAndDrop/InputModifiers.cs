namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>The modifier keys held during a click, a key press or a drag.</summary>
[Flags]
public enum InputModifiers
{
	/// <summary>No modifier is held.</summary>
	None = 0,

	/// <summary>
	/// The key that toggles a selection: the Control key, and on macOS the Command key, which the adapters report here.
	/// </summary>
	Primary = 1,

	/// <summary>The Shift key.</summary>
	Shift = 2,

	/// <summary>The Alt key, which is Option on macOS.</summary>
	Alt = 4,

	/// <summary>The Windows key on Windows, the Super key on Linux and the Control key on macOS.</summary>
	Secondary = 8,
}
