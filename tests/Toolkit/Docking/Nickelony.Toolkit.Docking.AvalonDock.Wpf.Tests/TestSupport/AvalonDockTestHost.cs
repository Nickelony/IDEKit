using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock;
using AvalonDock.Layout;
using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

/// <summary>
/// An editor layout, the AvalonDock manager that shows it and a window that hosts the manager, wired the way
/// an application wires them.
/// </summary>
/// <remarks>
/// The title of a tab is its tag, and the content of a tab is a panel of two text boxes that carry the tag, so a tab holds
/// something that takes the keyboard focus.
/// </remarks>
internal sealed class AvalonDockTestHost : IAsyncDisposable
{
	private readonly HostWindow _window;
	private readonly DockPanel _content;
	private readonly bool _isShown;

	/// <param name="logger">The logger of the presenter, or <see langword="null"/> to log nothing.</param>
	/// <param name="show">
	/// Whether the host window is shown; a test that only reads the layout model leaves it hidden, so it needs no interactive desktop.
	/// </param>
	/// <param name="options">The options of the presenter, or <see langword="null"/> for the defaults.</param>
	/// <param name="hasToolTipHook">Whether the presenter gets the tooltip hook, which answers from <see cref="ToolTips"/>.</param>
	/// <param name="hasPanelMenuHook">Whether the presenter gets the icon hook of the panel menu, which answers from <see cref="PanelMenuIcons"/>.</param>
	/// <param name="configure">Fills the answers of the host before the presenter asks for any of them.</param>
	public AvalonDockTestHost(
		ILogger? logger = null,
		bool show = true,
		EditorAvalonDockPresenterOptions? options = null,
		bool hasPanelMenuHook = true,
		bool hasToolTipHook = true,
		Action<AvalonDockTestHost>? configure = null
	)
	{
		configure?.Invoke(this);

		var dispatcher = UiDispatcher.FromCurrent();

		Layout = new EditorLayout();

		Closer = new EditorTabCloser(
			Layout,
			isDirty: static _ => false,
			confirmCloseAsync: (_, _) => Task.FromResult(EditorTabCloseDecision.Close),
			dispatcher
		);

		Presenter = new EditorAvalonDockPresenter(
			Layout,
			Closer,
			dispatcher,

			hooks: new EditorAvalonDockPresenterHooks
			{
				GetTitle = static tab => (string)tab.Tag!,

				GetContent = tab =>
				{
					Created.Add(tab);

					return new StackPanel
					{
						Children =
						{
							new TextBox { Text = (string)tab.Tag!, Name = "First" },
							new TextBox { Text = (string)tab.Tag!, Name = "Second" },
						},
					};
				},

				IsDirty = tab => Dirty.Contains(tab),
				GetIcon = tab => Icons.GetValueOrDefault(tab),
				GetToolTip = hasToolTipHook ? tab => ToolTips.GetValueOrDefault(tab) : null,
				GetFocusTarget = tab => FocusTargets.GetValueOrDefault(tab),
				GetPanelMenuIcon = hasPanelMenuHook ? AnswerPanelMenuIcon : null,

				GetContextMenu = tab =>
				{
					MenuTabs.Add(tab);

					if (NoMenuTabs.Contains(tab))
						return null;

					var menu = new ContextMenu();

					_ = menu.Items.Add(new MenuItem { Header = "Pin " + (string)tab.Tag! });

					return menu;
				},

				AttachWindow = window =>
				{
					Attached.Add(window);
					return new Attachment(this);
				},
			},

			options,
			logger
		);

		_content = new DockPanel { Children = { Presenter.Root } };

		_window = new HostWindow
		{
			Content = _content,
			Width = 900,
			Height = 600,

			// The window opens left of the virtual screen, where the real cursor never rests, so the pointer state of a tab is the one the test forces.
			WindowStartupLocation = WindowStartupLocation.Manual,
			Left = SystemParameters.VirtualScreenLeft - 900 - 1000,
			Top = SystemParameters.VirtualScreenTop,
			ShowActivated = false,
			ShowInTaskbar = false,
		};

		_isShown = show;

		if (show)
			_window.Show();

		Settle();
	}

	public EditorLayout Layout { get; }

	public EditorTabCloser Closer { get; }

	public EditorAvalonDockPresenter Presenter { get; }

	public DockingManager Manager => Presenter.Root;

	public Window Window => _window;

	/// <summary>Adds a text box to the host window outside the editor area, such as a search box of a toolbar, and returns it.</summary>
	public TextBox AddOutsideBox()
	{
		var box = new TextBox { Name = "Outside" };

		DockPanel.SetDock(box, Dock.Top);

		_content.Children.Insert(0, box);
		Settle();

		return box;
	}

	/// <summary>The tabs whose content the presenter asked for, in the order it asked.</summary>
	public List<EditorTab> Created { get; } = [];

