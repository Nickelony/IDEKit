using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>
/// Finds the groups that the layout moved since a docking library last showed it, so the layout decides
/// where they stand.
/// </summary>
/// <remarks>
/// The place of a group is its area and its path through the splits of that area. Both snapshots are cut
/// down to the groups that stand in both, so a group that the layout gained or lost does not move the groups beside it.
/// </remarks>
internal static class DockingMoveDetector
{
	internal static HashSet<string> FindMoved(DockingSnapshot before, DockingSnapshot now)
	{
		HashSet<string> beforeIds = GroupIds(before);
		HashSet<string> nowIds = GroupIds(now);
		HashSet<string> notShared = [.. beforeIds.Except(nowIds), .. nowIds.Except(beforeIds)];

		Dictionary<string, string> then = Places(before, notShared);
		Dictionary<string, string> current = Places(now, notShared);

		return [.. current.Where(pair => then.TryGetValue(pair.Key, out string? place) && place != pair.Value).Select(static pair => pair.Key)];
	}

	private static HashSet<string> GroupIds(DockingSnapshot snapshot) =>
		[.. Areas(snapshot).SelectMany(static area => Groups(area.Root)).Select(static group => group.Id)];

	private static IEnumerable<DockingAreaSnapshot> Areas(DockingSnapshot snapshot) => [snapshot.Main, .. snapshot.Floating];

	private static IEnumerable<EditorGroup> Groups(DockingNodeSnapshot node)
	{
		if (node.Pane is { Group: { } group })
		{
			yield return group;
		}
		else if (node.Children is { } children)
		{
			foreach (EditorGroup nested in children.SelectMany(Groups))
				yield return nested;
		}
	}

	private static Dictionary<string, string> Places(DockingSnapshot snapshot, HashSet<string> removed)
	{
		Dictionary<string, string> places = [];

		foreach (DockingAreaSnapshot area in Areas(snapshot))
		{
			if (ToNode(area.Root) is { } node && DockingArrangementTree.Without(node, removed) is { } root)
				Walk(root, area.Area?.Id ?? string.Empty, places);
		}

		return places;
	}

	private static EditorArrangementNode? ToNode(DockingNodeSnapshot node)
	{
		if (node.Pane is { } pane)
			return pane.Group is { } group ? new EditorArrangementNode { GroupId = group.Id } : null;

		if (node.Children is not { } children || node.Orientation is not { } orientation)
			return null;

		return new EditorArrangementNode { Orientation = orientation, Children = [.. children.Select(ToNode).OfType<EditorArrangementNode>()] };
	}

	// Records the path of each group: the index among the parts of every split on the way down. A split that stands in a split of its own
	// orientation counts as part of it, because the layout holds no such nesting.
	private static void Walk(EditorArrangementNode node, string path, Dictionary<string, string> places)
	{
		if (node.GroupId is { } id)
		{
			places[id] = path;
			return;
		}

		EditorSplitOrientation orientation = node.Orientation ?? EditorSplitOrientation.Columns;
		EditorArrangementNode[] parts = [.. Parts(node, orientation)];

		for (int i = 0; i < parts.Length; i++)
			Walk(parts[i], $"{path}/{(orientation == EditorSplitOrientation.Columns ? 'c' : 'r')}{i}", places);
	}

	private static IEnumerable<EditorArrangementNode> Parts(EditorArrangementNode split, EditorSplitOrientation orientation)
	{
		foreach (EditorArrangementNode child in split.Children ?? [])
		{
			if (child.Children is not null && child.Orientation == orientation)
			{
				foreach (EditorArrangementNode nested in Parts(child, orientation))
					yield return nested;
			}
			else
			{
				yield return child;
			}
		}
	}
}
