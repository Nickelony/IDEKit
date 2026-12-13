using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Themes;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// Shows the editor groups of an <see cref="EditorLayout"/> as the document panes of an AvalonDock manager,
/// with floating windows and drop overlays, and hosts the panels of an application around them.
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
/// <item>
/// <description>
/// The presenter turns off the document navigator of AvalonDock, so Ctrl+Tab stays with the host's key bindings.
/// </description>
/// </item>
/// <item>
/// <description>
/// A reconcile waits while a floating window is dragged or a mouse button is held, because the window system's move
/// loop pumps the dispatcher.
/// </description>
/// </item>
/// <item><description>A presenter belongs to the UI thread.</description></item>
/// </list>
/// </remarks>
public sealed class EditorAvalonDockPresenter : IDisposable
{
	private static readonly TimeSpan GesturePoll = TimeSpan.FromMilliseconds(40);

	private static readonly ResourceDictionary s_templates = new()
	{
		Source = new Uri("/Nickelony.Toolkit.Docking.AvalonDock.Wpf;component/Templates/EditorDock.xaml", UriKind.Relative),
	};

	private static readonly ControlTemplate s_paneTemplate = (ControlTemplate)s_templates["EditorDocumentPaneTemplate"];

	private static readonly ControlTemplate s_tabTemplate = (ControlTemplate)s_templates["EditorDocumentTabTemplate"];

	private static readonly ControlTemplate s_tabItemTemplate = (ControlTemplate)s_templates["EditorDocumentTabItemTemplate"];

	private readonly EditorLayout _layout;
	private readonly EditorAvalonDockPresenterHooks _hooks;
	private readonly AvalonDockEditorTarget _target;
	private readonly AvalonDockPanelLayout _panels;
	private readonly PanelMenuIconApplier _menuIcons;
	private readonly DockingSynchronizer _synchronizer;
	private readonly DockingCloseCoalescer _coalescer;
	private readonly ILogger _logger;
	private readonly DispatcherTimer _gesturePoll;
	private readonly List<Action> _unsubscribe = [];
	private readonly Dictionary<Window, Action> _windowCleanups = [];
	private readonly HashSet<LayoutDocumentPane> _tracked = [];

	private LayoutRoot _root;
	private IDisposable? _gestureDeferral;
	private bool _hasAnsweredMenu;
	private bool _isDisposed;

	/// <param name="layout">The layout that owns the editor area.</param>
	/// <param name="closer">The closer that applies the close rules and asks about unsaved text.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread.</param>
	/// <param name="hooks">The host's answers for the title, the content and the unsaved marker of a tab.</param>
	/// <param name="options">
	/// The choices that shape the frame of the panels, or <see langword="null"/> for
	/// <see cref="EditorAvalonDockPresenterOptions.Default"/>.
	/// </param>
	/// <param name="logger">
	/// Receives a reconcile of the library that failed, or <see langword="null"/> to log nothing.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// An argument other than <paramref name="options"/> and <paramref name="logger"/> is <see langword="null"/>.
	/// </exception>
	public EditorAvalonDockPresenter(
		EditorLayout layout,
		EditorTabCloser closer,
		IUiDispatcher dispatcher,
		EditorAvalonDockPresenterHooks hooks,
		EditorAvalonDockPresenterOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(closer);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(hooks);

		_layout = layout;
		_hooks = hooks;
		_logger = logger ?? NullLogger.Instance;

		EditorAvalonDockPresenterOptions labels = options ?? EditorAvalonDockPresenterOptions.Default;

		Root = new DockingManager
		{
			AllowMixedOrientation = true,
			ShowNavigator = false,
			Theme = new GenericTheme(),
			DocumentHeaderTemplate = DocumentTabHeader.CreateHeaderTemplate(HandlePinClick, labels.UnpinLabel, labels.CloseLabel),
			Layout = new LayoutRoot(),
		};

		_root = Root.Layout;
		_target = new AvalonDockEditorTarget(Root, hooks);
		_panels = new AvalonDockPanelLayout(Root, _target.Area, (options ?? EditorAvalonDockPresenterOptions.Default).SpanBottomFullWidth);

		_menuIcons = new PanelMenuIconApplier(
			manager: Root,
			getIcon: hooks.GetPanelMenuIcon,
			showDefaults: labels.ShowDefaultPanelMenuIcons,
			logger: _logger
		);

		_unsubscribe.Add(_menuIcons.Dispose);

		_target.WindowCreated = control => HandleWindowCreated(this, new LayoutFloatingWindowControlCreatedEventArgs(control));

		_synchronizer = new DockingSynchronizer(layout, target: _target, dispatcher, logger);
		_coalescer = new DockingCloseCoalescer(closer, dispatcher);
		_gesturePoll = new DispatcherTimer(DispatcherPriority.Background) { Interval = GesturePoll };
		_gesturePoll.Tick += HandleGesturePoll;

		Subscribe();

		Root.Loaded += HandleManagerLoaded;
		_unsubscribe.Add(() => Root.Loaded -= HandleManagerLoaded);

		var theme = DependencyPropertyDescriptor.FromProperty(DockingManager.ThemeProperty, typeof(DockingManager));

		theme.AddValueChanged(Root, HandleThemeChanged);
		_unsubscribe.Add(() => theme.RemoveValueChanged(Root, HandleThemeChanged));

		_synchronizer.ApplyLayout();
	}

