namespace Nickelony.Toolkit.TreeList;

/// <summary>The flattened rows of a tree, in which each node counts the rows of its expanded subtree.</summary>
/// <remarks>
/// The row at an index, the index of a node and a splice of thousands of children cost logarithmic time per level,
/// instead of a rebuild of the whole list.
/// </remarks>
internal sealed class RowTree<TItem, TKey>
	where TKey : notnull
{
	internal RowTree() =>
		Root = new RowNode<TItem, TKey>(item: default!, key: default!, parent: null, kind: TreeListRowKind.Item) { AreChildrenLoaded = true };

	internal RowNode<TItem, TKey> Root { get; }

	internal int Count => Root.ChildRowCount;

	/// <summary>Returns the node whose row is at <paramref name="index"/>.</summary>
	internal RowNode<TItem, TKey> GetNode(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);

		RowNode<TItem, TKey> node = Root;
		int remaining = index;

		while (true)
		{
			int childIndex = node.ChildSizes.Find(remaining, out int before);
			RowNode<TItem, TKey> child = node.Children[childIndex];

			remaining -= before;

			if (remaining == 0)
				return child;

			remaining--;
			node = child;
		}
	}

	/// <summary>
	/// Returns the row index of a node, or -1 when an ancestor is collapsed or the node left the tree.
	/// </summary>
	internal int IndexOf(RowNode<TItem, TKey> node)
	{
		int index = 0;
		RowNode<TItem, TKey> current = node;

		while (current.Parent is { } parent)
		{
			bool attached = !current.IsDetached && current.IndexInParent < parent.Children.Count && parent.Children[current.IndexInParent] == current;

			if (!attached || (!parent.IsRoot && !parent.IsExpanded))
				return -1;

			index += parent.ChildSizes.Prefix(current.IndexInParent) + (parent.IsRoot ? 0 : 1);
			current = parent;
		}

		return current == Root ? index : -1;
	}

	/// <summary>
	/// Returns the node whose row follows the row of <paramref name="node"/>,
	/// or <see langword="null"/> after the last row.
	/// </summary>
	internal static RowNode<TItem, TKey>? Next(RowNode<TItem, TKey> node)
	{
		if (node.IsExpanded && node.Children.Count > 0)
			return node.Children[0];

		RowNode<TItem, TKey> current = node;

		while (current.Parent is { } parent)
		{
			if (current.IndexInParent + 1 < parent.Children.Count)
				return parent.Children[current.IndexInParent + 1];

			current = parent;
		}

		return null;
	}

	/// <summary>Replaces the children of a node and counts the rows they add or remove.</summary>
	internal static void SetChildren(RowNode<TItem, TKey> parent, List<RowNode<TItem, TKey>> children)
	{
		int oldRows = parent.RowCount;
		int[] sizes = new int[children.Count];
		int sum = 0;

		for (int index = 0; index < children.Count; index++)
		{
			children[index].IndexInParent = index;
			sizes[index] = children[index].RowCount;
			sum += sizes[index];
		}

		parent.Children = children;
		parent.AreChildrenLoaded = true;
		parent.ChildSizes = FenwickTree.Build(sizes);
		parent.ChildRowCount = sum;

		Propagate(parent, parent.RowCount - oldRows);
	}

	/// <summary>Forgets the children of a node, so the next expand loads them again.</summary>
	internal static void ClearChildren(RowNode<TItem, TKey> parent)
	{
		SetChildren(parent, []);
		parent.AreChildrenLoaded = false;
	}

	internal static void SetExpanded(RowNode<TItem, TKey> node, bool expanded)
	{
		if (node.IsExpanded == expanded)
			return;

		int oldRows = node.RowCount;
		node.IsExpanded = expanded;
		Propagate(node, node.RowCount - oldRows);
	}

	/// <summary>Inserts one child at an index, which renumbers the siblings after it.</summary>
	internal static void InsertChild(RowNode<TItem, TKey> parent, int index, RowNode<TItem, TKey> child)
	{
		List<RowNode<TItem, TKey>> children = [.. parent.Children];
		children.Insert(index, child);
		SetChildren(parent, children);
	}

	/// <summary>Removes one child, which renumbers the siblings after it.</summary>
	internal static void RemoveChild(RowNode<TItem, TKey> parent, RowNode<TItem, TKey> child)
	{
		List<RowNode<TItem, TKey>> children = [.. parent.Children];
		children.Remove(child);
		SetChildren(parent, children);
	}

	// The row count of a node changed by delta: every ancestor counts it until one is collapsed, because a collapsed ancestor hides the rows below.
	// A detached node is counted by no ancestor, so the walk stops there.
	private static void Propagate(RowNode<TItem, TKey> node, int delta)
	{
		RowNode<TItem, TKey> current = node;

		while (delta != 0 && !current.IsDetached && current.Parent is { } parent)
		{
			parent.ChildSizes.Add(current.IndexInParent, delta);
			parent.ChildRowCount += delta;

			if (!parent.IsRoot && !parent.IsExpanded)
				return;

			current = parent;
		}
	}
}
