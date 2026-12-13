using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Wpf;
using AvalonOrientation = System.Windows.Controls.Orientation;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// Reads the editor area of an AvalonDock layout as a snapshot and makes it show the snapshot of an editor layout,
/// reusing its documents and panes.
/// </summary>
/// <remarks>
/// <para>
/// The editor area is one <see cref="LayoutDocumentPaneGroup"/> in the center
/// of the root panel, and each floating area is a <see cref="LayoutDocumentFloatingWindow"/> whose root group holds
/// the root node of that area. A group of the editor layout is a <see cref="LayoutDocumentPane"/>, a split is a nested
/// <see cref="LayoutDocumentPaneGroup"/> whose orientation is the split's, and a tab is a <see cref="LayoutDocument"/>
/// that holds the view of the host. The target reuses the document and the pane of an element
/// the library already has, so a view keeps its place and its state, and it edits the groups of the library in place,
/// because a floating window follows its root group and not a replacement of it.
/// </para>
/// </remarks>
internal sealed class AvalonDockEditorTarget(DockingManager manager, EditorAvalonDockPresenterHooks hooks) : IDockingTarget
{
	// The edit of a floating area that has no window yet is made with the bounds in device-independent pixels, which the first layout of the window
	// replaces with the pixels that the screens allow.
	private const double DefaultFloatingWidth = 640;
	private const double DefaultFloatingHeight = 420;

	// The document that the target made for a tab, which the tab keeps for its life, so the host is asked for the content of a tab once even when
	// the map lost the pair because the library showed the document in no pane for a moment.
	private readonly ConditionalWeakTable<EditorTab, LayoutDocument> _documents = [];

	// The pane that last had the focus, which a panel that took the focus since keeps, and the document it showed then.
	private LayoutDocumentPane? _focusedPane;
	private LayoutContent? _focusedDocument;
	private LayoutDocumentPaneGroup? _area;

	/// <summary>
	/// Tells the presenter about a window that the target made, so the host attaches what it keeps on its windows.
	/// </summary>
	internal Action<LayoutFloatingWindowControl>? WindowCreated { get; set; }

	/// <summary>
	/// Whether a call of <see cref="Apply"/> is running, which tells the handlers of the library events to let
	/// its own edits through.
	/// </summary>
	internal bool IsApplying { get; private set; }

	/// <summary>The number of tabs that the target keeps a document for.</summary>
	internal int DocumentCount => _documents.Count();

	/// <summary>Finds the document that the target made for a tab.</summary>
	internal LayoutDocument? DocumentOf(EditorTab tab) => _documents.TryGetValue(tab, out LayoutDocument? document) ? document : null;

	public DockingSnapshot Capture()
	{
		LayoutDocumentPane? focused = FocusedPane();

		if (focused?.SelectedContent is { } active)
		{
			_focusedPane = focused;
			_focusedDocument = active;
		}

		LayoutRoot root = manager.Layout;

		return new DockingSnapshot
		{
			Main = new DockingAreaSnapshot { Root = CaptureNode(Area()) },

			Floating =
			[
				.. root
					.FloatingWindows.OfType<LayoutDocumentFloatingWindow>()
					.Where(static window => window.RootPanel is not null)
					.Select(CaptureWindow),
			],

			ActivePaneKey = focused,
			LastActivePaneKey = _focusedPane,
		};
	}

	public void Apply(DockingSnapshot wanted, DockingMap map)
	{
		IsApplying = true;

		try
		{
			ForgetClosedTabs();
			FillGroup(Area(), wanted.Main.Root, map);
			ApplyWindows(wanted, map);
			Focus(wanted, map);
		}
		finally
		{
			IsApplying = false;
		}
	}

	/// <summary>
	/// Gives each document the title and the markers that the host answers now, which a change of a tab that the layout
	/// does not report needs.
	/// </summary>
	internal void Refresh(IEnumerable<EditorTab> tabs, DockingMap map)
	{
		foreach (EditorTab tab in tabs)
		{
			if (map.KeyOf(tab) is LayoutDocument document)
				SetState(document, tab);
		}
	}

	/// <summary>
	/// Gives each document the pin of its tab, which a pin or an unpin of the layout needs because it moves no tab of the
	/// arrangement and reaches the library through no apply.
	/// </summary>
	internal static void RefreshPins(IEnumerable<EditorTab> tabs, DockingMap map)
	{
		foreach (EditorTab tab in tabs)
		{
			if (map.KeyOf(tab) is LayoutDocument document)
				SetPin(document, tab);
		}
	}

