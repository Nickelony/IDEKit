namespace Nickelony.Toolkit.TreeList;

/// <summary>Specifies what a decoration makes of the row it marks, ordered from the weakest to the strongest.</summary>
/// <remarks>
/// <para>
/// A kind is a named state of the row and not a free color, so each theme gives
/// it a look: <c>TreeListRowElement</c> reads the state, and a key of <c>TreeListResourceKeys</c> holds the text color
/// of the kind. An ancestor row takes the strongest kind that a propagating decoration below it carries.
/// </para>
/// <para>
/// A later kind joins as a new member, so a host never matches the members exhaustively.
/// </para>
/// </remarks>
public enum TreeListDecorationKind
{
	/// <summary>The decoration changes no look of the row, and carries only a badge or a tooltip.</summary>
	None = 0,

	/// <summary>
	/// The row shows muted, as an entry that a filter marks instead of hiding it, such as a file that a version control
	/// system ignores.
	/// </summary>
	Dimmed = 1,
}
