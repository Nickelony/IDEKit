namespace Nickelony.Toolkit.ColorPicker;

/// <summary>Classifies what the user did on a swatch of a <c>ColorSwatchGrid</c>.</summary>
/// <remarks>
/// The enum can grow as the grid offers another gesture on a swatch, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum ColorSwatchActionKind
{
	/// <summary>
	/// The user chose the swatch with a click or the space key, so the picker takes its color; an empty slot
	/// of an editable palette takes the live color instead.
	/// </summary>
	Choose = 0,

	/// <summary>
	/// The user asked to store the live color in the slot, with Ctrl and a click or Ctrl and Enter; the grid raises it
	/// for any palette, and a picker applies it only when the palette is editable.
	/// </summary>
	Assign = 1,

	/// <summary>
	/// The user asked to empty the slot with the delete key; the grid raises it for any palette, and a picker applies it
	/// only when the palette is editable.
	/// </summary>
	Clear = 2,

	/// <summary>
	/// The user chose the swatch for good with a double click or the enter key, so the picker takes its color
	/// and commits it.
	/// </summary>
	/// <remarks>
	/// On an empty slot, an editable palette
	/// stores the live color, and nothing is committed. A picker in a popup, or one with an uncommitted change,
	/// takes Enter itself: the grid raises <see cref="Choose"/> instead, and the picker then commits,
	/// also after an empty slot stored the live color.
	/// </remarks>
	Commit = 3,
}