	/// <summary>The tabs whose context menu the presenter asked for, in the order it asked.</summary>
	public List<EditorTab> MenuTabs { get; } = [];

	/// <summary>The tabs for which the host answers no context menu, which leaves the menu of AvalonDock.</summary>
	public HashSet<EditorTab> NoMenuTabs { get; } = [];

	/// <summary>The tabs that the library marks as unsaved.</summary>
	public HashSet<EditorTab> Dirty { get; } = [];

	/// <summary>The icons that the host answers for the tabs, which a tab without an entry leaves without an icon.</summary>
	public Dictionary<EditorTab, ImageSource> Icons { get; } = [];

	/// <summary>The tooltips that the host answers for the tabs, which a tab without an entry leaves without a tooltip.</summary>
	public Dictionary<EditorTab, object> ToolTips { get; } = [];

	/// <summary>The icons that the host answers for the items of the panel menu, which an item without an entry leaves without an icon.</summary>
	public Dictionary<DockedPanelMenuItemKind, ImageSource> PanelMenuIcons { get; } = [];

	/// <summary>The kinds for which the icon hook of the host throws.</summary>
	public HashSet<DockedPanelMenuItemKind> ThrowingPanelMenuKinds { get; } = [];

	/// <summary>The kinds that the presenter asked the host for, in the order it asked.</summary>
	public List<DockedPanelMenuItemKind> PanelMenuIconCalls { get; } = [];

	/// <summary>The element that the host answers as the focus target of a tab, which a tab without an entry leaves to the presenter.</summary>
	public Dictionary<EditorTab, IInputElement> FocusTargets { get; } = [];

	/// <summary>The floating windows that the host was asked to attach to, in the order they opened.</summary>
	public List<Window> Attached { get; } = [];

	/// <summary>The number of attachments that the presenter disposed.</summary>
	public int Detached { get; private set; }

	/// <summary>Opens a tab whose tag is its name.</summary>
	public EditorTab Open(string name, EditorGroup? group = null) => Layout.Open(TestDocumentUris.Of(name), tag: name, group);

	/// <summary>Runs the queued work of the dispatcher, which holds the reconcile that a change requested.</summary>
	public static void Settle()
	{
		Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, static () => { });
		Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, static () => { });
	}

	/// <summary>Runs the dispatcher until the task completes, which a close that asks the host needs.</summary>
	public static void Await(Task task)
	{
		var frame = new DispatcherFrame();

		_ = task.ContinueWith(static (_, state) => ((DispatcherFrame)state!).Continue = false, frame, TaskScheduler.Default);

		Dispatcher.PushFrame(frame);

		task.GetAwaiter().GetResult();

		Settle();
	}

	/// <summary>The root of the library layout.</summary>
	public LayoutRoot Root => Manager.Layout;

	/// <summary>The documents of the library, in tree order.</summary>
	public IReadOnlyList<LayoutDocument> Documents => [.. Root.Descendents().OfType<LayoutDocument>()];

	/// <summary>The document panes of the library, in tree order.</summary>
	public IReadOnlyList<LayoutDocumentPane> Panes => [.. Root.Descendents().OfType<LayoutDocumentPane>()];

	/// <summary>The floating windows that hold documents.</summary>
	public IReadOnlyList<LayoutDocumentFloatingWindow> Windows => [.. Root.FloatingWindows.OfType<LayoutDocumentFloatingWindow>()];

	/// <summary>The document of the library whose title is the name.</summary>
	public LayoutDocument DocumentOf(string name) => Documents.Single(document => document.Title == name);

	public LayoutDocumentPane PaneOf(string name) =>
		DocumentOf(name).Parent as LayoutDocumentPane ?? throw new InvalidOperationException($"'{name}' has no document pane.");

	/// <summary>
	/// Describes the groups of the layout as the text of their tags, one bracketed run for each group in tree order.
	/// </summary>
	public string ShowGroups() =>
		string.Join(' ', Layout.Groups.Select(group => "[" + string.Join(' ', group.Tabs.Select(tab => (string)tab.Tag!)) + "]"));

	public ValueTask DisposeAsync()
	{
		Presenter.Dispose();

		// The library hides its floating windows when its manager unloads, so they are docked back and closed first.
		Manager.DockAllFloatingWindows();
		Settle();

		Closer.Dispose();

		if (_isShown)
			_window.Close();

		return ValueTask.CompletedTask;
	}

	private ImageSource? AnswerPanelMenuIcon(DockedPanelMenuItemKind kind)
	{
		PanelMenuIconCalls.Add(kind);

		if (ThrowingPanelMenuKinds.Contains(kind))
			throw new InvalidOperationException("The host failed to answer an icon.");

		return PanelMenuIcons.GetValueOrDefault(kind);
	}

	private sealed class Attachment(AvalonDockTestHost scene) : IDisposable
	{
		public void Dispose() => scene.Detached++;
	}
}
