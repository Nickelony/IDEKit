using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.Samples;

/// <summary>
/// Moves the open tabs of a layout into the groups and windows that a saved <see cref="EditorLayoutState"/> names,
/// which a host that opens its tabs by other means does after it opened them.
/// </summary>
/// <remarks>
/// A file that a saved group names and that has no open tab leaves its place empty, and a document that stood
/// in several groups keeps its tab in the first one.
/// </remarks>
internal static class SampleLayoutArranger
{
	// Moves the open tabs into the groups that the state lists, in strip order, and hands the shape of the groups and windows to the layout.
	internal static void Arrange(EditorLayout layout, EditorLayoutState state)
	{
		Dictionary<string, EditorGroup> placed = [];
		HashSet<EditorTab> used = [];
		EditorGroup? first = null;

		foreach (EditorGroupState saved in state.Groups)
		{
			List<EditorTab> tabs = [];

			foreach (EditorTabState savedTab in saved.Tabs)
			{
				EditorTab? tab = layout
					.Groups.SelectMany(group => group.Tabs)
					.FirstOrDefault(candidate => !used.Contains(candidate) && candidate.DocumentUri.ToString() == savedTab.Document);

				if (tab is not null && used.Add(tab))
					tabs.Add(tab);
			}

			if (tabs.Count == 0)
				continue;

			EditorGroup target = first is null ? tabs[0].Group! : layout.MoveToNewGroup(tabs[0], first, EditorSplitKind.Right);

			first ??= target;

			for (int index = 1; index < tabs.Count; index++)
				layout.Move(tabs[index], target, index);

			placed[saved.Id] = target;
		}

		if (placed.Count == 0)
			return;

		EditorAreaArrangement[] floating =
		[
			.. state
				.Arrangement.Floating.Select(area =>
					(Area: area, Root: Map(area.Root, id => placed.TryGetValue(id, out EditorGroup? group) ? group.Id : null))
				)
				.Where(pair => pair.Root is not null)
				.Select(pair => new EditorAreaArrangement
				{
					Root = pair.Root!,
					Bounds = pair.Area.Bounds,
					IsMaximized = pair.Area.IsMaximized,
				}),
		];

		// A saved main area that kept no tab leaves the main area as it stands, without the groups that the windows take.
		HashSet<string> taken = [.. floating.SelectMany(area => IdsOf(area.Root))];

		EditorArrangementNode main =
			Map(state.Arrangement.Main.Root, id => placed.TryGetValue(id, out EditorGroup? group) ? group.Id : null)
			?? Map(layout.Capture().Arrangement.Main.Root, id => taken.Contains(id) ? null : id)
			?? new EditorArrangementNode { GroupId = "restored-main" };

		layout.Arrange(
			new EditorArrangement
			{
				Main = new EditorAreaArrangement { Root = main },
				Floating = floating,
			}
		);

		string? active = state.ActiveGroupId is { } id && placed.TryGetValue(id, out EditorGroup? activeGroup) ? activeGroup.Id : null;

		if (active is not null && layout.Groups.FirstOrDefault(group => group.Id == active)?.ActiveTab is { } activeTab)
			layout.Activate(activeTab);
	}

	// Gives the arrangement the ids that the function answers, and drops the groups that it answers no id for.
	private static EditorArrangementNode? Map(EditorArrangementNode node, Func<string, string?> rename)
	{
		if (node.GroupId is { } id)
			return rename(id) is { } renamed ? new EditorArrangementNode { GroupId = renamed } : null;

		List<EditorArrangementNode> children = [];
		List<double> sizes = [];
		IReadOnlyList<EditorArrangementNode> saved = node.Children ?? [];

		for (int i = 0; i < saved.Count; i++)
		{
			if (Map(saved[i], rename) is { } child)
			{
				children.Add(child);
				sizes.Add(node.Sizes is { } shares && i < shares.Count ? shares[i] : 1);
			}
		}

		return children.Count switch
		{
			0 => null,
			1 => children[0],

			_ => new EditorArrangementNode
			{
				Orientation = node.Orientation,
				Children = children,
				Sizes = sizes,
			},
		};
	}

	private static IEnumerable<string> IdsOf(EditorArrangementNode node) => node.GroupId is { } id ? [id] : (node.Children ?? []).SelectMany(IdsOf);
}
