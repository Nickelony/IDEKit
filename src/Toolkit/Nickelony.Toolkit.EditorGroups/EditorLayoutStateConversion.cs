using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.EditorGroups;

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
			Remap(arrangement.Main.Root, KeepIf(isKept)) ?? new EditorArrangementNode { GroupId = FirstGroupId(arrangement.Main.Root) };

		List<EditorAreaArrangement> floating = [];

		foreach (EditorAreaArrangement area in arrangement.Floating)
		{
			if (Remap(area.Root, KeepIf(isKept)) is { } root)
				floating.Add(area with { Root = root });
		}

		return new EditorArrangement { Main = arrangement.Main with { Root = mainRoot }, Floating = floating };
	}

	// Gives the groups of a node the ids that rename answers, and drops the groups it answers no id for and the splits they leave with one child or none.
	internal static EditorArrangementNode? Remap(EditorArrangementNode node, Func<string, string?> rename)
	{
		if (node.GroupId is { } id)
			return rename(id) is { } renamed ? new EditorArrangementNode { GroupId = renamed } : null;

		IReadOnlyList<EditorArrangementNode> children = node.Children ?? [];
		List<EditorArrangementNode> keptChildren = [];
		List<double> keptShares = [];

		for (int i = 0; i < children.Count; i++)
		{
			if (Remap(children[i], rename) is { } child)
			{
				keptChildren.Add(child);
				keptShares.Add(node.ReadShares() is { } shares ? shares[i] : 1);
			}
		}

		return keptChildren.Count switch
		{
			0 => null,
			1 => keptChildren[0],

			_ => new EditorArrangementNode
			{
				Orientation = node.Orientation,
				Children = keptChildren,
				Shares = keptShares,
			},
		};
	}

	// The ids of the groups of a node, in layout order.
	internal static IEnumerable<string> GroupIdsOf(EditorArrangementNode node) =>
		node.GroupId is { } id ? [id] : (node.Children ?? []).SelectMany(GroupIdsOf);

	// Orders the tabs of a saved group from the one shown most recently to the one shown least recently: the tab the group showed first, then the
	// recent documents it names, then the others in strip order.
	internal static List<EditorTab> OrderByUse(IReadOnlyList<EditorTab> tabs, EditorGroupState state, DocumentUriComparer documents)
	{
		List<EditorTab> recent = [];

		foreach (string? text in state.ReadRecentDocumentUris() ?? [])
		{
			if (FindTab(tabs, text, documents) is { } tab && !recent.Contains(tab))
				recent.Add(tab);
		}

		recent.AddRange(tabs.Where(tab => !recent.Contains(tab)));

		EditorTab? active = FindTab(tabs, state.ReadActiveDocumentUri(), documents) ?? recent.FirstOrDefault();

		if (active is not null)
		{
			recent.Remove(active);
			recent.Insert(0, active);
		}

		return recent;
	}

	private static Func<string, string?> KeepIf(Func<string, bool> isKept) => id => isKept(id) ? id : null;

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
				Shares = [.. split.Shares],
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
					DocumentUri = tab.DocumentUri.ToString(),
					IsPinned = tab.IsPinned,
					IsPreview = tab.IsPreview,
				}),
			],

			ActiveDocumentUri = group.ActiveTab?.DocumentUri.ToString(),
			RecentDocumentUris = [.. group.RecentTabs.Select(static tab => tab.DocumentUri.ToString())],
		};
	}

	private static EditorTab? FindTab(IReadOnlyList<EditorTab> tabs, string? text, DocumentUriComparer documents)
	{
		return DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri)
			? tabs.FirstOrDefault(tab => documents.Equals(tab.DocumentUri, documentUri))
			: null;
	}

	private static string FirstGroupId(EditorArrangementNode node) =>
		node.GroupId ?? (node.Children is { Count: > 0 } children ? FirstGroupId(children[0]) : string.Empty);
}
