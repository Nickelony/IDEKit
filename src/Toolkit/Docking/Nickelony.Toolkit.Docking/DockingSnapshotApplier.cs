using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking;

/// <summary>
/// Applies what a docking library shows to an editor layout through the operations of the layout, so the layout decides
/// what the edit means.
/// </summary>
/// <remarks>
/// <para>
/// The applier classifies each shown document by where its pane stands, moves the tabs
/// that changed pane or place, gives each pane the library made its own group, hands the shape of every area
/// to <see cref="EditorLayout.Arrange(EditorArrangement)"/> in one call, and follows the selected document
/// and the focused pane. It never reads the id of a library element: the <see cref="DockingMap"/> pairs objects.
/// </para>
/// <para>
/// A group or a floating area that the layout gained after the library last drew has no library object yet, and a group
/// that the layout moved since then stands elsewhere in the layout than in the library. The applier keeps
/// both at their place in the layout instead of reading the library's place as the newer one.
/// </para>
/// </remarks>
internal sealed class DockingSnapshotApplier(EditorLayout layout, DockingMap map)
{
	/// <param name="shown">What the library shows.</param>
	/// <param name="synced">
	/// The layout as the library was last made to show it, or <see langword="null"/> before the first time.
	/// </param>
	internal void Apply(DockingSnapshot shown, DockingSnapshot? synced)
	{
		// A pane of a group that the layout removed since the library last drew stands for nothing, and its tabs are where the layout put them.
		HashSet<EditorGroup> inLayout = [.. layout.Groups];

		HashSet<DockingPaneSnapshot> orphaned =
		[
			.. Areas(shown).SelectMany(area => Panes(area.Root)).Where(pane => map.GroupOf(pane.Key) is { } group && !inLayout.Contains(group)),
		];

		map.Prune(layout);

		// A pair is released below for every object the library stopped showing, which leaves a group that the library removed looking like one it
		// never drew, so the groups and areas without a library object are listed first.
		HashSet<EditorGroup> heldGroups = [.. layout.Groups.Where(group => map.KeyOf(group) is null)];
		HashSet<EditorArea> undrawnAreas = [.. layout.FloatingAreas.Where(area => map.KeyOf(area) is null)];

		if (synced is not null)
		{
			HashSet<string> moved = DockingMoveDetector.FindMoved(synced, DockingSnapshotBuilder.Build(layout, map));
			heldGroups.UnionWith(layout.Groups.Where(group => moved.Contains(group.Id)));
		}

		ReleaseUnshown(shown);

		Dictionary<DockingPaneSnapshot, EditorGroup> placed = new(ReferenceEqualityComparer.Instance);
		EditorTab? original = layout.ActiveTab;

		foreach (DockingAreaSnapshot area in Areas(shown))
		{
			foreach (DockingPaneSnapshot pane in Panes(area.Root))
			{
				if (!orphaned.Contains(pane) && PlaceTabs(pane) is { } group)
					placed[pane] = group;
			}
		}

		// A pane that took over the group of another pane, as the pane that a drop made does for a tab that was alone in its group, is the one
		// that stands for the group now. The pane it replaced is empty and has no group.
		foreach ((DockingPaneSnapshot pane, EditorGroup group) in placed.ToArray())
		{
			if (!ReferenceEquals(map.KeyOf(group), pane.Key))
				_ = placed.Remove(pane);
		}

		foreach ((DockingPaneSnapshot pane, EditorGroup group) in placed)
		{
			if (layout.Groups.Contains(group))
				Reorder(pane, group);
		}

		Arrange(shown, placed, heldGroups, undrawnAreas);
		Activate(shown, placed, original);
	}

	private static IEnumerable<DockingAreaSnapshot> Areas(DockingSnapshot snapshot) => [snapshot.Main, .. snapshot.Floating];

	private static IEnumerable<DockingPaneSnapshot> Panes(DockingNodeSnapshot node)
	{
		if (node.Pane is { } pane)
		{
			yield return pane;
		}
		else if (node.Children is { } children)
		{
			foreach (DockingPaneSnapshot nested in children.SelectMany(Panes))
				yield return nested;
		}
	}

