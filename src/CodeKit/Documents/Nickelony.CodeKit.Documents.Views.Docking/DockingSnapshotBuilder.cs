using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>Turns an editor layout into the snapshot that a docking library is made to show.</summary>
internal static class DockingSnapshotBuilder
{
	internal static DockingSnapshot Build(EditorLayout layout, DockingMap map)
	{
		return new DockingSnapshot
		{
			Main = BuildArea(layout.MainArea, map),
			Floating = [.. layout.FloatingAreas.Select(area => BuildArea(area, map))],
			ActiveGroup = layout.ActiveGroup,
			ActivePaneKey = map.KeyOf(layout.ActiveGroup),
		};
	}

	private static DockingAreaSnapshot BuildArea(EditorArea area, DockingMap map)
	{
		return new DockingAreaSnapshot
		{
			Key = area.IsFloating ? map.KeyOf(area) : null,
			Area = area,
			Root = BuildNode(area.Root, map),
			Bounds = area.Bounds,
			IsMaximized = area.IsMaximized,
		};
	}

	private static DockingNodeSnapshot BuildNode(EditorLayoutNode node, DockingMap map)
	{
		if (node is EditorSplit split)
		{
			return new DockingNodeSnapshot
			{
				Orientation = split.Orientation,
				Children = [.. split.Children.Select(child => BuildNode(child, map))],
				Sizes = [.. split.Sizes],
			};
		}

		var group = (EditorGroup)node;

		return new DockingNodeSnapshot
		{
			Pane = new DockingPaneSnapshot
			{
				Key = map.KeyOf(group),
				Group = group,
				Tabs = [.. group.Tabs.Select(tab => new DockingTabSnapshot { Key = map.KeyOf(tab), Tab = tab })],
				ActiveIndex = group.ActiveTab is { } active ? IndexOf(group, active) : -1,
			},
		};
	}

	internal static int IndexOf(EditorGroup group, EditorTab tab)
	{
		for (int i = 0; i < group.Tabs.Count; i++)
		{
			if (ReferenceEquals(group.Tabs[i], tab))
				return i;
		}

		return -1;
	}
}
