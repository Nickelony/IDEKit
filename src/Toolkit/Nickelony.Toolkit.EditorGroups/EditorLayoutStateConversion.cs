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

	// Gives a state the current names: each value that a file saved under a former name holds moves to its current property, wins over the value
	// of that property, and leaves the former property null. A state that holds no former name is returned as it is, and a null group, tab,
	// area or node, which no restore accepts, is left out of a state that is folded.
	internal static EditorLayoutState FoldFormerNames(EditorLayoutState state)
	{
		if (!HasFormerNames(state))
			return state;

		return state with
		{
			Arrangement = state.Arrangement is { } arrangement ? FoldFormerNames(arrangement) : state.Arrangement,
			Groups = state.Groups is { } groups ? [.. groups.OfType<EditorGroupState>().Select(group => FoldFormerNames(group))] : state.Groups,
		};
	}

	private static bool HasFormerNames(EditorLayoutState state)
	{
		if (state.Arrangement is { } arrangement
			&& (HasFormerNames(arrangement.Main?.Root) || (arrangement.Floating ?? []).Any(area => HasFormerNames(area?.Root))))
		{
			return true;
		}

		return (state.Groups ?? []).Any(group => HasFormerNames(group));
	}

	private static bool HasFormerNames(EditorArrangementNode? node) =>
		node is not null && (node.Sizes is not null || (node.Children ?? []).Any(child => HasFormerNames(child)));

	private static bool HasFormerNames(EditorGroupState? group) =>
		group is not null
		&& (group.ActiveDocument is not null || group.RecentDocuments is not null || (group.Tabs ?? []).Any(static tab => tab?.Document is not null));

	private static EditorArrangement FoldFormerNames(EditorArrangement arrangement)
	{
		EditorAreaArrangement main = arrangement.Main is { } mainArea ? FoldFormerNames(mainArea) : arrangement.Main;

		IReadOnlyList<EditorAreaArrangement> floating =
			arrangement.Floating is { } areas
				? [.. areas.OfType<EditorAreaArrangement>().Select(area => FoldFormerNames(area))]
				: arrangement.Floating;

		return arrangement with { Main = main, Floating = floating };
	}

	private static EditorAreaArrangement FoldFormerNames(EditorAreaArrangement area) =>
		area.Root is { } root ? area with { Root = FoldFormerNames(root) } : area;

	private static EditorArrangementNode FoldFormerNames(EditorArrangementNode node)
	{
		IReadOnlyList<EditorArrangementNode>? children =
			node.Children is { } nodes ? [.. nodes.OfType<EditorArrangementNode>().Select(child => FoldFormerNames(child))] : null;

		return node with { Shares = node.ReadShares(), Sizes = null, Children = children };
	}

	private static EditorGroupState FoldFormerNames(EditorGroupState group) =>
		group with
		{
			Tabs = group.Tabs is { } tabs ? [.. tabs.OfType<EditorTabState>().Select(static tab => tab.FoldLegacy())] : group.Tabs,
			ActiveDocumentUri = group.ReadActiveDocumentUri(),
			RecentDocumentUris = group.ReadRecentDocumentUris(),
			ActiveDocument = null,
			RecentDocuments = null,
		};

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