	// Drops the pairs of every library object that the library stopped showing, so a pane that went away leaves its group without a pane.
	private void ReleaseUnshown(DockingSnapshot shown)
	{
		HashSet<object> keys = new(ReferenceEqualityComparer.Instance);

		foreach (DockingAreaSnapshot area in Areas(shown))
		{
			if (area.Key is { } window)
				_ = keys.Add(window);

			foreach (DockingPaneSnapshot pane in Panes(area.Root))
			{
				if (pane.Key is { } paneKey)
					_ = keys.Add(paneKey);

				foreach (DockingTabSnapshot tab in pane.Tabs)
				{
					if (tab.Key is { } tabKey)
						_ = keys.Add(tabKey);
				}
			}
		}

		map.ReleaseExcept(keys);
	}

	// Moves the tabs that the library put into a shown pane into its group, and returns the group, which a pane the library made gets from its
	// first tab. The strip order follows in a second pass, so a tab that leaves the group for another pane does not disturb the places.
	private EditorGroup? PlaceTabs(DockingPaneSnapshot pane)
	{
		EditorGroup? group = map.GroupOf(pane.Key);
		int position = 0;

		foreach (DockingTabSnapshot shownTab in pane.Tabs)
		{
			if (map.TabOf(shownTab.Key) is not { IsOpen: true, Group: { } source } tab)
				continue;

			if (group is null)
			{
				// A tab that is alone in its group makes no new group, so the group keeps its identity and takes the new pane.
				group = layout.MoveToNewGroup(tab, source, EditorSplitDirection.Right);

				if (pane.Key is { } key)
					map.Bind(group, key);
			}
			else if (!ReferenceEquals(source, group))
			{
				layout.Move(tab, group, position);
			}

			// A tab that merged into a document the group already showed closed, and takes no place.
			if (tab.IsOpen)
				position++;
		}

		return group;
	}

	// Puts the tabs of a pane in the strip order that the library shows. A tab that the rules keep elsewhere, such as one across the pin border,
	// stays where the rules put it, and the library is repaired afterward.
	private void Reorder(DockingPaneSnapshot pane, EditorGroup group)
	{
		int position = 0;

		foreach (DockingTabSnapshot shownTab in pane.Tabs)
		{
			if (map.TabOf(shownTab.Key) is not { IsOpen: true } tab || !ReferenceEquals(tab.Group, group))
				continue;

			if (DockingSnapshotBuilder.IndexOf(group, tab) != position)
				layout.Move(tab, group, position);

			position++;
		}
	}

	private void Arrange(
		DockingSnapshot shown,
		Dictionary<DockingPaneSnapshot, EditorGroup> placed,
		HashSet<EditorGroup> heldGroups,
		HashSet<EditorArea> undrawnAreas
	)
	{
		HashSet<EditorGroup> live = [.. layout.Groups];
		HashSet<EditorGroup> shownLive = [.. live.Except(heldGroups)];

		EditorArrangement own = layout.Capture().Arrangement;
		List<EditorAreaArrangement> floating = [];
		List<(DockingAreaSnapshot Window, string Id)> created = [];

		foreach (DockingAreaSnapshot window in shown.Floating)
		{
			EditorArea? known = map.AreaOf(window.Key) is { } existing && layout.FloatingAreas.Contains(existing) ? existing : null;
			EditorArrangementNode? root = ToNode(window.Root, placed, shownLive);

			if (known is not null)
				root = DockingArrangementTree.Add(root, area: known, held: heldGroups, live);

			if (root is null)
				continue;

			string id = known?.Id ?? ("dock-" + Guid.NewGuid().ToString("N"));

			if (known is null)
				created.Add((window, id));

			floating.Add(
				new EditorAreaArrangement
				{
					Id = id,
					Root = root,
					Bounds = window.Bounds,
					IsMaximized = window.IsMaximized,
				}
			);
		}

		// An area that the layout gained after the library last drew has no window, so the layout's own shape stands for it.
		foreach (EditorAreaArrangement entry in own.Floating)
		{
			if (layout.FloatingAreas.FirstOrDefault(area => area.Id == entry.Id) is { } area && undrawnAreas.Contains(area))
				floating.Add(entry);
		}

		EditorArrangementNode mainRoot = MainRoot(shown, placed, heldGroups, live, shownLive, own: own.Main.Root, floating);

		layout.Arrange(new EditorArrangement { Main = own.Main with { Root = mainRoot }, Floating = floating });

		foreach ((DockingAreaSnapshot window, string id) in created)
		{
			if (window.Key is { } key && layout.FloatingAreas.FirstOrDefault(area => area.Id == id) is { } area)
				map.Bind(area, key);
		}
	}

