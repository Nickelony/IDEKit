namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>
/// Holds the operations on the nodes of an area's arrangement that keep it normal: no split inside a split
/// of its orientation and no split of one child.
/// </summary>
internal static class EditorTree
{
	// Two shares that differ by less than this are the same share, so a splitter that reports every pixel raises nothing.
	internal const double SizeTolerance = 1e-6;

	internal static IEnumerable<EditorGroup> EnumerateGroups(EditorLayoutNode node)
	{
		if (node is EditorSplit split)
		{
			foreach (EditorLayoutNode child in split.ChildList)
			{
				foreach (EditorGroup group in EnumerateGroups(child))
					yield return group;
			}
		}
		else if (node is EditorGroup leaf)
		{
			yield return leaf;
		}
	}

	internal static EditorSplitOrientation OrientationOf(EditorSplitKind kind) =>
		kind is EditorSplitKind.Right or EditorSplitKind.Left ? EditorSplitOrientation.Columns : EditorSplitOrientation.Rows;

	internal static bool IsAfter(EditorSplitKind kind) => kind is EditorSplitKind.Right or EditorSplitKind.Down;

	// Points a node at an area as its root, together with every group below it.
	internal static EditorLayoutNode Adopt(EditorArea area, EditorLayoutNode root)
	{
		root.Parent = null;

		foreach (EditorGroup group in EnumerateGroups(root))
			group.Area = area;

		return root;
	}

	// Builds the nodes of a checked arrangement node over the groups that the lookup names, joining a split into its parent of the same orientation.
	internal static EditorLayoutNode Build(EditorArrangementNode node, Func<string, EditorGroup> findGroup)
	{
		if (node.GroupId is { } id)
		{
			EditorGroup group = findGroup(id);

			group.Parent = null;

			return group;
		}

		if (node.Children is not { } children || node.Orientation is not { } orientation)
			throw new InvalidOperationException("The arrangement was not checked.");

		IReadOnlyList<double> shares = node.Sizes is { } sizes ? Normalize(sizes) : [.. children.Select(_ => 1.0 / children.Count)];
		var split = new EditorSplit(orientation);

		for (int i = 0; i < children.Count; i++)
		{
			EditorLayoutNode child = Build(children[i], findGroup);

			if (child is EditorSplit inner && inner.Orientation == split.Orientation)
			{
				for (int j = 0; j < inner.ChildList.Count; j++)
				{
					split.ChildList.Add(inner.ChildList[j]);
					split.SizeList.Add(shares[i] * inner.SizeList[j]);
				}
			}
			else
			{
				split.ChildList.Add(child);
				split.SizeList.Add(shares[i]);
			}
		}

		foreach (EditorLayoutNode child in split.ChildList)
			child.Parent = split;

		return split;
	}

	// Puts a node where another stood, in the slot and with the share of the old one.
	internal static void Replace(EditorArea area, EditorLayoutNode old, EditorLayoutNode replacement)
	{
		EditorSplit? parent = old.Parent;

		replacement.Parent = parent;

		if (parent is null)
			area.Root = replacement;
		else
			parent.ChildList[parent.ChildList.IndexOf(old)] = replacement;
	}

	// Puts a node beside a group on the side the kind names. The group splits its share with the node when its parent has the orientation,
	// and otherwise a new split of two takes the group's place.
	internal static void InsertBeside(EditorArea area, EditorGroup target, EditorLayoutNode node, EditorSplitKind kind)
	{
		EditorSplitOrientation orientation = OrientationOf(kind);
		bool isAfter = IsAfter(kind);

		if (target.Parent is { } parent && parent.Orientation == orientation)
		{
			int index = parent.ChildList.IndexOf(target);
			double half = parent.SizeList[index] / 2;
			int place = isAfter ? index + 1 : index;

			parent.SizeList[index] = half;

			parent.ChildList.Insert(place, node);
			parent.SizeList.Insert(place, half);

			node.Parent = parent;
			return;
		}

		var split = new EditorSplit(orientation);

		Replace(area, target, split);

		split.ChildList.AddRange(isAfter ? [target, node] : [node, target]);
		split.SizeList.AddRange([0.5, 0.5]);

		target.Parent = split;
		node.Parent = split;
	}

	// Takes a node out of its split, which gives its share to the other children in proportion to theirs. The node must not be the root of its area.
	internal static void Remove(EditorArea area, EditorLayoutNode node)
	{
		EditorSplit parent = node.Parent ?? throw new InvalidOperationException("The root of an area has no split to leave.");
		int index = parent.ChildList.IndexOf(node);
		double kept = 1 - parent.SizeList[index];

		parent.ChildList.RemoveAt(index);
		parent.SizeList.RemoveAt(index);

		node.Parent = null;

		for (int i = 0; i < parent.SizeList.Count; i++)
			parent.SizeList[i] /= kept;

		Collapse(area, parent);
	}

	// Replaces a split that was left with one child by that child, which may leave it in a split of its own orientation, and joins the two.
	private static void Collapse(EditorArea area, EditorSplit split)
	{
		if (split.ChildList.Count != 1)
			return;

		EditorLayoutNode only = split.ChildList[0];

		Replace(area, split, only);

		split.ChildList.Clear();
		split.SizeList.Clear();

		split.Parent = null;

		if (only is EditorSplit inner && inner.Parent is { } outer && outer.Orientation == inner.Orientation)
			Flatten(outer, inner);
	}

	// Moves the children of a child split into its parent, which they share the child's share of.
	internal static void Flatten(EditorSplit parent, EditorSplit child)
	{
		int index = parent.ChildList.IndexOf(child);
		double share = parent.SizeList[index];

		parent.ChildList.RemoveAt(index);
		parent.SizeList.RemoveAt(index);

		for (int i = 0; i < child.ChildList.Count; i++)
		{
			parent.ChildList.Insert(index + i, child.ChildList[i]);
			parent.SizeList.Insert(index + i, share * child.SizeList[i]);

			child.ChildList[i].Parent = parent;
		}

		child.ChildList.Clear();
		child.SizeList.Clear();

		child.Parent = null;
	}

	internal static IReadOnlyList<double> Normalize(IReadOnlyList<double> sizes)
	{
		double sum = sizes.Sum();
		return [.. sizes.Select(size => size / sum)];
	}

	internal static bool AreSameSizes(IReadOnlyList<double> left, IReadOnlyList<double> right)
	{
		if (left.Count != right.Count)
			return false;

		for (int i = 0; i < left.Count; i++)
		{
			if (Math.Abs(left[i] - right[i]) >= SizeTolerance)
				return false;
		}

		return true;
	}
}
