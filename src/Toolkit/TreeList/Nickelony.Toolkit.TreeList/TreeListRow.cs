namespace Nickelony.Toolkit.TreeList;

/// <summary>One visible row of the flattened list, as an adapter draws it.</summary>
/// <param name="Index">The zero-based index of the row.</param>
/// <param name="Key">
/// The key of the item the row belongs to; a loading, error or placeholder row holds the key of its parent,
/// and <see langword="null"/> when the parent is the top level.
/// </param>
/// <param name="Kind">What the row stands for.</param>
/// <param name="Depth">The number of ancestors, which the adapter turns into an indent.</param>
/// <param name="Descriptor">What the row shows.</param>
public sealed record TreeListRow(int Index, object? Key, TreeListRowKind Kind, int Depth, TreeListItemDescriptor Descriptor)
{
	/// <summary>Whether the row shows an expander.</summary>
	public bool IsExpandable { get; init; }

	/// <summary>
	/// The one-based position of the row among the item rows under its parent that the list shows; 0 for a row
	/// that is no item.
	/// </summary>
	/// <remarks>
	/// The list counts the item rows whether or not they are on screen.
	/// </remarks>
	public int PositionInSet { get; init; }

	/// <summary>
	/// The number of item rows under the parent of the row that the list shows; 0 for a row that is no item.
	/// </summary>
	/// <remarks>
	/// The list counts the item rows whether or not they are on screen.
	/// </remarks>
	public int SizeOfSet { get; init; }

	/// <summary>Whether the row is expanded.</summary>
	public bool IsExpanded { get; init; }

	/// <summary>Whether the row is selected.</summary>
	public bool IsSelected { get; init; }

	/// <summary>Whether the row is the current row, which the keyboard acts on.</summary>
	public bool IsCurrent { get; init; }

	/// <summary>The decoration that the row shows, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// The row takes the decoration of the decoration source, else that of the item, else the kind that a propagating
	/// decoration below the row gives it.
	/// </remarks>
	public TreeListDecoration? Decoration { get; init; }

	/// <summary>
	/// The characters of <see cref="TreeListItemDescriptor.Label"/> that the filter matched, in ascending order,
	/// which the tree list draws bold.
	/// </summary>
	/// <remarks>
	/// The list is empty while no text filters, and for a row that stays only because a row below it matches.
	/// </remarks>
	public IReadOnlyList<MatchRange> MatchRanges { get; init; } = [];
}