	// The main area shows what the library shows in it. A library that shows no known pane there, such as one whose only dock moved into a window,
	// leaves the groups of the layout that no window shows, or an empty group when there are none, because the main area always holds a group.
	private EditorArrangementNode MainRoot(
		DockingSnapshot shown,
		Dictionary<DockingPaneSnapshot, EditorGroup> placed,
		HashSet<EditorGroup> heldGroups,
		HashSet<EditorGroup> live,
		HashSet<EditorGroup> shownLive,
		EditorArrangementNode own,
		List<EditorAreaArrangement> floating
	)
	{
		if (ToNode(shown.Main.Root, placed, shownLive) is { } root)
			return DockingArrangementTree.Add(root, area: layout.MainArea, held: heldGroups, live) ?? root;

		HashSet<string> floated = [.. floating.SelectMany(static area => DockingArrangementTree.GroupIds(area.Root))];

		return DockingArrangementTree.Without(own, floated) ?? new EditorArrangementNode { GroupId = "dock-" + Guid.NewGuid().ToString("N") };
	}

	// Builds the arrangement node of a shown node. A pane the layout holds no group for drops out, and a split left with one child is that child.
	private static EditorArrangementNode? ToNode(
		DockingNodeSnapshot node,
		Dictionary<DockingPaneSnapshot, EditorGroup> placed,
		HashSet<EditorGroup> live
	)
	{
		if (node.Pane is { } pane)
			return placed.TryGetValue(pane, out EditorGroup? group) && live.Contains(group) ? new EditorArrangementNode { GroupId = group.Id } : null;

		if (node.Children is not { } children || node.Orientation is not { } orientation)
			return null;

		IReadOnlyList<double> shares = DockingNodeSnapshot.NormalizeShares(node.Shares, children.Count);
		List<EditorArrangementNode> kept = [];
		List<double> keptShares = [];

		for (int i = 0; i < children.Count; i++)
		{
			if (ToNode(children[i], placed, live) is { } child)
			{
				kept.Add(child);
				keptShares.Add(shares[i]);
			}
		}

		return kept.Count switch
		{
			0 => null,
			1 => kept[0],

			_ => new EditorArrangementNode
			{
				Orientation = orientation,
				Children = kept,
				Shares = keptShares,
			},
		};
	}

	// The selected document of each pane shows, then the focused pane takes the focus, so the layout ends with the active group the library has.
	// A pane that has no focus shows its document without becoming the active group, so the order of use of the groups stays as it was.
	private void Activate(DockingSnapshot shown, Dictionary<DockingPaneSnapshot, EditorGroup> placed, EditorTab? original)
	{
		DockingPaneSnapshot? focused = placed.Keys.FirstOrDefault(pane => pane.Key is not null && ReferenceEquals(pane.Key, shown.ActivePaneKey));

		foreach ((DockingPaneSnapshot pane, EditorGroup group) in placed)
		{
			if (!ReferenceEquals(pane, focused) && SelectedTab(pane, group) is { } tab && !ReferenceEquals(group.ActiveTab, tab))
				layout.Select(tab);
		}

		if (focused is not null && SelectedTab(focused, placed[focused]) is { } active)
			layout.Activate(active);
		else if (original is { IsOpen: true })
			layout.Activate(original);
	}

	private EditorTab? SelectedTab(DockingPaneSnapshot pane, EditorGroup group)
	{
		EditorTab? tab = pane.ActiveIndex >= 0 && pane.ActiveIndex < pane.Tabs.Count ? map.TabOf(pane.Tabs[pane.ActiveIndex].Key) : null;

		tab ??= group.ActiveTab;

		return tab is { IsOpen: true } && ReferenceEquals(tab.Group, group) ? tab : null;
	}
}
