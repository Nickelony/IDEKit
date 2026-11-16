namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>Converts between the groups of a layout and the plain records of an arrangement and a state.</summary>
internal static class EditorLayoutStateConversion
{
	internal static EditorLayoutState ToState(EditorLayout layout)
	{
		return new()
		{
			Arrangement = ToArrangement(layout),
			Groups = [.. layout.Groups.Select(ToState)],
			ActiveGroupId = layout.ActiveGroup.Id,
		};
	}

	internal static EditorArrangement ToArrangement(EditorLayout layout) =>
		new() { Main = ToArrangement(layout.MainArea), Floating = [.. layout.FloatingAreas.Select(ToArrangement)] };

	// Drops the groups that the predicate rejects, and the splits they leave with one child or none. The main area keeps the first of its groups
	// when none is kept, and a floating area with no group is omitted.
	internal static EditorArrangement Prune(EditorArrangement arrangement, Func<string, bool> isKept)
	{
		EditorArrangementNode mainRoot =
			Prune(arrangement.Main.Root, isKept) ?? new EditorArrangementNode { GroupId = FirstGroupId(arrangement.Main.Root) };

		List<EditorAreaArrangement> floating = [];

		foreach (EditorAreaArrangement area in arrangement.Floating)
		{
			if (Prune(area.Root, isKept) is { } root)
				floating.Add(area with { Root = root });
		}

		return new EditorArrangement { Main = arrangement.Main with { Root = mainRoot }, Floating = floating };
	}

	private static EditorAreaArrangement ToArrangement(EditorArea area)
	{
		return new()
		{
			Id = area.Id,
			Root = ToArrangement(area.Root),
			Bounds = area.Bounds,
			IsMaximized = area.IsMaximized,
		};
	}

	private static EditorArrangementNode ToArrangement(EditorLayoutNode node)
	{
		return node switch
		{
			EditorSplit split => new EditorArrangementNode
			{
				Orientation = split.Orientation,
				Children = [.. split.Children.Select(ToArrangement)],
				Sizes = [.. split.Sizes],
			},

			EditorGroup group => new EditorArrangementNode { GroupId = group.Id },
			_ => throw new InvalidOperationException("A layout node is neither a group nor a split."),
		};
	}

	private static EditorGroupState ToState(EditorGroup group)
	{
		return new()
		{
			Id = group.Id,

			Tabs =
			[
				.. group.Tabs.Select(static tab => new EditorTabState
				{
					Document = tab.DocumentUri.ToString(),
					IsPinned = tab.IsPinned,
					IsPreview = tab.IsPreview,
				}),
			],

			ActiveDocument = group.ActiveTab?.DocumentUri.ToString(),
			RecentDocuments = [.. group.RecentTabs.Select(static tab => tab.DocumentUri.ToString())],
		};
	}

	private static EditorArrangementNode? Prune(EditorArrangementNode node, Func<string, bool> isKept)
	{
		if (node.GroupId is { } id)
			return isKept(id) ? node : null;

		IReadOnlyList<EditorArrangementNode> children = node.Children ?? [];
		List<EditorArrangementNode> keptChildren = [];
		List<double> keptSizes = [];

		for (int i = 0; i < children.Count; i++)
		{
			if (Prune(children[i], isKept) is { } child)
			{
				keptChildren.Add(child);
				keptSizes.Add(node.Sizes is { } sizes ? sizes[i] : 1);
			}
		}

		return keptChildren.Count switch
		{
			0 => null,
			1 => keptChildren[0],
			_ => node with { Children = keptChildren, Sizes = keptSizes },
		};
	}

	private static string FirstGroupId(EditorArrangementNode node) =>
		node.GroupId ?? (node.Children is { Count: > 0 } children ? FirstGroupId(children[0]) : string.Empty);
}
