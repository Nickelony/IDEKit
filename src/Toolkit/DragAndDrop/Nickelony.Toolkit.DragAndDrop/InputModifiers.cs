namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>The modifier keys held during a click, a key press or a drag.</summary>
/// <remarks>
/// The set is closed because a keyboard offers these four modifier roles and the adapters report no other.
/// </remarks>
[Flags]
public enum InputModifiers
{
	/// <summary>No modifier is held.</summary>
	None = 0,

	/// <summary>The modifier of selection and shortcuts: the Control key, and the Command key on macOS.</summary>
	Primary = 1,

	/// <summary>The Shift key.</summary>
	Shift = 2,

	/// <summary>The Alt key, which is Option on macOS.</summary>
	Alt = 4,

	/// <summary>
	/// The other command modifier: the Windows key on Windows, the Super key on Linux and the Control key on macOS.
	/// </summary>
	Secondary = 8,
}