	/// <summary>
	/// Forgets the editor area, so the next read finds it again in the layout that the manager shows now.
	/// </summary>
	internal void Adopt() => _area = null;

	/// <summary>Tells whether the window holds a document, which a window that a drop emptied does not.</summary>
	internal static bool HoldsDocuments(LayoutFloatingWindow window) => window.Descendents().OfType<LayoutDocument>().Any();

	// Finds the group that holds the editor area in the layout of the manager. A layout that a restore loaded has whatever the file held in the center,
	// so the first group or pane of documents outside a floating window is wrapped in a group of its own.
	internal LayoutDocumentPaneGroup Area()
	{
		LayoutRoot root = manager.Layout;

		if (_area is { } known && ReferenceEquals(known.Root, root) && known.FindParent<LayoutFloatingWindow>() is null)
			return known;

		ILayoutDocumentPane? found = root
			.RootPanel.Descendents()
			.OfType<ILayoutDocumentPane>()
			.FirstOrDefault(pane => pane.FindParent<LayoutFloatingWindow>() is null);

		switch (found)
		{
			case LayoutDocumentPaneGroup group:
				_area = group;
				break;

			case LayoutDocumentPane pane:
			{
				var group = new LayoutDocumentPaneGroup { Orientation = AvalonOrientation.Horizontal };

				if (pane.Parent is { } parent)
					parent.ReplaceChild(pane, group);

				group.Children.Add(pane);
				_area = group;
				break;
			}

			default:
			{
				var group = new LayoutDocumentPaneGroup(new LayoutDocumentPane()) { Orientation = AvalonOrientation.Horizontal };

				root.RootPanel.Children.Add(group);
				_area = group;
				break;
			}
		}

		return _area;
	}

	private static DockingNodeSnapshot CaptureNode(ILayoutElement? element)
	{
		switch (element)
		{
			case LayoutDocumentPane pane:
			{
				LayoutDocument[] documents = [.. pane.Children.OfType<LayoutDocument>()];

				return new DockingNodeSnapshot
				{
					Pane = new DockingPaneSnapshot
					{
						Key = pane,
						Tabs = [.. documents.Select(static document => new DockingTabSnapshot { Key = document })],
						ActiveIndex = pane.SelectedContent is LayoutDocument active ? Array.IndexOf(documents, active) : -1,
					},
				};
			}

			case LayoutDocumentPaneGroup group:
			{
				ILayoutDocumentPane[] children = [.. group.Children];

				if (children.Length == 1)
					return CaptureNode(children[0]);

				bool isColumns = group.Orientation == AvalonOrientation.Horizontal;

				return new DockingNodeSnapshot
				{
					Orientation = isColumns ? EditorSplitOrientation.Columns : EditorSplitOrientation.Rows,
					Children = [.. children.Select(static child => CaptureNode(child))],
					Shares = [.. children.Select(child => ShareOf(child, isColumns))],
				};
			}

			default:
				return new DockingNodeSnapshot();
		}
	}

	// The share of a child as a number in one scale, which a child with a fixed length does not have, so the snapshot reads equal shares for it.
	private static double ShareOf(ILayoutDocumentPane child, bool isColumns)
	{
		GridLength? length = child switch
		{
			LayoutDocumentPane pane => isColumns ? pane.DockWidth : pane.DockHeight,
			LayoutDocumentPaneGroup group => isColumns ? group.DockWidth : group.DockHeight,
			_ => null,
		};

		return length is { IsStar: true } star ? star.Value : double.NaN;
	}

	private DockingAreaSnapshot CaptureWindow(LayoutDocumentFloatingWindow window)
	{
		(WindowBounds? bounds, bool isMaximized) = ReadPlace(window);

		return new DockingAreaSnapshot
		{
			Key = window,
			Root = CaptureNode(window.RootPanel),
			Bounds = bounds,
			IsMaximized = isMaximized,
		};
	}

	// A window that is open reports its own bounds. A window that no control shows yet has only the numbers that its documents carry.
	private (WindowBounds? Bounds, bool IsMaximized) ReadPlace(LayoutDocumentFloatingWindow window)
	{
		if (ControlOf(window) is { IsVisible: true } control)
			return (control.GetBounds(), control.WindowState == WindowState.Maximized);

		LayoutContent? content = window
			.Descendents()
			.OfType<LayoutContent>()
			.FirstOrDefault(static candidate => candidate.FloatingWidth > 0 && candidate.FloatingHeight > 0);

		if (content is null)
			return (null, false);

		DpiScale dpi = VisualTreeHelper.GetDpi(manager);

		return (
			new WindowBounds(
				X: (int)Math.Round(content.FloatingLeft * dpi.DpiScaleX),
				Y: (int)Math.Round(content.FloatingTop * dpi.DpiScaleY),
				Width: (int)Math.Round(content.FloatingWidth * dpi.DpiScaleX),
				Height: (int)Math.Round(content.FloatingHeight * dpi.DpiScaleY)
			),

			content.IsMaximized
		);
	}

