using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml;
using AvalonDock;
using AvalonDock.Core;
using AvalonDock.Core.Serialization;
using AvalonDock.Layout;
using AvalonDock.Serializer.Xml;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// Holds the panels of an application as anchorables around the editor area, and saves and restores
/// them through the serializer of AvalonDock.
/// </summary>
/// <remarks>
/// <para>
/// A panel stands on the edge its <see cref="DockedPanel.Side"/>
/// names until the user moves it. The frame is a row of the left pane, the center and the right pane,
/// and the center is a column of the editor area and the bottom pane. With
/// <see cref="EditorAvalonDockPresenterOptions.SpanBottomFullWidth"/> the frame is a column instead: the row of the left
/// pane, the editor area and the right pane above the bottom pane. AvalonDock owns the rest: the user floats, hides,
/// auto-hides and resizes a panel, and the serializer keeps that. A restore reattaches the content of each panel
/// by its id, drops what the application does not offer, recreates the panels that the saved layout lacks,
/// and sets the minimum sizes again, because the application owns them.
/// </para>
/// </remarks>
internal sealed class AvalonDockPanelLayout(DockingManager manager, Func<LayoutDocumentPaneGroup> getArea, bool spanBottomFullWidth)
{
	private readonly List<DockedPanel> _panels = [];

	internal bool Contains(string id) => _panels.Exists(panel => panel.Id == id);

	internal void Add(DockedPanel panel)
	{
		_panels.Add(panel);

		var anchorable = new LayoutAnchorable
		{
			ContentId = panel.Id,
			Title = panel.Title,
			Content = panel.Content,
			CanClose = false,
			CanFloat = true,
			CanDockAsTabbedDocument = false,
		};

		Place(anchorable, panel);
		ApplyMinimums();
	}

	internal bool IsVisible(string id) => Find(id) is { IsHidden: false };

	internal void SetVisible(string id, bool isVisible)
	{
		if (Find(id) is not { } anchorable || anchorable.IsHidden != isVisible)
			return;

		if (isVisible)
			anchorable.Show();
		else
			anchorable.Hide();
	}

	internal string Capture()
	{
		using var writer = new StringWriter();

		new XmlLayoutSerializer(manager).Serialize(writer);

		return writer.ToString();
	}

	/// <exception cref="ArgumentException">The serializer of AvalonDock cannot read <paramref name="state"/>.</exception>
	internal void Restore(string state)
	{
		var serializer = new XmlLayoutSerializer(manager);

		serializer.LayoutSerializationCallback += HandleLayoutSerializationCallback;

		try
		{
			using var reader = new StringReader(state);
			serializer.Deserialize(reader);
		}
		catch (Exception exception) when (exception is InvalidOperationException or XmlException)
		{
			// The serializer assigns the new layout to the manager after it read the whole text, so a text it fails on leaves the layout as it was.
			throw new ArgumentException("AvalonDock cannot read the text of the panels.", nameof(state), exception);
		}
		finally
		{
			serializer.LayoutSerializationCallback -= HandleLayoutSerializationCallback;
		}

		foreach (DockedPanel panel in _panels.Where(panel => Find(panel.Id) is null).ToArray())
		{
			var anchorable = new LayoutAnchorable
			{
				ContentId = panel.Id,
				Title = panel.Title,
				Content = panel.Content,
				CanClose = false,
				CanFloat = true,
				CanDockAsTabbedDocument = false,
			};

			Place(anchorable, panel);
		}

		ApplyMinimums();
	}

	// The tabs of the editor area never come from a saved layout, because the editor layout owns them, and a panel that the application does not
	// offer any more is dropped instead of left as an empty pane. A panel that it offers gets its content and its title again by its id, because
	// the application owns both and the saved text may hold the title of another language.
	private void HandleLayoutSerializationCallback(object? sender, LayoutSerializationCallbackEventArgs e)
	{
		if (e.Model is ISerializableLayoutDocument || _panels.Find(panel => panel.Id == e.Model.ContentId) is not { } known)
		{
			e.Cancel = true;
			return;
		}

		e.Content = known.Content;

		e.Model.Title = known.Title;
	}

