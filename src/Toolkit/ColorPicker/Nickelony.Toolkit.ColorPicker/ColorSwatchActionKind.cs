namespace Nickelony.Toolkit.ColorPicker;

/// <summary>Classifies what the user did on a swatch of a <c>ColorSwatchGrid</c>.</summary>
public enum ColorSwatchActionKind
{
	/// <summary>
	/// The user chose the swatch with a click or the space key, so the picker takes its color; an empty slot
	/// of an editable palette takes the live color instead.
	/// </summary>
	Choose = 0,

	/// <summary>
	/// The user asked to store the live color in the slot, with Ctrl and a click or Ctrl and Enter, and the palette
	/// is editable.
	/// </summary>
	Assign = 1,

	/// <summary>The user asked to empty the slot with the delete key, and the palette is editable.</summary>
	Clear = 2,

	/// <summary>
	/// The user chose the swatch for good with a double click or the enter key, so the picker takes its color
	/// and commits it.
	/// </summary>
	Commit = 3,
}
