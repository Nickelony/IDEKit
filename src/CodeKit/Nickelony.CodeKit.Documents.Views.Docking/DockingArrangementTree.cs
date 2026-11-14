using Nickelony.CodeKit.Documents.Views.Tabs;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>Edits the arrangement nodes that the applier derives from a docking library.</summary>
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

		IReadOnlyList<double> shares = DockingNodeSnapshot.Shares(node.Sizes, children.Count);
		List<EditorArrangementNode> kept = [];
		List<double> sizes = [];

		for (int i = 0; i < children.Count; i++)
		{
			if (Without(children[i], removed) is { } child)
			{
				kept.Add(child);
				sizes.Add(shares[i]);
			}
		}

		return kept.Count switch
		{
			0 => null,
			1 => kept[0],
			_ => node with { Children = kept, Sizes = sizes },
		};
	}
}
