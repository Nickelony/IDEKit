using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Layout;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Avalonia;
using DockOrientation = Dock.Model.Core.Orientation;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// Reads the editor area of a Dock layout as a snapshot and makes it show the snapshot of an editor layout,
/// reusing its documents and docks.
/// </summary>
/// <remarks>
/// <para>
/// The editor area is one proportional dock that holds the root node of the layout, and each floating area is a window
/// of Dock with a root dock that holds the root node of that area. A group is a document dock that creates no document
/// of its own, a tab is a document that holds the view of the host, and a split is a proportional dock with a splitter
/// between its children. The target reuses the document and the dock of an element the library already has, so a view
/// keeps its place and its state, and it removes what a snapshot lacks.
/// </para>
/// </remarks>
internal sealed class DockEditorTarget(Factory factory, IRootDock root, IDock area, EditorDockPresenterHooks hooks, Layoutable? view = null)
	: IDockingTarget
{
	// The pane that last had the focus, which a panel that took the focus since keeps, and the document it showed then. A pane that the target
	// put the focus on stands here even when the library reports the focus elsewhere, such as a pane of a window that is not active.
	private IDocumentDock? _focusedPane;
	private IDockable? _focusedDocument;

	// The document that the target made for a tab, which the tab keeps for its life, so the host is asked for the content of a tab once even when the
	// map lost the pair because the library showed the document in no pane for a moment.
	private readonly ConditionalWeakTable<EditorTab, Document> _documents = [];

	/// <summary>
	/// Whether a call of <see cref="Apply"/> is running, which tells the handlers of the closing events to let
	/// the library's own removals through.
	/// </summary>
	internal bool IsApplying { get; private set; }

	/// <summary>The number of tabs that the target keeps a document for.</summary>
	internal int DocumentCount => _documents.Count();

	public DockingSnapshot Capture()
	{
		IDocumentDock? focused = FocusedPane();

		if (focused?.ActiveDockable is { } active)
		{
			_focusedPane = focused;
			_focusedDocument = active;
		}

		return new DockingSnapshot
		{
			Main = new DockingAreaSnapshot { Root = CaptureContainer(area) },
			Floating = [.. (root.Windows ?? []).Select(CaptureWindow)],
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

			SetChildren(area, BuildNode(wanted.Main.Root, map));

			ApplyWindows(wanted, map);

			// The controls of the rebuilt docks bind the active document of each dock when the layout pass makes them, and the library focuses the
			// document that the last such binding wrote. The pass runs here, where the presenter ignores those events, so the focus set after it stays.
			view?.UpdateLayout();
			Focus(wanted, map);
		}
		finally
		{
			IsApplying = false;
		}
	}

	// Tells whether a document stands anywhere in a window, which a window that a drop emptied does not.
	internal static bool HoldsDocuments(IDockWindow window) => window.Layout is { } layout && Holds(layout);

	// Tells whether the document of a pinned tab stands anywhere in a window.
	internal static bool HoldsPinnedDocuments(IDockWindow window, DockingMap map) => window.Layout is { } layout && HoldsPinned(layout, map);

	// Gives each document the title and the marker of its tab again, which a change of a tab that the layout does not raise needs.
	internal void Refresh(IEnumerable<EditorTab> tabs, DockingMap map)
	{
		foreach (EditorTab tab in tabs)
		{
			if (map.KeyOf(tab) is Document document)
				SetState(document, tab);
		}
	}

	// Gives each document the close rule of its tab, which a pin or an unpin of the layout needs because it moves no tab of the arrangement and
	// reaches the library through no apply.
	internal static void RefreshPins(IEnumerable<EditorTab> tabs, DockingMap map)
	{
		foreach (EditorTab tab in tabs)
		{
			if (map.KeyOf(tab) is Document document)
				document.CanClose = !tab.IsPinned;
		}
	}

	// The library adds a dock beside the only child of the container, as a sibling, when a split has the orientation of the container, so a container
	// with several children is a split of its own.
	private static DockingNodeSnapshot CaptureContainer(IDock container)
	{
		IDockable[] children = [.. container.VisibleDockables?.Where(static child => child is not IProportionalDockSplitter) ?? []];
		return children is [var only] || container is not IProportionalDock ? CaptureNode(children.FirstOrDefault()) : CaptureNode(container);
	}

	private static bool HoldsPinned(IDockable dockable, DockingMap map)
	{
		if (dockable is Document)
			return map.TabOf(dockable) is { IsPinned: true };

		return dockable is IDock dock && (dock.VisibleDockables?.Any(child => HoldsPinned(child, map)) ?? false);
	}

	private static bool Holds(IDockable dockable) =>
		dockable is IDocument and not ITool || (dockable is IDock dock && (dock.VisibleDockables?.Any(Holds) ?? false));

	private static IDockable? FirstChild(IDock dock) => dock.VisibleDockables?.FirstOrDefault(static child => child is not IProportionalDockSplitter);

	private DockingAreaSnapshot CaptureWindow(IDockWindow window)
	{
		(WindowBounds? bounds, bool isMaximized) = ReadPlace(window);

		return new DockingAreaSnapshot
		{
			Key = window,
			Root = CaptureNode(window.Layout is { } layout ? FirstChild(layout) : null),
			Bounds = bounds,
			IsMaximized = isMaximized,
		};
	}

	private static (WindowBounds? Bounds, bool IsMaximized) ReadPlace(IDockWindow window)
	{
		if (window.Host is Window host)
			return (host.GetBounds(), host.WindowState == WindowState.Maximized);

		bool isMeasured = double.IsFinite(window.Width) && double.IsFinite(window.Height) && window.Width > 0 && window.Height > 0;

		return (
			isMeasured
				? new WindowBounds(
					X: (int)Math.Round(window.X),
					Y: (int)Math.Round(window.Y),
					Width: (int)Math.Round(window.Width),
					Height: (int)Math.Round(window.Height)
				)
				: null,

			window.WindowState == DockWindowState.Maximized
		);
	}

	private static DockingNodeSnapshot CaptureNode(IDockable? dockable)
	{
		switch (dockable)
		{
			case IDocumentDock documents:
			{
				IDockable[] items = [.. documents.VisibleDockables?.Where(static item => item is IDocument) ?? []];

				return new DockingNodeSnapshot
				{
					Pane = new DockingPaneSnapshot
					{
						Key = documents,
						Tabs = [.. items.Select(static item => new DockingTabSnapshot { Key = item })],
						ActiveIndex = documents.ActiveDockable is { } active ? Array.IndexOf(items, active) : -1,
					},
				};
			}

			case IProportionalDock split:
			{
				IDockable[] children = [.. split.VisibleDockables?.Where(static child => child is not IProportionalDockSplitter) ?? []];

				return new DockingNodeSnapshot
				{
					Orientation = split.Orientation == DockOrientation.Horizontal ? EditorSplitOrientation.Columns : EditorSplitOrientation.Rows,
					Children = [.. children.Select(CaptureNode)],
					Shares = [.. children.Select(static child => child.Proportion)],
				};
			}

			default:
				return new DockingNodeSnapshot();
		}
	}

	// The document dock of the editor area with the focus, or null while a panel, a dock with no document, or nothing has it. A dock with no
	// document stands for an empty group no tab can activate, so the focus on it would otherwise differ from the layout after every apply
	// while the active group stands in another window.
	private IDocumentDock? FocusedPane()
	{
		IDockable? focused = root.FocusedDockable;

		foreach (IDockWindow window in root.Windows ?? [])
		{
			if (window.Host is Window { IsActive: true } && window.Layout?.FocusedDockable is { } inWindow)
				focused = inWindow;
		}

		return focused switch
		{
			IDocumentDock documents when documents.VisibleDockables?.Any(static item => item is IDocument) is true => documents,
			IDocument { Owner: IDocumentDock owner } => owner,
			_ => null,
		};
	}

	private IDockable? BuildNode(DockingNodeSnapshot node, DockingMap map)
	{
		if (node.Pane is { } pane)
			return BuildPane(pane, map);

		if (node.Children is not { } children || node.Orientation is not { } orientation)
			return null;

		IReadOnlyList<double> shares = node.GetShares();

		var split = new ProportionalDock
		{
			Id = NewId(),
			Orientation = orientation == EditorSplitOrientation.Columns ? DockOrientation.Horizontal : DockOrientation.Vertical,
		};

		List<IDockable> built = [];

		for (int i = 0; i < children.Count; i++)
		{
			if (BuildNode(children[i], map) is not { } child)
				continue;

			if (built.Count > 0)
				built.Add(new ProportionalDockSplitter());

			child.Proportion = shares[i];

			built.Add(child);
		}

		split.VisibleDockables = factory.CreateList([.. built]);

		foreach (IDockable child in built)
			factory.InitDockable(child, split);

		return split;
	}

	private DocumentDock BuildPane(DockingPaneSnapshot pane, DockingMap map)
	{
		DocumentDock dock =
			pane.Key as DocumentDock
			?? new DocumentDock
			{
				Id = NewId(),
				Title = string.Empty,
				CanCreateDocument = false,
				IsCollapsable = false,
			};

		if (pane.Key is null && pane.Group is { } group)
			map.Bind(group, dock);

		List<IDockable> documents = [];

		foreach (DockingTabSnapshot tab in pane.Tabs)
		{
			if (tab.Tab is not { } editorTab)
				continue;

			Document document = tab.Key as Document ?? DocumentOf(editorTab);

			if (tab.Key is null)
				map.Bind(editorTab, document);

			SetState(document, editorTab);

			documents.Add(document);
		}

		dock.VisibleDockables = factory.CreateList([.. documents]);

		foreach (IDockable document in documents)
			factory.InitDockable(document, dock);

		dock.ActiveDockable = pane.ActiveIndex >= 0 && pane.ActiveIndex < documents.Count ? documents[pane.ActiveIndex] : documents.FirstOrDefault();

		return dock;
	}

	// Drops the document of each tab that closed, so a host that keeps its closed tabs, such as a list of tabs to reopen, does not keep their controls alive.
	private void ForgetClosedTabs()
	{
		foreach ((EditorTab tab, _) in _documents.ToArray())
		{
			if (!tab.IsOpen)
				_ = _documents.Remove(tab);
		}
	}

	private Document DocumentOf(EditorTab tab)
	{
		return _documents.GetValue(
			tab,

			key => new Document
			{
				Id = NewId(),
				CanFloat = true,
				CanClose = !key.IsPinned,
				Content = hooks.GetContent(key),
			}
		);
	}

	// A pinned tab is one that the user chose to keep, so the library offers no close gesture for it. The closer of the host closes it, and so does
	// the close of a window, which the presenter routes.
	private void SetState(Document document, EditorTab tab)
	{
		document.Title = hooks.GetTitle(tab);
		document.CanClose = !tab.IsPinned;
		document.IsModified = hooks.IsDirty?.Invoke(tab) ?? false;
	}

	private void SetChildren(IDock parent, IDockable? child)
	{
		parent.VisibleDockables = factory.CreateList<IDockable>(child is null ? [] : [child]);

		if (child is not null)
		{
			factory.InitDockable(child, parent);
			parent.ActiveDockable = child;
		}
	}

	// Brings the windows of the library to the floating areas of the layout: a window that no area wants closes, one that an area wants gets its content
	// and place, and an area with no window gets a new one that opens through the library.
	private void ApplyWindows(DockingSnapshot wanted, DockingMap map)
	{
		HashSet<IDockWindow> kept = [.. wanted.Floating.Select(static area => area.Key).OfType<IDockWindow>()];

		foreach (IDockWindow window in (root.Windows ?? []).Where(window => !kept.Contains(window)).ToArray())
			factory.RemoveWindow(window);

		foreach (DockingAreaSnapshot floating in wanted.Floating)
		{
			IDockable? node = BuildNode(floating.Root, map);

			if (node is null)
				continue;

			if (floating.Key is IDockWindow existing)
			{
				if (existing.Layout is { } layout)
					SetChildren(layout, node);

				Place(existing, floating, isNew: false);

				continue;
			}

			if (factory.CreateWindowFrom(node) is not { } window)
				continue;

			factory.AddWindow(root, window);

			if (floating.Area is { } layoutArea)
				map.Bind(layoutArea, window);

			Place(window, floating, isNew: true);

			window.Present(isDialog: false);

			ApplyToHost(window, floating);
		}
	}

	private static void Place(IDockWindow window, DockingAreaSnapshot floating, bool isNew)
	{
		if (floating.Bounds is { } bounds && (isNew || window.Host is not Window))
		{
			window.X = bounds.X;
			window.Y = bounds.Y;
			window.Width = bounds.Width;
			window.Height = bounds.Height;
		}

		if (window.Host is Window host)
			ApplyToHost(window, floating);

		window.WindowState = floating.IsMaximized ? DockWindowState.Maximized : DockWindowState.Normal;
	}

	// Moves and sizes a window that is open to the bounds the layout keeps, kept on the screens that exist, and maximizes it through the window,
	// because writing the state of the model leaves the host window as it is.
	private static void ApplyToHost(IDockWindow window, DockingAreaSnapshot floating)
	{
		if (window.Host is not Window host)
			return;

		if (floating.Bounds is { } bounds && host.GetBounds() != bounds)
			_ = host.FitToScreens(bounds);

		WindowState state = floating.IsMaximized ? WindowState.Maximized : WindowState.Normal;

		if (host.WindowState != state)
			host.WindowState = state;
	}

	// Gives the focus to the active group's document. A panel that took the focus keeps it while the editor area shows the same pane and document,
	// so a change that moves no focus leaves it there. A dock with no document takes no focus and stands as the last focused pane, so the next
	// capture agrees with the layout.
	private void Focus(DockingSnapshot wanted, DockingMap map)
	{
		object? key = wanted.ActiveGroup is { } group ? map.KeyOf(group) : wanted.ActivePaneKey;

		if (key is not IDocumentDock pane)
			return;

		IDockable? active = pane.ActiveDockable;

		if (active is not null && FocusedPane() is null && ReferenceEquals(pane, _focusedPane) && ReferenceEquals(active, _focusedDocument))
			return;

		if (active is not null && factory.FindRoot(pane, static _ => true) is { } owner)
			factory.SetFocusedDockable(owner, active);

		_focusedPane = pane;
		_focusedDocument = active;
	}

	private static string NewId() => "dock-" + Guid.NewGuid().ToString("N");
}
