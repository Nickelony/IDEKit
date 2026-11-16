#if AVALONIA
namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>Classifies what a person did on a swatch of a <see cref="ColorSwatchGrid"/>.</summary>
public enum ColorSwatchActionKind
{
	/// <summary>
	/// The person chose the swatch with a click or the space key, so the picker takes its color; an empty slot
	/// of an editable palette takes the live color instead.
	/// </summary>
	Choose = 0,

	/// <summary>
	/// The person asked to store the live color in the slot, with Ctrl and a click or Ctrl and Enter, and the palette
	/// is editable.
	/// </summary>
	Assign = 1,

	/// <summary>The person asked to empty the slot with the delete key, and the palette is editable.</summary>
	Clear = 2,

	/// <summary>
	/// The person chose the swatch for good with a double click or the enter key, so the picker takes its color
	/// and commits it.
	/// </summary>
	Commit = 3,
}
