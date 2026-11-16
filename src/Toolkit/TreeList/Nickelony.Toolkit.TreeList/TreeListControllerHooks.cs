namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The delegates through which a host tells the controller how its items look and in which order they appear.
/// </summary>
/// <typeparam name="TItem">The type of the items.</typeparam>
public sealed class TreeListControllerHooks<TItem>
{
	/// <summary>
	/// Describes an item for its row; it runs on the controller's thread for each row that an adapter draws.
	/// </summary>
	public required Func<TItem, TreeListItemDescriptor> DescribeItem { get; init; }

	/// <summary>
	/// Orders the children of a node, or <see langword="null"/> to keep the order of the source. The sort is stable.
	/// </summary>
	public Comparison<TItem>? SortComparison { get; init; }
}