	private LayoutAnchorable? Find(string id) =>
		manager.Layout.Descendents().OfType<LayoutAnchorable>().FirstOrDefault(anchorable => anchorable.ContentId == id);

	// Sets the minimum size of each docked pane from the panels it holds, so the minimums of the application hold after each load, whatever a saved
	// layout carries.
	private void ApplyMinimums()
	{
		foreach (LayoutAnchorablePane pane in manager.Layout.Descendents().OfType<LayoutAnchorablePane>())
		{
			DockedPanel[] held =
			[
				.. pane
					.Children.OfType<LayoutAnchorable>()
					.Select(anchorable => _panels.Find(panel => panel.Id == anchorable.ContentId))
					.OfType<DockedPanel>(),
			];

			if (held.Length == 0)
				continue;

			pane.DockMinWidth = held.Max(static panel => panel.MinWidth);
			pane.DockMinHeight = held.Max(static panel => panel.MinHeight);
		}
	}

	private void Place(LayoutAnchorable anchorable, DockedPanel panel)
	{
		if (panel.AnchorId is { } anchorId && Find(anchorId) is { } anchor && PlaceRelative(anchorable, panel, anchor))
			return;

		LayoutPanel row = Row();

		LayoutAnchorablePane? beside = _panels
			.Where(other => other.Side == panel.Side && other.Id != panel.Id && other.AnchorId is null)
			.Select(other => Find(other.Id)?.Parent as LayoutAnchorablePane)
			.FirstOrDefault(pane => pane is not null && pane.FindParent<LayoutFloatingWindow>() is null);

		if (beside is not null)
		{
			beside.Children.Add(anchorable);
			return;
		}

		double size = SizeOf(panel);

		switch (panel.Side)
		{
			case DockedPanelSide.Left:
				row.Children.Insert(0, new LayoutAnchorablePane(anchorable) { DockWidth = new GridLength(size) });
				break;

			case DockedPanelSide.Right:
				row.Children.Add(new LayoutAnchorablePane(anchorable) { DockWidth = new GridLength(size) });
				break;

			default:
				BottomHost().Children.Add(new LayoutAnchorablePane(anchorable) { DockHeight = new GridLength(size) });
				break;
		}
	}

	// Stands a panel beside its anchor and tells whether it could: a floating anchor takes only a tab, and one without a place takes nothing.
	private bool PlaceRelative(LayoutAnchorable anchorable, DockedPanel panel, LayoutAnchorable anchor)
	{
		// A hidden anchor has the root as its parent, and the container that it stood in is still in the layout while other panels keep it alive.
		ILayoutContainer? container = anchor.IsHidden ? ((ILayoutPreviousContainer)anchor).PreviousContainer : anchor.Parent;

		if (container is LayoutAnchorGroup autoHidden && autoHidden.Root == manager.Layout)
		{
			PlaceAutoHidden(anchorable, panel.Relation, autoHidden);
			return true;
		}

		if (container is not LayoutAnchorablePane pane || pane.Root != manager.Layout)
			return false;

		if (panel.Relation == DockedPanelRelationKind.TabbedWith)
		{
			pane.Children.Add(anchorable);
			return true;
		}

		if (pane.FindParent<LayoutFloatingWindow>() is not null || pane.Parent is not ILayoutOrientableGroup parent)
			return false;

		bool isVertical = panel.Relation is DockedPanelRelationKind.Below or DockedPanelRelationKind.Above;
		bool isAfter = panel.Relation is DockedPanelRelationKind.Below or DockedPanelRelationKind.Right;

		Orientation orientation = isVertical ? Orientation.Vertical : Orientation.Horizontal;

		var added = new LayoutAnchorablePane(anchorable);

		// A column that holds one pane takes the orientation of the relation. Any other column of the other orientation gets a group
		// that holds the anchor pane and the new one, which takes the place and the size of the anchor pane.
		if (parent.Orientation != orientation && parent.ChildrenCount == 1)
			parent.Orientation = orientation;

		int index = parent.IndexOfChild(pane);

		if (parent.Orientation == orientation)
		{
			parent.InsertChildAt(isAfter ? index + 1 : index, added);

			double size = SizeOf(panel);

			if (isVertical)
				added.DockHeight = new GridLength(size);
			else
				added.DockWidth = new GridLength(size);

			return true;
		}

		// AvalonDock sizes the panes of a new group when it first lays the group out, so they share the room equally. A pane group takes panes and
		// pane groups only, so a pane that the user docked beside another one gets a group of its own kind, as the drop target of AvalonDock makes.
		ILayoutGroup group = parent is LayoutAnchorablePaneGroup
			? new LayoutAnchorablePaneGroup { Orientation = orientation, DockWidth = pane.DockWidth, DockHeight = pane.DockHeight }
			: new LayoutPanel { Orientation = orientation, DockWidth = pane.DockWidth, DockHeight = pane.DockHeight };

		parent.ReplaceChild(pane, group);

		group.InsertChildAt(0, pane);
		group.InsertChildAt(isAfter ? 1 : 0, added);

		return true;
	}