	internal LayoutFloatingWindowControl? ControlOf(LayoutFloatingWindow window) =>
		manager.FloatingWindows.FirstOrDefault(control => ReferenceEquals(control.Model, window));

	// The pane of the editor area that has the focus, or null while a panel, a pane with no document or nothing has it. A pane with no document stands for
	// an empty group, which no tab can activate.
	private LayoutDocumentPane? FocusedPane()
	{
		LayoutContent? active = manager.Layout.ActiveContent;
		return active is LayoutDocument { Parent: LayoutDocumentPane pane } && pane.Children.OfType<LayoutDocument>().Any() ? pane : null;
	}

	private void FillGroup(LayoutDocumentPaneGroup group, DockingNodeSnapshot node, DockingMap map)
	{
		List<ILayoutDocumentPane> wanted = [];
		IReadOnlyList<DockingNodeSnapshot> children = node.Pane is not null ? [node] : node.Children ?? [];
		bool isColumns = node.Pane is not null || node.Orientation == EditorSplitOrientation.Columns;

		if (node.Pane is null && node.Children is null)
			return;

		IReadOnlyList<double> shares = node.Pane is not null ? [1.0] : node.GetShares();

		for (int i = 0; i < children.Count; i++)
		{
			DockingNodeSnapshot child = children[i];
			ILayoutDocumentPane? built;

			if (child.Pane is { } pane)
			{
				built = BuildPane(pane, map);
			}
			else if (child.Children is not null)
			{
				LayoutDocumentPaneGroup nested =
					group.Children.OfType<LayoutDocumentPaneGroup>().FirstOrDefault(candidate => !wanted.Contains(candidate))
					?? new LayoutDocumentPaneGroup();

				FillGroup(nested, child, map);
				built = nested;
			}
			else
			{
				continue;
			}

			// The shares of the children are stars in the one direction, and a child keeps a star of 1 in the other so it fills it.
			var width = new GridLength(isColumns ? shares[i] : 1, GridUnitType.Star);
			var height = new GridLength(isColumns ? 1 : shares[i], GridUnitType.Star);

			switch (built)
			{
				case LayoutDocumentPane builtPane:
					builtPane.DockWidth = width;
					builtPane.DockHeight = height;

					break;

				case LayoutDocumentPaneGroup builtGroup:
					builtGroup.DockWidth = width;
					builtGroup.DockHeight = height;

					break;
			}

			wanted.Add(built);
		}

		group.Orientation = isColumns ? AvalonOrientation.Horizontal : AvalonOrientation.Vertical;

		SyncChildren(group, wanted);
	}

	// Makes the children of a group the wanted ones in the wanted order with the fewest edits. A child that stands in another group leaves it when it is
	// inserted, and the surplus goes last, so a floating window whose root group is never empty on the way does not close.
	private static void SyncChildren(LayoutDocumentPaneGroup group, List<ILayoutDocumentPane> wanted)
	{
		for (int i = 0; i < wanted.Count; i++)
		{
			if (i < group.Children.Count && ReferenceEquals(group.Children[i], wanted[i]))
				continue;

			int current = group.Children.IndexOf(wanted[i]);

			if (current >= 0)
				group.MoveChild(current, i);
			else
				group.Children.Insert(i, wanted[i]);
		}

		while (group.Children.Count > wanted.Count)
			group.Children.RemoveAt(group.Children.Count - 1);
	}

	private LayoutDocumentPane BuildPane(DockingPaneSnapshot pane, DockingMap map)
	{
		LayoutDocumentPane layoutPane = pane.Key as LayoutDocumentPane ?? new LayoutDocumentPane();

		if (pane.Key is null && pane.Group is { } group)
			map.Bind(group, layoutPane);

		List<LayoutDocument> documents = [];

		foreach (DockingTabSnapshot tab in pane.Tabs)
		{
			if (tab.Tab is not { } editorTab)
				continue;

			LayoutDocument document = tab.Key as LayoutDocument ?? DocumentFor(editorTab);

			if (tab.Key is null)
				map.Bind(editorTab, document);

			SetState(document, editorTab);

			documents.Add(document);
		}

		SyncDocuments(layoutPane, documents);

		if (pane.ActiveIndex >= 0 && pane.ActiveIndex < documents.Count)
			layoutPane.SelectedContentIndex = layoutPane.IndexOf(documents[pane.ActiveIndex]);
		else if (documents.Count > 0)
			layoutPane.SelectedContentIndex = 0;

		return layoutPane;
	}

