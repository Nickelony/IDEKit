namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// One node of the row structure: an item with its place in the tree and the number of rows its subtree shows.
/// </summary>
internal sealed class RowNode<TItem, TKey>
	where TKey : notnull
{
	internal RowNode(TItem item, TKey key, RowNode<TItem, TKey>? parent, TreeListRowKind kind)
	{
		Item = item;
		Key = key;
		Parent = parent;
		Kind = kind;
		Depth = parent is null ? -1 : parent.Depth + 1;
	}

	internal TItem Item { get; set; }

	/// <summary>
	/// The key of the item; a loading, error or placeholder node holds the key of the node that owns it.
	/// </summary>
	internal TKey Key { get; }

	internal RowNode<TItem, TKey>? Parent { get; }

	internal TreeListRowKind Kind { get; }

	/// <summary>The depth of the node's row; the invisible root is -1.</summary>
	internal int Depth { get; }

	internal bool IsRoot => Parent is null;

	/// <summary>Whether the node left the tree.</summary>
	/// <remarks>
	/// A detached node keeps its parent and index, so a change of its rows is never counted in the ancestors,
	/// whose sizes do not include it.
	/// </remarks>
	internal bool IsDetached { get; set; }

	internal bool IsExpandable { get; set; }

	internal bool IsExpanded { get; set; }

	internal bool AreChildrenLoaded { get; set; }

	internal bool IsLoading { get; set; }

	/// <summary>
	/// Whether the last load ended because the call that started it was canceled, which left the node collapsed, so a call
	/// that waited for that load starts one of its own.
	/// </summary>
	internal bool IsLoadAbandoned { get; set; }

	/// <summary>The children; empty while they are not loaded.</summary>
	internal List<RowNode<TItem, TKey>> Children { get; set; } = [];

	internal FenwickTree ChildSizes { get; set; } = FenwickTree.Empty;

	/// <summary>The number of rows of all children, with their own expanded subtrees.</summary>
	internal int ChildRowCount { get; set; }

	internal int IndexInParent { get; set; }

	/// <summary>
	/// The number of the current load, which rises with each load, so the answer of an older load is dropped.
	/// </summary>
	internal int LoadVersion { get; set; }

	/// <summary>Whether the load of the node counts as one that other answers wait for.</summary>
	internal bool IsLoadCounted { get; set; }

	internal Task LoadTask { get; set; } = Task.CompletedTask;

	internal string? ErrorText { get; set; }

	/// <summary>The number of rows of the node and its expanded subtree; the root has no row of its own.</summary>
	internal int RowCount => (IsRoot ? 0 : 1) + (IsRoot || IsExpanded ? ChildRowCount : 0);
}