	private static double SizeOf(DockedPanel panel) => double.IsFinite(panel.Size) && panel.Size > 0 ? panel.Size : DockedPanel.DefaultSize;

	// An auto-hidden anchor has no pane, so the panel hides on its edge: as a tab of the group of the anchor, or as a group beside it.
	private static void PlaceAutoHidden(LayoutAnchorable anchorable, DockedPanelRelationKind relation, LayoutAnchorGroup group)
	{
		if (relation == DockedPanelRelationKind.TabbedWith || group.Parent is not LayoutAnchorSide side)
		{
			group.Children.Add(anchorable);
			return;
		}

		int index = side.IndexOfChild(group);
		bool isAfter = relation is DockedPanelRelationKind.Below or DockedPanelRelationKind.Right;

		side.InsertChildAt(isAfter ? index + 1 : index, new LayoutAnchorGroup { Children = { anchorable } });
	}

	// The panel that holds the left and right panes beside the editor area: the row of a frame whose bottom pane spans the whole width,
	// and the root of any other frame.
	private LayoutPanel Row()
	{
		if (FrameRow() is { } row)
			return row;

		LayoutPanel root = manager.Layout.RootPanel;

		root.Orientation = Orientation.Horizontal;

		return root;
	}

	// A layout keeps the frame it holds, whatever the option says, so a restore never mixes two frames: a layout whose bottom pane spans the whole
	// width takes the next bottom panel there, a layout that has the column of the editor area takes it in that column, and the option decides
	// only for a layout that has neither.
	private LayoutPanel BottomHost()
	{
		if (FrameRow() is not null)
			return Frame();

		if (getArea().Parent is LayoutPanel { Orientation: Orientation.Vertical })
			return Center();

		return spanBottomFullWidth ? Frame() : Center();
	}

	// The row above the bottom pane of a frame whose bottom pane spans the whole width, or null while the layout has no such frame.
	private LayoutPanel? FrameRow()
	{
		LayoutPanel root = manager.Layout.RootPanel;

		return root.Orientation == Orientation.Vertical
			&& getArea().Parent is LayoutPanel { Orientation: Orientation.Horizontal } row
			&& ReferenceEquals(row.Parent, root)
			? row
			: null;
	}

	// The column that holds the row of the side panes and the editor area above the bottom pane, made on the first panel that stands at the bottom.
	private LayoutPanel Frame()
	{
		LayoutPanel root = manager.Layout.RootPanel;

		if (FrameRow() is not null)
			return root;

		ILayoutPanelElement[] children = [.. root.Children];
		var row = new LayoutPanel { Orientation = Orientation.Horizontal };

		root.Children.Clear();

		foreach (ILayoutPanelElement child in children)
			row.Children.Add(child);

		root.Orientation = Orientation.Vertical;
		root.Children.Add(row);

		return root;
	}

	// The column that holds the editor area above the bottom pane, made on the first panel that stands at the bottom.
	private LayoutPanel Center()
	{
		LayoutDocumentPaneGroup group = getArea();

		if (group.Parent is LayoutPanel { Orientation: Orientation.Vertical } existing)
			return existing;

		var center = new LayoutPanel { Orientation = Orientation.Vertical };

		if (group.Parent is { } parent)
			parent.ReplaceChild(group, center);

		center.Children.Add(group);

		return center;
	}
}
