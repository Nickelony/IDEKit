namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The rows that a filter keeps, as a flat list in display order: the nodes whose label matches and the ancestors of those, each with the number
/// of rows of its subtree in the list. The expand state of the nodes is not read or changed, so clearing the filter shows the tree as it was.
/// </summary>
internal sealed class FilteredRowList<TItem, TKey>
	where TKey : notnull
{
	private readonly List<RowNode<TItem, TKey>> _rows = [];
	private readonly List<int> _sizes = [];
	private readonly Dictionary<RowNode<TItem, TKey>, int> _indexes = new(ReferenceEqualityComparer.Instance);

	internal int Count => _rows.Count;

	/// <summary>The index of the first row whose own label matches, or -1 when no row does.</summary>
	internal int FirstMatchIndex { get; private set; } = -1;

	internal RowNode<TItem, TKey> GetNode(int index) => _rows[index];

	/// <summary>Gets the index of a node in the list, or -1 when the filter hides it.</summary>
	internal int IndexOf(RowNode<TItem, TKey> node) => _indexes.GetValueOrDefault(node, -1);

	/// <summary>Gets the number of rows of the node at an index and the rows of its subtree that the filter keeps.</summary>
	internal int GetSubtreeRowCount(int index) => _sizes[index];

	/// <summary>Tells whether the filter keeps a descendant of a node, which the row shows as an expanded node.</summary>
	internal bool HasChildren(RowNode<TItem, TKey> node) => IndexOf(node) is >= 0 and var index && _sizes[index] > 1;

	/// <summary>Rebuilds the list from the nodes that match a text.</summary>
	/// <param name="nodes">The nodes of the tree, whose children the walk loads when the source holds them.</param>
	/// <param name="describe">Describes an item for its label.</param>
	/// <param name="text">The text a label has to contain, ignoring case.</param>
	internal void Build(TreeListNodeTracker<TItem, TKey> nodes, Func<TItem, TreeListItemDescriptor> describe, string text)
	{
		_rows.Clear();
		_sizes.Clear();
		_indexes.Clear();

		FirstMatchIndex = -1;

		foreach (RowNode<TItem, TKey> root in nodes.Tree.Root.Children)
			_ = Visit(node: root, nodes, describe, text);

		for (int index = 0; index < _rows.Count; index++)
			_indexes[_rows[index]] = index;
	}

	private bool Visit(RowNode<TItem, TKey> node, TreeListNodeTracker<TItem, TKey> nodes, Func<TItem, TreeListItemDescriptor> describe, string text)
	{
		if (node.Kind != TreeListRowKind.Item)
			return false;

		int at = _rows.Count;
		bool matches = describe(node.Item).Label.Contains(text, StringComparison.OrdinalIgnoreCase);

		if (matches && FirstMatchIndex < 0)
			FirstMatchIndex = at;

		_rows.Add(node);
		_sizes.Add(0);

		nodes.LoadChildrenQuietly(node);

		foreach (RowNode<TItem, TKey> child in node.Children)
			_ = Visit(node: child, nodes, describe, text);

		if (!matches && _rows.Count == at + 1)
		{
			_rows.RemoveAt(at);
			_sizes.RemoveAt(at);

			return false;
		}

		_sizes[at] = _rows.Count - at;
		return true;
	}
}
