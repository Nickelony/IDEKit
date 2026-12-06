namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// What a source adds to the row of an item without changing the item: a kind that colors the row, a short badge
/// and a tooltip.
/// </summary>
/// <remarks>
/// <para>
/// The status of a version control system, the problems of a file and the entries that a filter dims are decorations.
/// A decoration of an item comes with its descriptor, and a decoration source supplies one for a key and changes
/// it without a reload of the items.
/// </para>
/// <para>
/// The record compares every member by value, so two decorations are equal when all their members are equal.
/// </para>
/// </remarks>
public sealed record TreeListDecoration
{
	/// <summary>The decoration of a dimmed row, which carries no badge and no tooltip and does not propagate.</summary>
	public static TreeListDecoration Dimmed { get; } = new() { Kind = TreeListDecorationKind.Dimmed };

	/// <summary>What the decoration makes of the row.</summary>
	public TreeListDecorationKind Kind { get; init; }

	/// <summary>
	/// A short text at the right edge of the row, such as a letter of a status, or <see langword="null"/> for none.
	/// </summary>
	public string? Badge { get; init; }

	/// <summary>
	/// A line that the tooltip of the row adds below the tooltip of its item, or <see langword="null"/> for none.
	/// </summary>
	public string? Tooltip { get; init; }

	/// <summary>
	/// Whether the rows above the item show its kind, so a folder tells that something inside it is decorated;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// Only the kind travels: the badge and the tooltip stay with the item, and a decoration whose
	/// <see cref="Kind"/> is <see cref="TreeListDecorationKind.None"/> propagates nothing.
	/// </remarks>
	public bool PropagateKindToAncestors { get; init; }
}