	private static void SyncDocuments(LayoutDocumentPane pane, List<LayoutDocument> wanted)
	{
		for (int i = 0; i < wanted.Count; i++)
		{
			if (i < pane.Children.Count && ReferenceEquals(pane.Children[i], wanted[i]))
				continue;

			int current = pane.Children.IndexOf(wanted[i]);

			if (current >= 0)
				pane.MoveChild(current, i);
			else
				pane.Children.Insert(i, wanted[i]);
		}

		while (pane.Children.Count > wanted.Count)
			pane.Children.RemoveAt(pane.Children.Count - 1);
	}

	// Drops the document of each tab that closed, so a host that keeps its closed tabs, such as a list of tabs to reopen, does not keep their views alive.
	private void ForgetClosedTabs()
	{
		foreach ((EditorTab tab, LayoutDocument document) in _documents.ToArray())
		{
			if (tab.IsOpen)
				continue;

			_ = _documents.Remove(tab);

			document.Parent?.RemoveChild(document);
		}
	}

	private LayoutDocument DocumentFor(EditorTab tab)
	{
		return _documents.GetValue(
			tab,

			key => new LayoutDocument
			{
				ContentId = "tab-" + Guid.NewGuid().ToString("N"),
				CanClose = !key.IsPinned,
				CanFloat = true,
				Content = hooks.GetContent(key),
			}
		);
	}

	// A pinned tab is one that the user chose to keep, so the library offers no close gesture for it: its header shows the pin in place of the close
	// button, and the middle click does nothing. The closer of the host closes it, and so does the close of a window, which the presenter routes.
	private void SetState(LayoutDocument document, EditorTab tab)
	{
		document.Title = hooks.GetTitle(tab);
		document.IconSource = hooks.GetIcon?.Invoke(tab);

		// With no hook the tooltip of the document is the host's own, so the presenter leaves it alone.
		if (hooks.GetTooltip is { } getTooltip)
			document.ToolTip = getTooltip(tab);

		SetPin(document, tab);

		DocumentTabHeader.Set(document, isPreview: tab.IsPreview, isDirty: hooks.IsDirty?.Invoke(tab) ?? false);
	}

	private static void SetPin(LayoutDocument document, EditorTab tab)
	{
		document.CanClose = !tab.IsPinned;
		DocumentTabHeader.SetPinned(document, tab.IsPinned);
	}

	// Brings the windows of the library to the floating areas of the layout: a window that no area wants is emptied, which closes it, a window that an
	// area wants gets its content and place, and an area with no window gets a new one that opens through the library.
	private void ApplyWindows(DockingSnapshot wanted, DockingMap map)
	{
		HashSet<object> kept = [.. wanted.Floating.Select(static area => area.Key).OfType<object>()];

		foreach (
			LayoutDocumentFloatingWindow window in manager
				.Layout.FloatingWindows.OfType<LayoutDocumentFloatingWindow>()
				.Where(window => !kept.Contains(window))
				.ToArray()
		)
		{
			// The documents of a window that no area wants have a place in the groups of the editor area by now, so the window holds panes without
			// documents. The library closes such a window only on some paths, so the window closes here.
			window.RootPanel?.Children.Clear();

			CloseEmptied(window);
		}

		foreach (DockingAreaSnapshot floating in wanted.Floating)
		{
			if (floating.Key is LayoutDocumentFloatingWindow existing && manager.Layout.FloatingWindows.Contains(existing))
			{
				if (existing.RootPanel is { } root)
					FillGroup(root, floating.Root, map);

				Place(existing, floating);

				continue;
			}

			OpenWindow(floating, map);
		}
	}

	// A window that its own close button asked to close stays open for good once the library canceled that close: the library keeps the flag of the
	// first close it saw, so its close of the emptied window returns at once, and the window would stay on screen without a document and keep the focus.
	// The window therefore closes itself here, with the cancellation of the library undone, because the layout has already closed its tabs.
	private void CloseEmptied(LayoutDocumentFloatingWindow window)
	{
		if (ControlOf(window) is not { } control)
			return;

		void AllowClose(object? sender, CancelEventArgs e) => e.Cancel = false;

		control.Closing += AllowClose;

		try
		{
			control.Close();
		}
		finally
		{
			control.Closing -= AllowClose;
		}
	}

