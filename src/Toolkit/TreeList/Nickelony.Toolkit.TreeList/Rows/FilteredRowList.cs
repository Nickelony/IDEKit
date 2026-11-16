namespace Nickelony.Toolkit.TreeList;

/// <summary>The rows that a filter keeps, as a flat list in display order.</summary>
/// <remarks>
/// The list holds the nodes whose label matches and their ancestors, each with the number of rows of its subtree
/// in the list. The expand state of the nodes is not read or changed, so clearing the filter shows the tree as it was.
/// </remarks>
internal sealed class FilteredRowList<TItem, TKey>
	where TKey : notnull
{
	private readonly List<RowNode<TItem, TKey>> _rows = [];
	private readonly List<int> _sizes = [];
	private readonly List<IReadOnlyList<MatchRange>> _ranges = [];

	private readonly List<int> _positions = [];
	private readonly List<int> _setSizes = [];

	private readonly Dictionary<RowNode<TItem, TKey>, int> _indexes = new(ReferenceEqualityComparer.Instance);

	internal int Count => _rows.Count;

	/// <summary>The index of the first row whose own label matches, or -1 when no row does.</summary>
	internal int FirstMatchIndex { get; private set; } = -1;

	internal RowNode<TItem, TKey> GetNode(int index) => _rows[index];

	/// <summary>
	/// Returns the characters of the label of a row that the filter matched; none for a row that is kept for the rows
	/// below it.
	/// </summary>
	internal IReadOnlyList<MatchRange> GetMatchRanges(int index) => _ranges[index];

	/// <summary>
	/// Returns the one-based position of the row at an index among the rows that the filter keeps
	/// under the same parent.
	/// </summary>
	internal int GetPositionInSet(int index) => _positions[index];

	/// <summary>Returns the number of rows that the filter keeps under the parent of the row at an index.</summary>
	internal int GetSizeOfSet(int index) => _setSizes[index];

	/// <summary>Returns the index of a node in the list, or -1 when the filter hides it.</summary>
	internal int IndexOf(RowNode<TItem, TKey> node) => _indexes.GetValueOrDefault(node, -1);

	/// <summary>
	/// Returns the number of rows of the node at an index and the rows of its subtree that the filter keeps.
	/// </summary>
	internal int GetSubtreeRowCount(int index) => _sizes[index];

	/// <summary>
	/// Tells whether the filter keeps a descendant of a node, which the row shows as an expanded node.
	/// </summary>
	internal bool HasChildren(RowNode<TItem, TKey> node) => IndexOf(node) is >= 0 and var index && _sizes[index] > 1;

	/// <summary>Rebuilds the list from the nodes that match a text.</summary>
	/// <param name="nodes">The nodes of the tree, whose children the walk loads when the source holds them.</param>
	/// <param name="describe">Describes an item for its label.</param>
	/// <param name="matcher">Matches a label against the filter text.</param>
	internal void Build(TreeListNodeTracker<TItem, TKey> nodes, Func<TItem, TreeListItemDescriptor> describe, TreeListFilterMatcher matcher)
	{
		_rows.Clear();
		_sizes.Clear();
		_ranges.Clear();
		_positions.Clear();
		_setSizes.Clear();
		_indexes.Clear();

		FirstMatchIndex = -1;

		foreach (RowNode<TItem, TKey> root in nodes.Tree.Root.Children)
			_ = Visit(node: root, nodes, describe, matcher);

		for (int index = 0; index < _rows.Count; index++)
			_indexes[_rows[index]] = index;

		CountSiblings();
	}

	// A row that the filter keeps counts only among the rows that the filter keeps under its parent.
	private void CountSiblings()
	{
		Dictionary<RowNode<TItem, TKey>, int> kept = new(ReferenceEqualityComparer.Instance);

		foreach (RowNode<TItem, TKey> row in _rows)
		{
			int position = 1;

			if (row.Parent is { } parent)
			{
				position = kept.GetValueOrDefault(parent) + 1;
				kept[parent] = position;
			}

			_positions.Add(position);
		}

		foreach (RowNode<TItem, TKey> row in _rows)
			_setSizes.Add(row.Parent is { } parent ? kept[parent] : 1);
	}

	private bool Visit(
		RowNode<TItem, TKey> node,
		TreeListNodeTracker<TItem, TKey> nodes,
		Func<TItem, TreeListItemDescriptor> describe,
		TreeListFilterMatcher matcher
	)
	{
		if (node.Kind != TreeListRowKind.Item)
			return false;

		int at = _rows.Count;
		bool matches = matcher.TryMatch(describe(node.Item).Label, out FuzzyMatch match);

		if (matches && FirstMatchIndex < 0)
			FirstMatchIndex = at;

		_rows.Add(node);
		_sizes.Add(0);
		_ranges.Add(matches ? match.LabelRanges : []);

		nodes.LoadChildrenQuietly(node);

		foreach (RowNode<TItem, TKey> child in node.Children)
			_ = Visit(node: child, nodes, describe, matcher);

		if (!matches && _rows.Count == at + 1)
		{
			_rows.RemoveAt(at);
			_sizes.RemoveAt(at);
			_ranges.RemoveAt(at);

			return false;
		}

		_sizes[at] = _rows.Count - at;
		return true;
	}
}
