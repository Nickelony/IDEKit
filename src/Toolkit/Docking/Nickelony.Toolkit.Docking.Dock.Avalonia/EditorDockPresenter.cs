using Avalonia.Controls;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// Shows the editor groups of an <see cref="EditorLayout"/> as documents of a Dock control, with floating windows
/// and drop overlays, and hosts the panels of an application beside them.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>The layout owns the editor area, and the library is a view of it.</description></item>
/// <item>
/// <description>
/// A drag of a tab, a float, a dock back, a splitter drag, and a close are proposals
/// that the <see cref="DockingSynchronizer"/> turns into operations of the layout.
/// </description>
/// </item>
/// <item>
/// <description>
/// The layout keeps its rules for pinned tabs, the preview tab, the order of use, and the question before unsaved
/// text goes.
/// </description>
/// </item>
/// <item>
/// <description>
/// A tab closes through the <see cref="EditorTabCloser"/>, and a window closes as one operation.
/// </description>
/// </item>
/// <item><description>The host adds <c>DockFluentTheme</c> to its styles.</description></item>
/// <item>
/// <description>
/// The presenter turns off the document selector of Dock, so Ctrl+Tab stays with the host's key bindings.
/// </description>
/// </item>
/// <item>
/// <description>
/// The switch is the static <c>DockSettings.SelectorEnabled</c>, so it holds for the whole process: the first
/// live presenter remembers the value it found, and the last one to dispose restores it.
/// </description>
/// </item>
/// <item><description>A presenter belongs to the UI thread.</description></item>
/// </list>
/// </remarks>
public sealed class EditorDockPresenter : IDisposable
{
	private static readonly object s_selectorLock = new();

	private static int s_livePresenters;
	private static bool s_selectorBeforeFirstPresenter;

	private readonly EditorLayout _layout;
	private readonly EditorDockPresenterHooks _hooks;
	private readonly EditorDockFactory _factory;
	private readonly DockControl _control;
	private readonly DockEditorTarget _target;
	private readonly DockedPanelLayout _panels;
	private readonly DockingSynchronizer _synchronizer;
	private readonly DockingCloseCoalescer _coalescer;
	private readonly IUiDispatcher _dispatcher;
	private readonly ILogger _logger;
	private readonly List<Action> _unsubscribe = [];
	private readonly Dictionary<Window, Action> _windowCleanups = [];

	private IDisposable? _dragDeferral;
	private bool _isDisposed;

	/// <param name="layout">The layout that owns the editor area.</param>
	/// <param name="closer">The closer that applies the close rules and asks about unsaved text.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread.</param>
	/// <param name="hooks">The host's answers for the title, the content and the unsaved marker of a tab.</param>
	/// <param name="logger">
	/// Receives a reconcile of the library that failed, or <see langword="null"/> to log nothing.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// An argument other than <paramref name="logger"/> is <see langword="null"/>.
	/// </exception>
	public EditorDockPresenter(
		EditorLayout layout,
		EditorTabCloser closer,
		IUiDispatcher dispatcher,
		EditorDockPresenterHooks hooks,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(closer);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);

		_layout = layout;
		_hooks = hooks;
		_dispatcher = dispatcher;
		_logger = logger ?? NullLogger.Instance;
		_factory = new EditorDockFactory();

		// The docks that the presenter holds by reference stay in the tree, because the library replaces a collapsable dock by its only child.
		var area = new ProportionalDock
		{
			Id = "editor-area",
			Title = "Editors",
			Proportion = 0.75,
			IsCollapsable = false,
			VisibleDockables = _factory.CreateList<IDockable>(),
		};

		var center = new ProportionalDock
		{
			Id = "center",
			Title = "Center",
			Proportion = 0.6,
			IsCollapsable = false,
			VisibleDockables = _factory.CreateList<IDockable>(),
		};

		var frame = new ProportionalDock
		{
			Id = "frame",
			Title = "Frame",
			IsCollapsable = false,
			VisibleDockables = _factory.CreateList<IDockable>(),
		};