	/// <summary>The control to place in the window of the application.</summary>
	public DockingManager Root { get; }

	/// <summary>
	/// Gives each document the title and the markers that the host answers now, which a change of a tab that the layout
	/// does not report needs, and each item of the menu of a panel the icon that the host answers now.
	/// </summary>
	public void Refresh()
	{
		_target.Refresh(_layout.Groups.SelectMany(static group => group.Tabs), _synchronizer.Map);
		_menuIcons.Apply();
	}

	/// <summary>Finds the tab whose header holds an element, such as the source of a mouse event.</summary>
	/// <param name="element">
	/// The element, which may stand anywhere in the tree of the manager or of a floating window.
	/// </param>
	/// <returns>The tab, or <see langword="null"/> when the element stands in no header of a tab.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public EditorTab? TabOfHeader(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);

		for (DependencyObject? current = element; current is not null; current = Parent(current))
		{
			if (current is LayoutDocumentTabItem { Model: LayoutDocument document })
				return _synchronizer.Map.TabOf(document);
		}

		return null;
	}

	private static object? FindSetterValue(Style style, DependencyProperty property)
	{
		for (Style? current = style; current is not null; current = current.BasedOn)
		{
			if (current.Setters.OfType<Setter>().FirstOrDefault(setter => setter.Property == property) is { } found)
				return found.Value;
		}

		return null;
	}

	private static DependencyObject? Parent(DependencyObject element) =>
		element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

	/// <summary>Adds a panel around the editor area, on its side or beside its anchor, and shows it.</summary>
	/// <param name="panel">The panel.</param>
	/// <exception cref="ArgumentNullException"><paramref name="panel"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A panel with the same id was added before, or <see cref="DockedPanel.AnchorId"/> names the panel itself.
	/// </exception>
	/// <exception cref="InvalidEnumArgumentException">
	/// <see cref="DockedPanel.Relation"/> is not a member of <see cref="DockedPanelRelationKind"/>.
	/// </exception>
	/// <remarks>
	/// A panel without an <see cref="DockedPanel.AnchorId"/> stands on <see cref="DockedPanel.Side"/>, and a panel
	/// with one stands beside that panel by <see cref="DockedPanel.Relation"/>.
	/// </remarks>
	public void AddPanel(DockedPanel panel)
	{
		ArgumentNullException.ThrowIfNull(panel);

		if (_panels.Contains(panel.Id))
			throw new ArgumentException($"A panel with the id '{panel.Id}' exists.", nameof(panel));

		if (panel.AnchorId == panel.Id)
			throw new ArgumentException($"The panel '{panel.Id}' cannot be its own anchor.", nameof(panel));

		if (!Enum.IsDefined(panel.Relation))
			throw new InvalidEnumArgumentException(nameof(panel), (int)panel.Relation, typeof(DockedPanelRelationKind));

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

	/// <summary>
	/// Reads where each panel stands, how much room it takes, whether it floats and whether it is shown, in the format
	/// of AvalonDock.
	/// </summary>
	/// <returns>
	/// The text that AvalonDock writes for its layout, which a host saves and hands to <see cref="RestorePanels"/>
	/// at its next start. It names the document panes too, and a restore ignores them.
	/// </returns>
	public string CapturePanels() => _panels.Capture();

	/// <summary>Puts the panels where a saved layout names them.</summary>
	/// <param name="state">The text that <see cref="CapturePanels"/> returned.</param>
	/// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="state"/> is a text that AvalonDock cannot read; the failure of the serializer is the inner exception.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A panel that the application added is matched
	/// to the saved one by its id and keeps its content. A saved panel that the application does not offer is dropped,
	/// a panel that the saved layout lacks stands beside its <see cref="DockedPanel.AnchorId"/>
	/// when that anchor is in the layout and on its <see cref="DockedPanel.Side"/> otherwise. The application owns
	/// the titles and the minimum sizes: each panel takes its <see cref="DockedPanel.Title"/> and its minimum sizes
	/// again, whatever the text holds. The tabs of the editor area never come from the text: they stay as the layout
	/// has them.
	/// </para>
	/// <para>
	/// A text that AvalonDock cannot read throws, and the layout stays as it was.
	/// </para>
	/// </remarks>
	public void RestorePanels(string state)
	{
		ArgumentNullException.ThrowIfNull(state);

		_panels.Restore(state);

		// The restore replaced the root of the library, so the editor area is shown in it again.
		_synchronizer.Reconcile();

		AttachFloatingWindows();
	}

	/// <summary>
	/// Stops following the layout and the library, and drops the menu of the host's last answer, so the manager shows
	/// the tab menu its own source gives: a local menu, a binding, a resource reference, a style or the theme.
	/// </summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_gesturePoll.Stop();

		foreach (Action unsubscribe in _unsubscribe)
			unsubscribe();

		foreach (Action detach in _windowCleanups.Values.ToArray())
			detach();

		_gestureDeferral?.Dispose();
		_synchronizer.Dispose();

		RestoreContextMenu();
	}

	// Every edit of the library is a proposal. The events of one operation raise one reconcile after the operation returned, and a close is canceled and
	// rerun through the closer, because the question about unsaved text is asynchronous and the flag of the library is not.
	private void Subscribe()
	{
		Root.DocumentClosing += HandleDocumentClosing;
		Root.LayoutChanged += HandleLayoutChanged;
		Root.ActiveContentChanged += HandleChanged;
		Root.LayoutFloatingWindowControlCreated += HandleWindowCreated;
		Root.LayoutFloatingWindowControlClosed += HandleWindowClosed;
		Root.PreviewMouseLeftButtonUp += HandleMouseUp;
		Root.PreviewMouseRightButtonDown += HandleTabRightPress;
		_layout.Changed += HandleLayoutPinsChanged;

		_unsubscribe.Add(() => _layout.Changed -= HandleLayoutPinsChanged);
		_unsubscribe.Add(() => Root.DocumentClosing -= HandleDocumentClosing);
		_unsubscribe.Add(() => Root.LayoutChanged -= HandleLayoutChanged);
		_unsubscribe.Add(() => Root.ActiveContentChanged -= HandleChanged);
		_unsubscribe.Add(() => Root.LayoutFloatingWindowControlCreated -= HandleWindowCreated);
		_unsubscribe.Add(() => Root.LayoutFloatingWindowControlClosed -= HandleWindowClosed);
		_unsubscribe.Add(() => Root.PreviewMouseLeftButtonUp -= HandleMouseUp);
		_unsubscribe.Add(() => Root.PreviewMouseRightButtonDown -= HandleTabRightPress);

		SubscribeRoot(_root);

		_unsubscribe.Add(() => UnsubscribeRoot(_root));
	}

	private void SubscribeRoot(LayoutRoot root)
	{
		root.Updated += HandleChanged;
		root.ElementAdded += HandleElementAdded;
		root.ElementRemoved += HandleElementRemoved;

		foreach (LayoutDocumentPane pane in root.Descendents().OfType<LayoutDocumentPane>())
			Track(pane);
	}

	private void UnsubscribeRoot(LayoutRoot root)
	{
		root.Updated -= HandleChanged;
		root.ElementAdded -= HandleElementAdded;
		root.ElementRemoved -= HandleElementRemoved;

		foreach (LayoutDocumentPane pane in _tracked.ToArray())
			Untrack(pane);
	}

	// A reorder of the tabs of a pane moves a child of the pane and raises no event of the root, so each pane is followed on its own.
	private void HandleElementAdded(object? sender, LayoutElementEventArgs e)
	{
		foreach (
			LayoutDocumentPane pane in e
				.Element.Descendents()
				.OfType<LayoutDocumentPane>()
				.Prepend(e.Element as LayoutDocumentPane)
				.OfType<LayoutDocumentPane>()
		)
		{
			Track(pane);
		}

		Request();
	}

	private void HandleElementRemoved(object? sender, LayoutElementEventArgs e)
	{
		if (e.Element is LayoutDocumentPane pane)
			Untrack(pane);

		Request();
	}

	private void Track(LayoutDocumentPane pane)
	{
		if (_tracked.Add(pane))
			pane.Children.CollectionChanged += HandlePaneChildrenChanged;
	}

	private void Untrack(LayoutDocumentPane pane)
	{
		if (_tracked.Remove(pane))
			pane.Children.CollectionChanged -= HandlePaneChildrenChanged;
	}

	private void HandlePaneChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e) => Request();

	private void HandleChanged(object? sender, EventArgs e) => Request();

	// A pin or an unpin moves no tab of the arrangement when the tab already stands where the pin puts it, so the reconcile has nothing to apply and the
	// documents take the new pin here.
	private void HandleLayoutPinsChanged(object? sender, EventArgs e) =>
		AvalonDockEditorTarget.RefreshPins(_layout.Groups.SelectMany(static group => group.Tabs), _synchronizer.Map);

	// The click on the pin of a header unpins the tab through the layout, whose change reaches the document and shows the close button again.
	private void HandlePinClick(DependencyObject pin)
	{
		if (TabOfHeader(pin) is { IsPinned: true, IsOpen: true } tab)
			_layout.Unpin(tab);
	}

	// The pane uses the style that the library's theme gives, with the templates of the adapter in place of its own, because the panel of the library's
	// tab strip reorders the model, and the tab of the library draws no color of the host's theme. The manager has that style once its own style is applied.
	private void HandleManagerLoaded(object sender, RoutedEventArgs e) => ApplyPaneStyle();

	// The style that this class set is a local value, so it would keep the style of the previous theme: the local value goes, and the style that the new
	// theme gives is patched once the manager has applied it.
	private void HandleThemeChanged(object? sender, EventArgs e)
	{
		Root.ClearValue(DockingManager.DocumentPaneControlStyleProperty);
		_ = Root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ApplyPaneStyle);
	}

	internal void ApplyPaneStyle()
	{
		if (
			_isDisposed
			|| Root.DocumentPaneControlStyle is not { } baseStyle
			|| baseStyle.Setters.OfType<Setter>().Any(static setter => ReferenceEquals(setter.Value, s_paneTemplate))
		)
		{
			return;
		}

		var style = new Style(typeof(LayoutDocumentPaneControl), baseStyle);

		style.Setters.Add(new Setter(Control.TemplateProperty, s_paneTemplate));

		// The header item of a tab is the adapter's own, in place of the item that the theme gives, so no theme pads, moves or adds a close button to it.
		var tabItemStyle = new Style(typeof(LayoutDocumentTabItem));

		tabItemStyle.Setters.Add(new Setter(Control.TemplateProperty, s_tabItemTemplate));
		style.Resources[typeof(LayoutDocumentTabItem)] = tabItemStyle;

		// The foreground, the padding and the margin are keys, because the theme of the library may color and size its own tab, and a host
		// changes the keys of the open tabs. The header holds no text a screen reader reads as the tab's name, so the tab uses the
		// title of its document as its name.
		// With a tooltip hook the tab binds the tooltip of its document, because the item container style of a theme may leave it unbound.
		if (FindSetterValue(baseStyle, ItemsControl.ItemContainerStyleProperty) is Style containerStyle)
		{
			var tab = new Style(typeof(TabItem), containerStyle);

			tab.Setters.Add(new Setter(Control.TemplateProperty, s_tabTemplate));

			tab.Setters.Add(
				new Setter(
					Control.ForegroundProperty,
					new DynamicResourceExtension(EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabForeground)
				)
			);

			tab.Setters.Add(
				new Setter(
					Control.PaddingProperty,
					new DynamicResourceExtension(EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabPadding)
				)
			);

			tab.Setters.Add(
				new Setter(
					FrameworkElement.MarginProperty,
					new DynamicResourceExtension(EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabMargin)
				)
			);

			tab.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(LayoutDocument.Title))));

			if (_hooks.GetTooltip is not null)
				tab.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(LayoutDocument.ToolTip))));

			style.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, tab));
		}

		Root.DocumentPaneControlStyle = style;
	}

	// The manager has one menu for the header of every tab, so a press of the right button on a header gives it the menu that the host answers for that
	// tab before the library opens it. The host builds the menu, which fills itself when it opens.
	private void HandleTabRightPress(object sender, MouseButtonEventArgs e)
	{
		if ((e.OriginalSource ?? e.Source) is DependencyObject source)
			PrepareTabMenu(source);
	}

	internal void PrepareTabMenu(DependencyObject source)
	{
		if (_hooks.GetContextMenu is not { } getContextMenu || TabOfHeader(source) is not { } tab)
			return;

		if (getContextMenu(tab) is { } menu)
		{
			// The answer is the current value only, so the source the manager has keeps standing under it: a local menu, a binding, a
			// resource reference, a style or the theme.
			Root.SetCurrentValue(DockingManager.DocumentContextMenuProperty, menu);

			_hasAnsweredMenu = true;
		}
		else
		{
			RestoreContextMenu();
		}
	}

	// Drops the current value that an answer set, so the manager shows the menu its own source gives again.
	private void RestoreContextMenu()
	{
		if (!_hasAnsweredMenu)
			return;

		_hasAnsweredMenu = false;

		Root.InvalidateProperty(DockingManager.DocumentContextMenuProperty);
	}

	// A release of the left button ends a splitter drag, whose shares the library keeps without any event.
	private void HandleMouseUp(object sender, MouseButtonEventArgs e) => Request();

	// The restore of a layout replaces the root, so the events of the old one stop and the new one is followed.
	private void HandleLayoutChanged(object? sender, EventArgs e)
	{
		UnsubscribeRoot(_root);

		_root = Root.Layout;

		SubscribeRoot(_root);

		// None of the objects the map knew stands in the new root, so no group or window is read as closed by the library.
		_synchronizer.Map.Clear();
		_target.Adopt();

		Request();

		// The windows of the new root stand in the manager once the load is done, so a layout that the host assigned on its own is read then.
		_ = Root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, AttachFloatingWindows);
	}

	private void Request()
	{
		if (_isDisposed || _target.IsApplying)
			return;

		// A reconcile that arrives during a gesture waits for it, because the library is half done and the move loop of a window pumps the dispatcher.
		if (IsGestureActive() && _gestureDeferral is null)
		{
			_gestureDeferral = _synchronizer.DeferReconcile();
			_gesturePoll.Start();
		}

		_synchronizer.RequestReconcile();
	}

	private bool IsGestureActive() => Mouse.LeftButton == MouseButtonState.Pressed || Root.FloatingWindows.Any(static window => window.IsDragging);

	private void HandleGesturePoll(object? sender, EventArgs e)
	{
		if (IsGestureActive())
			return;

		_gesturePoll.Stop();
		_gestureDeferral?.Dispose();
		_gestureDeferral = null;
	}

	private void HandleDocumentClosing(object? sender, DocumentClosingEventArgs e)
	{
		if (_target.IsApplying || _synchronizer.Map.TabOf(e.Document) is not { } tab)
			return;

		e.Cancel = true;

		_ = ReportFaultAsync(_coalescer.CloseAsync(tab));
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
			_logger.LogError(exception, "A close that the library asked for failed, so the tabs it names stay open.");
		}
	}

	// The library raises its event only for a window that the user floats, and a layout that a restore loaded brings its floating windows back
	// without it, so every window that stands in the manager and has no attachments yet gets them here.
	private void AttachFloatingWindows()
	{
		if (_isDisposed)
			return;

		foreach (LayoutFloatingWindowControl window in Root.FloatingWindows.ToArray())
			HandleWindowCreated(this, new LayoutFloatingWindowControlCreatedEventArgs(window));
	}

	// A window that opens gets the attachments of the host. A window that the user resizes, moves or maximizes through the window system raises no
	// event of the library, so its own events ask for the reconcile that reads the new bounds, which the next change of the layout would otherwise undo.
	private void HandleWindowCreated(object? sender, LayoutFloatingWindowControlCreatedEventArgs e)
	{
		LayoutFloatingWindowControl host = e.LayoutFloatingWindowControl;

		if (_windowCleanups.ContainsKey(host))
			return;

		bool wasActive = false;

		void HandleBoundsChanged(object? source, EventArgs changed) => Request();
		void HandleSizeChanged(object source, SizeChangedEventArgs changed) => Request();

		// The library cancels the first close of a window and closes it again once the tabs agreed, when the window may be inactive already, so one
		// close that found the window active is enough. A window that the library took over asks the closer for its tabs one by one, and it skips the
		// pinned ones, which cannot close by a gesture, so the area of the window closes here as the user who closes a window means.
		void HandleClosing(object? source, CancelEventArgs closing)
		{
			wasActive |= host.IsActive;

			if (closing.Cancel)
				CloseAreaOfPinnedTabs(host);
		}

		Action? undoFrameClose = null;

		// The close button of the frame of a window is bound to a command that the library disables while a document of the window cannot close, which
		// a pinned tab never can, so the button gets the command of the presenter, which closes the area of the window. The frame is built again when
		// the template of the window changes, by a switch of the theme or by a style of the host, and the new button has the command of the library again.
		void RouteFrameClose()
		{
			undoFrameClose?.Invoke();
			undoFrameClose = RouteFrameCloseButton(host);
		}

		void HandleLoaded(object? source, RoutedEventArgs loaded)
		{
			host.Loaded -= HandleLoaded;
			RouteFrameClose();
		}

		void HandleTemplateChanged(object? source, EventArgs changed) =>
			_ = Root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RouteFrameCloseIfAttached(host, RouteFrameClose));

		var template = DependencyPropertyDescriptor.FromProperty(Control.TemplateProperty, typeof(LayoutFloatingWindowControl));

		void HandleClosed(object? source, EventArgs closed)
		{
			Detach();

			// The user worked in this window, whose content held the focus in a source of its own, so the focus is lost with it and goes back to the editor.
			if (wasActive)
				_ = Root.Dispatcher.BeginInvoke(DispatcherPriority.Input, RestoreFocus);
		}

		var dragging = DependencyPropertyDescriptor.FromProperty(LayoutFloatingWindowControl.IsDraggingProperty, typeof(LayoutFloatingWindowControl));

		void HandleDragging(object? source, EventArgs changed)
		{
			if (host.IsDragging)
			{
				_gestureDeferral ??= _synchronizer.DeferReconcile();
				_gesturePoll.Start();
			}
			else
			{
				Request();
			}
		}

		host.PreviewMouseRightButtonDown += HandleTabRightPress;
		host.LocationChanged += HandleBoundsChanged;
		host.SizeChanged += HandleSizeChanged;
		host.StateChanged += HandleBoundsChanged;
		host.Closing += HandleClosing;

		if (host.IsLoaded)
			RouteFrameClose();
		else
			host.Loaded += HandleLoaded;

		template.AddValueChanged(host, HandleTemplateChanged);
		dragging.AddValueChanged(host, HandleDragging);

		IDisposable? attachment = _hooks.AttachWindow?.Invoke(host);

		void Detach()
		{
			if (!_windowCleanups.Remove(host))
				return;

			host.PreviewMouseRightButtonDown -= HandleTabRightPress;
			host.LocationChanged -= HandleBoundsChanged;
			host.SizeChanged -= HandleSizeChanged;
			host.StateChanged -= HandleBoundsChanged;
			host.Closing -= HandleClosing;
			host.Closed -= HandleClosed;
			host.Loaded -= HandleLoaded;

			template.RemoveValueChanged(host, HandleTemplateChanged);
			undoFrameClose?.Invoke();

			dragging.RemoveValueChanged(host, HandleDragging);

			attachment?.Dispose();
		}

		_windowCleanups[host] = Detach;

		host.Closed += HandleClosed;
	}

	private void HandleWindowClosed(object? sender, LayoutFloatingWindowControlClosedEventArgs e) => Request();

	private void RouteFrameCloseIfAttached(LayoutFloatingWindowControl host, Action route)
	{
		if (!_isDisposed && _windowCleanups.ContainsKey(host))
			route();
	}

	private void CloseAreaOfPinnedTabs(LayoutFloatingWindowControl host)
	{
		if (_target.IsApplying || host.Model is not LayoutDocumentFloatingWindow window)
			return;

		if (!window.Descendents().OfType<LayoutDocument>().Any(document => _synchronizer.Map.TabOf(document) is { IsPinned: true }))
			return;

		if (_synchronizer.Map.AreaOf(window) is { } area)
			_ = ReportFaultAsync(_coalescer.CloseAsync(area));
	}

	// Gives the close button of the frame of a document window the command that closes the whole area, and answers how to give the button its own command back.
	private Action? RouteFrameCloseButton(LayoutFloatingWindowControl host)
	{
		if (host is not LayoutDocumentFloatingWindowControl documentWindow || FindFrameCloseButton(host, documentWindow.CloseWindowCommand) is not { } button)
			return null;

		button.SetCurrentValue(ButtonBase.CommandProperty, new FrameCloseCommand(() => CloseAreaOf(documentWindow)));

		return () => button.InvalidateProperty(ButtonBase.CommandProperty);
	}

	private void CloseAreaOf(LayoutDocumentFloatingWindowControl host)
	{
		if (host.Model is LayoutDocumentFloatingWindow window && _synchronizer.Map.AreaOf(window) is { } area)
			_ = ReportFaultAsync(_coalescer.CloseAsync(area));
		else
			host.CloseWindowCommand.Execute(null);
	}

	private static ButtonBase? FindFrameCloseButton(DependencyObject root, ICommand command)
	{
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);

			if (child is ButtonBase button && ReferenceEquals(button.Command, command))
				return button;

			if (FindFrameCloseButton(child, command) is { } found)
				return found;
		}

		return null;
	}

	private sealed class FrameCloseCommand(Action close) : ICommand
	{
		event EventHandler? ICommand.CanExecuteChanged { add { } remove { } }

		bool ICommand.CanExecute(object? parameter) => true;
		void ICommand.Execute(object? parameter) => close();
	}

	// Gives the focus to the content of the tab that the layout names as the active one. It leaves the focus where it stands in the editor area already,
	// and in a window of another source, where somebody put it on purpose.
	private void RestoreFocus()
	{
		if (_isDisposed || _layout.ActiveTab is not { } tab)
			return;

		if (_synchronizer.Map.KeyOf(tab) is not LayoutDocument { Content: UIElement content })
			return;

		if (Keyboard.FocusedElement is Visual focused && (IsInside(focused, Root) || !IsSameSource(focused, Root)))
			return;

		if (_hooks.GetFocusTarget?.Invoke(tab) is { } target)
			_ = Keyboard.Focus(target);
		else if (!content.Focus())
			_ = content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
	}

	private static bool IsInside(DependencyObject element, DependencyObject ancestor)
	{
		for (DependencyObject? current = element; current is not null; current = Parent(current))
		{
			if (ReferenceEquals(current, ancestor))
				return true;
		}

		return false;
	}

	private static bool IsSameSource(Visual first, Visual second) => PresentationSource.FromVisual(first) == PresentationSource.FromVisual(second);
}