	// Makes the window from the area's first document, shaped to the area's arrangement. The library makes the control only for a document
	// leaving a pane, so the document is staged first. The presenter shows the window itself, because LayoutContent.Float queues the show, so a window
	// that the next change closes in the same turn is never shown after it closed.
	private void OpenWindow(DockingAreaSnapshot floating, DockingMap map)
	{
		LayoutDocument? seed = FirstDocument(floating.Root);

		if (seed is null)
			return;

		var staging = new LayoutDocumentPane();

		Area().Children.Add(staging);

		staging.Children.Add(seed);

		SetFloatingNumbers(seed, floating.Bounds);

		LayoutFloatingWindowControl? control = manager.CreateFloatingWindow(seed, isContentImmutable: false);

		_ = Area().Children.Remove(staging);

		if (control?.Model is not LayoutDocumentFloatingWindow { RootPanel: { } root } window)
			return;

		FillGroup(root, floating.Root, map);

		if (floating.Area is { } area)
			map.Bind(area, window);

		WindowCreated?.Invoke(control);

		ShowWhenHostIsShown(control);

		Place(window, floating);
	}

	// A window of a layout that a restore made before its host window showed waits for the manager to load, as the library does for a window that it makes.
	private void ShowWhenHostIsShown(LayoutFloatingWindowControl control)
	{
		bool isClosed = false;

		control.Closed += (_, _) => isClosed = true;

		if (Window.GetWindow(manager) is not { } host || new WindowInteropHelper(host).Handle != IntPtr.Zero)
		{
			control.Show();
			return;
		}

		void Show(object sender, RoutedEventArgs e)
		{
			manager.Loaded -= Show;

			if (!isClosed)
				control.Show();
		}

		manager.Loaded += Show;
	}

	private LayoutDocument? FirstDocument(DockingNodeSnapshot node)
	{
		if (node.Pane is { } pane)
		{
			foreach (DockingTabSnapshot tab in pane.Tabs)
			{
				if (tab.Tab is { } editorTab)
					return tab.Key as LayoutDocument ?? DocumentFor(editorTab);
			}

			return null;
		}

		return node.Children?.Select(FirstDocument).FirstOrDefault(static document => document is not null);
	}

	private void SetFloatingNumbers(LayoutContent content, WindowBounds? bounds)
	{
		DpiScale dpi = VisualTreeHelper.GetDpi(manager);

		content.FloatingLeft = bounds is { } place ? place.X / dpi.DpiScaleX : 80;
		content.FloatingTop = bounds is { } place2 ? place2.Y / dpi.DpiScaleY : 80;
		content.FloatingWidth = bounds is { Width: > 0 } place3 ? place3.Width / dpi.DpiScaleX : DefaultFloatingWidth;
		content.FloatingHeight = bounds is { Height: > 0 } place4 ? place4.Height / dpi.DpiScaleY : DefaultFloatingHeight;
	}

	// Moves and sizes a window that is open to the bounds the layout keeps, kept on the screens that exist, and maximizes it through the window,
	// because the library writes the maximized flag of the model and not the state of the window.
	private void Place(LayoutDocumentFloatingWindow window, DockingAreaSnapshot floating)
	{
		if (floating.Bounds is { } bounds)
		{
			foreach (LayoutContent content in window.Descendents().OfType<LayoutContent>())
				SetFloatingNumbers(content, bounds);
		}

		if (ControlOf(window) is not { IsVisible: true } control)
			return;

		if (floating.Bounds is { } wanted && control.WindowState == WindowState.Normal && control.GetBounds() != wanted)
			_ = control.FitToScreens(wanted);

		WindowState state = floating.IsMaximized ? WindowState.Maximized : WindowState.Normal;

		if (control.WindowState != state)
			control.WindowState = state;
	}

	// Gives the focus to the document of the active group. A panel that took the focus keeps it while the editor area shows the pane and the document
	// it showed then, so a change that moves no focus, such as a window that the user resized, leaves the panel as it is.
	private void Focus(DockingSnapshot wanted, DockingMap map)
	{
		object? key = wanted.ActiveGroup is { } group ? map.KeyOf(group) : wanted.ActivePaneKey;

		if (key is not LayoutDocumentPane pane)
			return;

		LayoutContent? active = pane.SelectedContent;

		if (active is null)
			return;

		if (FocusedPane() is null && ReferenceEquals(pane, _focusedPane) && ReferenceEquals(active, _focusedDocument))
			return;

		if (!ReferenceEquals(manager.Layout.ActiveContent, active))
			manager.Layout.ActiveContent = active;

		_focusedPane = pane;
		_focusedDocument = active;
	}
}