		var root = new RootDock
		{
			Id = "dock-root",
			Title = "Root",
			VisibleDockables = _factory.CreateList<IDockable>(frame),
		};

		root.DefaultDockable = frame;
		root.ActiveDockable = frame;

		_panels = new DockedPanelLayout(factory: _factory, frame, center, area);

		_panels.Initialize();

		_factory.InitLayout(root);

		_control = new DockControl
		{
			Factory = _factory,
			Layout = root,
			InitializeFactory = true,
		};

		_target = new DockEditorTarget(factory: _factory, root, area, hooks, view: _control);
		_synchronizer = new DockingSynchronizer(layout, target: _target, dispatcher, logger);
		_coalescer = new DockingCloseCoalescer(closer, dispatcher);

		_factory.DeferReconcile = _synchronizer.DeferReconcile;
		_factory.RequestReconcile = _synchronizer.RequestReconcile;

		Subscribe();

		_synchronizer.ApplyLayout();

		// Last, because a presenter whose constructor throws is never disposed and would leave the selector off.
		TurnSelectorOff();
	}

	/// <summary>The control to place in the window of the application.</summary>
	public Control Root => _control;

	/// <summary>
	/// Gives each document the title and the unsaved marker that the host answers now, which a change of a tab
	/// that the layout does not report needs.
	/// </summary>
	public void Refresh() => _target.Refresh(_layout.Groups.SelectMany(static group => group.Tabs), _synchronizer.Map);

	/// <summary>Adds a panel beside the editor area and shows it.</summary>
	/// <param name="panel">The panel.</param>
	/// <exception cref="ArgumentNullException"><paramref name="panel"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A panel with the same id was added before.</exception>
	public void AddPanel(DockedPanel panel)
	{
		ArgumentNullException.ThrowIfNull(panel);

		if (_panels.Contains(panel.Id))
			throw new ArgumentException($"A panel with the id '{panel.Id}' exists.", nameof(panel));

		_panels.Add(panel);
	}

	/// <summary>Shows a panel that was hidden.</summary>
	/// <param name="id">
	/// The <see cref="DockedPanel.Id"/> of the panel; an id that names no panel changes nothing.
	/// </param>
	public void ShowPanel(string id) => _panels.SetVisible(id, isVisible: true);

	/// <summary>Hides a panel, which keeps its content and its place for the next <see cref="ShowPanel"/>.</summary>
	/// <param name="id">
	/// The <see cref="DockedPanel.Id"/> of the panel; an id that names no panel changes nothing.
	/// </param>
	public void HidePanel(string id) => _panels.SetVisible(id, isVisible: false);

	/// <summary>Tells whether a panel is shown.</summary>
	/// <param name="id">The <see cref="DockedPanel.Id"/> of the panel.</param>
	/// <returns>
	/// <see langword="true"/> when the panel exists and is shown; otherwise, <see langword="false"/>.
	/// </returns>
	public bool IsPanelVisible(string id) => _panels.IsVisible(id);

	/// <summary>Reads where each panel stands, how much room it takes and whether it is shown.</summary>
	/// <returns>
	/// A text that holds one record for each panel, in the order of the tabs of its dock, which a host saves and hands
	/// to <see cref="RestorePanels"/> at its next start.
	/// </returns>
	public string CapturePanels() => DockedPanelStateText.Write(_panels.Capture());

	/// <summary>Moves the panels to the places a saved state names.</summary>
	/// <param name="state">The text that <see cref="CapturePanels"/> returned.</param>
	/// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="state"/> is not a text that <see cref="CapturePanels"/> writes.</exception>
	/// <remarks>
	/// A record that names no panel is ignored, and the panels the records name take the order of the records among
	/// themselves. A text that cannot be read throws, and the panels stay as they were.
	/// </remarks>
	public void RestorePanels(string state)
	{
		ArgumentNullException.ThrowIfNull(state);

		_panels.Restore(DockedPanelStateText.Read(state));
	}

	/// <summary>Stops following the layout and the library.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		foreach (Action unsubscribe in _unsubscribe)
			unsubscribe();

		foreach (Action detach in _windowCleanups.Values.ToArray())
			detach();

		_dragDeferral?.Dispose();
		_synchronizer.Dispose();

		RestoreSelector();
	}

	private static void TurnSelectorOff()
	{
		lock (s_selectorLock)
		{
			if (s_livePresenters++ > 0)
				return;

			s_selectorBeforeFirstPresenter = DockSettings.SelectorEnabled;
			DockSettings.SelectorEnabled = false;
		}
	}

	private static void RestoreSelector()
	{
		lock (s_selectorLock)
		{
			if (--s_livePresenters == 0)
				DockSettings.SelectorEnabled = s_selectorBeforeFirstPresenter;
		}
	}

	// Every edit of the library is a proposal. The events of one operation raise one reconcile after the operation returned, and a close is canceled and
	// rerun through the closer, because the question about unsaved text is asynchronous and the flag of the library is not.
	private void Subscribe()
	{
		void Request(object? sender, EventArgs e) => _synchronizer.RequestReconcile();

		_factory.DockableAdded += Request;
		_factory.DockableRemoved += Request;
		_factory.DockableMoved += Request;
		_factory.DockableDocked += Request;
		_factory.DockableUndocked += Request;
		_factory.ActiveDockableChanged += Request;
		_factory.FocusedDockableChanged += Request;
		_factory.WindowAdded += Request;
		_factory.WindowRemoved += Request;
		_factory.WindowClosed += Request;
		_factory.WindowActivated += Request;

		_unsubscribe.Add(() => _factory.DockableAdded -= Request);
		_unsubscribe.Add(() => _factory.DockableRemoved -= Request);
		_unsubscribe.Add(() => _factory.DockableMoved -= Request);
		_unsubscribe.Add(() => _factory.DockableDocked -= Request);
		_unsubscribe.Add(() => _factory.DockableUndocked -= Request);
		_unsubscribe.Add(() => _factory.ActiveDockableChanged -= Request);
		_unsubscribe.Add(() => _factory.FocusedDockableChanged -= Request);
		_unsubscribe.Add(() => _factory.WindowAdded -= Request);
		_unsubscribe.Add(() => _factory.WindowRemoved -= Request);
		_unsubscribe.Add(() => _factory.WindowClosed -= Request);
		_unsubscribe.Add(() => _factory.WindowActivated -= Request);

		_layout.Changed += HandleLayoutPinsChanged;

		_unsubscribe.Add(() => _layout.Changed -= HandleLayoutPinsChanged);

		_factory.WindowOpened += HandleWindowOpened;
		_factory.DockableClosing += HandleDockableClosing;
		_factory.WindowClosing += HandleWindowClosing;
		_factory.WindowMoveDragBegin += HandleWindowMoveDragBegin;
		_factory.WindowMoveDragEnd += HandleWindowMoveDragEnd;

		_unsubscribe.Add(() => _factory.WindowOpened -= HandleWindowOpened);
		_unsubscribe.Add(() => _factory.DockableClosing -= HandleDockableClosing);
		_unsubscribe.Add(() => _factory.WindowClosing -= HandleWindowClosing);
		_unsubscribe.Add(() => _factory.WindowMoveDragBegin -= HandleWindowMoveDragBegin);
		_unsubscribe.Add(() => _factory.WindowMoveDragEnd -= HandleWindowMoveDragEnd);
	}

	// A pin or an unpin moves no tab of the arrangement when the tab already stands where the pin puts it, so the reconcile has nothing to apply and the
	// documents take the new close rule here.
	private void HandleLayoutPinsChanged(object? sender, EventArgs e) =>
		DockEditorTarget.RefreshPins(_layout.Groups.SelectMany(static group => group.Tabs), _synchronizer.Map);

	private void HandleDockableClosing(object? sender, global::Dock.Model.Core.Events.DockableClosingEventArgs e)
	{
		if (_target.IsApplying || _synchronizer.Map.TabOf(e.Dockable) is not { } tab)
			return;

		e.Cancel = true;

		_ = ReportFaultAsync(_coalescer.CloseAsync(tab));
	}

	// A window that opens gets the attachments of the host. A window that closes because its owner does belongs to the closing of the application,
	// which keeps the layout and asks the user once, so the window closes with no question and no tab closes. The window remembers the reason for
	// the length of one dispatcher turn.
	private void HandleWindowOpened(object? sender, global::Dock.Model.Core.Events.WindowOpenedEventArgs e)
	{
		if (e.Window is not { Host: Window host } window)
			return;

		void HandleClosing(object? source, WindowClosingEventArgs closing)
		{
			if (closing.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
			{
				_ = _factory.OwnerClosing.Add(window);
				_dispatcher.Post(() => _factory.OwnerClosing.Remove(window));

				return;
			}

			// Measured: a window that holds a pinned tab, whose document cannot close, does not close by itself, and the library raises no close of the
			// window for the presenter to take over. The window that the user closes therefore closes its whole area here, as the user who closes a window means.
			if (!_target.IsApplying && DockEditorTarget.HoldsPinnedDocuments(window, _synchronizer.Map) && _synchronizer.Map.AreaOf(window) is { } area)
			{
				closing.Cancel = true;
				_ = ReportFaultAsync(_coalescer.CloseAsync(area));
			}
		}

		// A window that the user resizes or moves by the window system raises no event of the library, so its own events ask for the reconcile that
		// reads the new bounds, which the next change of the layout would otherwise undo.
		void HandleBoundsChanged(object? source, EventArgs changed) => _synchronizer.RequestReconcile();

		host.Closing += HandleClosing;
		host.Resized += HandleBoundsChanged;
		host.PositionChanged += HandleBoundsChanged;

		IDisposable? attachment = _hooks.AttachWindow?.Invoke(host);

		void Detach()
		{
			if (!_windowCleanups.Remove(host))
				return;

			host.Closing -= HandleClosing;
			host.Resized -= HandleBoundsChanged;
			host.PositionChanged -= HandleBoundsChanged;

			attachment?.Dispose();
		}

		_windowCleanups[host] = Detach;

		host.Closed += (_, _) => Detach();
	}

	private void HandleWindowClosing(object? sender, global::Dock.Model.Core.Events.WindowClosingEventArgs e)
	{
		if (_target.IsApplying || e.Window is null || _factory.OwnerClosing.Contains(e.Window) || _synchronizer.Map.AreaOf(e.Window) is not { } area)
			return;

		// The library closes a window that a drop emptied, and no user asked for it, so the close is a change to follow and no tab goes.
		if (!DockEditorTarget.HoldsDocuments(e.Window))
		{
			_synchronizer.RequestReconcile();
			return;
		}

		e.Cancel = true;

		_ = ReportFaultAsync(_coalescer.CloseAsync(area));
	}

	// A close that the library asked for runs in the background, so a fault of it, such as a hook that throws, has no caller to reach and is logged.
	private async Task ReportFaultAsync(Task<EditorTabCloseResult> close)
	{
		try
		{
			_ = await close.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.LogError(exception, "A close that the dock asked for failed, so the tabs it names stay open.");
		}
	}

	// A window that the user drags runs the move loop of the window system, which pumps the dispatcher, so the reconcile waits for the drop.
	private void HandleWindowMoveDragBegin(object? sender, global::Dock.Model.Core.Events.WindowMoveDragBeginEventArgs e) =>
		_dragDeferral ??= _synchronizer.DeferReconcile();

	private void HandleWindowMoveDragEnd(object? sender, global::Dock.Model.Core.Events.WindowMoveDragEndEventArgs e)
	{
		_dragDeferral?.Dispose();
		_dragDeferral = null;

		_synchronizer.RequestReconcile();
	}
}
