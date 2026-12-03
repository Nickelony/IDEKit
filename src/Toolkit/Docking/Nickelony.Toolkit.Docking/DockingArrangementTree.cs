using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking;

/// <summary>Edits the arrangement nodes that the applier derives from a docking library.</summary>
/// <remarks>
/// A node derived from the library names the groups that the library shows. A group that the layout holds,
/// because the layout gained or moved it since the library last drew, is left out of that node,
/// so <see cref="Add"/> puts it at its place in the layout beside its nearest neighbor.
/// </remarks>
internal static class DockingArrangementTree
{
	internal static IEnumerable<string> GroupIds(EditorArrangementNode node)
	{
		if (node.GroupId is { } id)
		{
			yield return id;
		}
		else
		{
			foreach (string nested in (node.Children ?? []).SelectMany(GroupIds))
				yield return nested;
		}
	}

	// Takes the named groups out of a node, and returns null when none is left. A split left with one child is that child.
	internal static EditorArrangementNode? Without(EditorArrangementNode node, HashSet<string> removed)
	{
		if (node.GroupId is { } id)
			return removed.Contains(id) ? null : node;

		if (node.Children is not { } children)
			return null;

		IReadOnlyList<double> shares = DockingNodeSnapshot.NormalizeShares(node.Shares, children.Count);
		List<EditorArrangementNode> kept = [];
		List<double> keptShares = [];

		for (int i = 0; i < children.Count; i++)
		{
			if (Without(children[i], removed) is { } child)
			{
				kept.Add(child);
				keptShares.Add(shares[i]);
			}
		}

		return kept.Count switch
		{
			0 => null,
			1 => kept[0],
			_ => node with { Children = kept, Shares = keptShares },
		};
	}

	// Puts each group of the area that is live, is held by the layout and is missing from the node at its place in the layout, in layout order, so
	// a group put back can be the neighbor of the next one.
	internal static EditorArrangementNode? Add(EditorArrangementNode? root, EditorArea area, HashSet<EditorGroup> held, HashSet<EditorGroup> live)
	{
		HashSet<string> present = root is null ? [] : [.. GroupIds(root)];

		foreach (EditorGroup group in area.Groups)
		{
			if (!held.Contains(group) || !live.Contains(group) || present.Contains(group.Id))
				continue;

			var leaf = new EditorArrangementNode { GroupId = group.Id };

			if (root is null)
			{
				root = leaf;
			}
			else if (FindNeighbor(group, present) is { } neighbor)
			{
				root = Insert(root, neighbor, leaf);
			}
			else
			{
				root = new EditorArrangementNode
				{
					Orientation = EditorSplitOrientation.Columns,
					Children = [root, leaf],
					Shares = [present.Count, 1],
				};
			}

			_ = present.Add(group.Id);
		}

		return root;
	}

	// Finds the group beside which a group stands in the layout: the nearest one that the node shows among its siblings, or among the siblings of
	// the splits around it.
	private static (string GroupId, EditorSplitOrientation Orientation, bool IsAfter)? FindNeighbor(EditorGroup group, HashSet<string> present)
	{
		EditorLayoutNode child = group;

		while (child.Parent is { } parent)
		{
			int index = IndexOf(parent.Children, child);

			for (int i = index - 1; i >= 0; i--)
			{
				if (GroupsOf(parent.Children[i]).LastOrDefault(other => present.Contains(other.Id)) is { } before)
					return (before.Id, parent.Orientation, IsAfter: true);
			}

			for (int i = index + 1; i < parent.Children.Count; i++)
			{
				if (GroupsOf(parent.Children[i]).FirstOrDefault(other => present.Contains(other.Id)) is { } after)
					return (after.Id, parent.Orientation, IsAfter: false);
			}

			child = parent;
		}

		return null;
	}

	// Puts a leaf beside a group of a node: as a sibling when the parent of that group has the orientation, and in a new split of the two otherwise.
	private static EditorArrangementNode Insert(
		EditorArrangementNode node,
		(string GroupId, EditorSplitOrientation Orientation, bool IsAfter) neighbor,
		EditorArrangementNode leaf
	)
	{
		if (node.GroupId == neighbor.GroupId)
		{
			return new EditorArrangementNode
			{
				Orientation = neighbor.Orientation,
				Children = neighbor.IsAfter ? [node, leaf] : [leaf, node],
				Shares = [1, 1],
			};
		}

		if (node.Children is not { } children)
			return node;

		IReadOnlyList<double> shares = DockingNodeSnapshot.NormalizeShares(node.Shares, children.Count);
		List<EditorArrangementNode> next = [];
		List<double> nextShares = [];

		for (int i = 0; i < children.Count; i++)
		{
			EditorArrangementNode child = children[i];

			if (child.GroupId == neighbor.GroupId && node.Orientation == neighbor.Orientation)
			{
				next.AddRange(neighbor.IsAfter ? [child, leaf] : [leaf, child]);
				nextShares.AddRange([shares[i] / 2, shares[i] / 2]);
			}
			else
			{
				next.Add(Insert(child, neighbor, leaf));
				nextShares.Add(shares[i]);
			}
		}

		return node with
		{
			Children = next,
			Shares = nextShares,
		};
	}

	private static int IndexOf(IReadOnlyList<EditorLayoutNode> nodes, EditorLayoutNode node)
	{
		for (int i = 0; i < nodes.Count; i++)
		{
			if (ReferenceEquals(nodes[i], node))
				return i;
		}

		return -1;
	}

	private static IEnumerable<EditorGroup> GroupsOf(EditorLayoutNode node)
	{
		if (node is EditorGroup group)
		{
			yield return group;
		}
		else if (node is EditorSplit split)
		{
			foreach (EditorGroup nested in split.Children.SelectMany(GroupsOf))
				yield return nested;
		}
	}
}
