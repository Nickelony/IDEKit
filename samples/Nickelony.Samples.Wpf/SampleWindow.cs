using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using AvalonDock;
using AvalonDock.Themes;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using Microsoft.Win32;
using Nickelony.CodeKit.Chat.Wpf;
using Nickelony.CodeKit.Documents.Views.Wpf;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf;
using Nickelony.CodeKit.Markdown.Wpf;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using Nickelony.Toolkit.ColorPicker.Wpf;
using Nickelony.Toolkit.Commands.Surface.Wpf;
using Nickelony.Toolkit.Docking;
using Nickelony.Toolkit.Docking.AvalonDock.Wpf;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.DragAndDrop.Wpf;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Wpf;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;
using Nickelony.Toolkit.NumericUpDown.Wpf;
using Nickelony.Toolkit.QuickPick.Wpf;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Files;
using Nickelony.Toolkit.TreeList.Wpf;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.OperationTracking;
using Nickelony.Toolkit.Windowing.Wpf;

namespace Nickelony.Samples.Wpf;

/// <summary>
/// The main window of the WPF sample: a menu, the explorer and the outline, the editor tabs and a status bar.
/// </summary>
/// <remarks>
/// The window also shows the lists of the workbench and a second group of editor tabs for split views and previews.
/// The window lays out WPF controls over the workbench, whose collaborators own every feature, so the Avalonia head
/// shows the same menus and rows. The window chrome takes the Fluent light or dark theme of the editor theme.
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The window disposes the dock and the taskbar progress when it closes."
)]
internal sealed class SampleWindow : Window
{
	// The tag that tells the Exit item of the File menu from the items of the catalog.
	private const string ExitItemTag = "ExitMenuItem";

	private ResourceDictionary? _messageBoxDark;
	private ResourceDictionary? _quickPickDark;
	private ResourceDictionary? _treeListDark;
	private ResourceDictionary? _treeListClassic;
	private ResourceDictionary? _dragAndDropDark;
	private ResourceDictionary? _dragAndDropClassic;

	private readonly Dictionary<Uri, ResourceDictionary> _variantDictionaries = [];

	private readonly EditorAvalonDockPresenter _dock;
	private readonly TabControl _lists = new();
	private readonly List<ListBox> _dragLists = [];
	private readonly ChatTranscriptView _chat = new();

	private readonly TreeListView _models;
	private readonly TreeListView _slots;

	private readonly ListBox _outline = CreateList();
	private readonly ListBox _problems = CreateList();

	private readonly TabItem _problemsTab = new();

	private readonly ListBox _references = CreateList();
	private readonly ListBox _hierarchy = CreateList();
	private readonly ListBox _searchResults = CreateList();

	private readonly TextBox _output = new()
	{
		IsReadOnly = true,
		FontFamily = new("Consolas"),
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
	};

	private readonly TextBlock _caret = new() { Margin = new Thickness(left: 16, top: 0, right: 16, bottom: 0) };
	private readonly TextBlock _indentation = new() { Margin = new Thickness(left: 0, top: 0, right: 16, bottom: 0), Cursor = Cursors.Hand };

	private readonly ContextMenu _indentationMenu = new();
	private readonly List<(bool InsertSpaces, int Size, MenuItem Item)> _indentationSizes = [];
	private readonly TextBlock _encoding = new() { Margin = new Thickness(left: 0, top: 0, right: 16, bottom: 0), Cursor = Cursors.Hand };
	private readonly ContextMenu _encodingMenu = new();

	private readonly List<(TextFileFormat Format, MenuItem Item)> _reopenEncodings = [];
	private readonly List<(TextFileFormat Format, MenuItem Item)> _saveEncodings = [];

	private readonly TextBlock _lineTerminator = new() { Margin = new Thickness(left: 0, top: 0, right: 16, bottom: 0), Cursor = Cursors.Hand };
	private readonly ContextMenu _lineTerminatorMenu = new();
	private readonly List<(LineTerminator Terminator, MenuItem Item)> _lineTerminators = [];
	private readonly TextBlock _servers = new();
	private readonly List<(SampleCommand Command, MenuItem Item)> _menuItems = [];

	private IDisposable? _chordCancellation;
	private TaskbarProgressHandle? _taskbarProgress;
	private TaskbarProgressSynchronizer? _taskbarProgressSynchronizer;
	private IDisposable? _layoutObservation;

	private bool _isClosing;
	private bool _isClosed;

	/// <param name="workbench">The workbench that owns the editors; the window disposes it when it closes.</param>
	internal SampleWindow(SampleWorkbench workbench)
	{
		Workbench = workbench;

		_dock = new EditorAvalonDockPresenter(
			layout: Workbench.Tabs.Layout,
			closer: Workbench.Tabs.Closer,
			dispatcher: UiDispatcher.FromCurrent(),

			hooks: new EditorAvalonDockPresenterHooks
			{
				GetTitle = GetTitle,
				GetContent = CreateTabContent,
				IsDirty = IsDirty,
				GetContextMenu = CreateTabMenu,
				AttachWindow = AttachKeyBindings,
			}
		);

		DockState = new SampleDockState(Workbench, _dock);

		Title = "Nickelony sample (WPF)";
		Width = 1280;
		Height = 840;

		ExplorerView = CreateTreeList(Workbench.Explorer.Controller, Workbench.Explorer.Coordinator, ExplorerGlyph);

		_models = CreateTreeList(Workbench.Assets.Models, Workbench.Assets.ModelsDrag, static _ => "■");
		_slots = CreateTreeList(Workbench.Assets.Slots, Workbench.Assets.SlotsDrag, static _ => "□");

		_problemsTab.Content = CreateProblemsPanel();

		_lists.Items.Add(_problemsTab);
		_lists.Items.Add(new TabItem { Header = "References", Content = _references });
		_lists.Items.Add(new TabItem { Header = "Hierarchy", Content = _hierarchy });
		_lists.Items.Add(new TabItem { Header = "Search results", Content = _searchResults });
		_lists.Items.Add(new TabItem { Header = "Output", Content = _output });
		_lists.Items.Add(new TabItem { Header = "Chat", Content = _chat });
		_lists.Items.Add(new TabItem { Header = "Asset bins", Content = CreateAssetBins() });
		_lists.Items.Add(new TabItem { Header = "Build steps", Content = CreateBuildSteps() });
		_lists.Items.Add(new TabItem { Header = "Nested lists", Content = CreateNestedLists() });

		_chat.Transcript = Workbench.Chat.Transcript;
		_chat.CodeBlockHooks = Workbench.Chat.Hooks;
		_chat.MarkdownTheme = SampleChat.ThemeFor(Workbench.Tabs.Theme);

		Workbench.Persister.DecideSaveAsync = DecideSaveAsync;
		Workbench.Persister.DecideSaveAllAsync = DecideSaveAllAsync;
		Workbench.Persister.ChooseSavePathAsync = ChooseSavePathAsync;
		Workbench.FindAndReplace.ConfirmReplaceInFilesAsync = ConfirmReplaceInFilesAsync;
		Workbench.EditApplier.ConfirmAnnotatedEditAsync = ConfirmAnnotatedEditAsync;
		Workbench.AgentBridge.ApproveAsync = ApproveAgentRunAsync;

		Subscribe();

		Deactivated += (_, _) => Workbench.Autosave.HandleFocusLost();

		// The taskbar button exists once the window is shown, so the progress of the operations starts then.
		ContentRendered += (_, _) => ShowTaskbarProgress();

		// The workbench may hold a notice from its start, which no event carried to this window.
		if (Workbench.StatusBar.Message.Length > 0)
			ShowStatus(Workbench.StatusBar.Message);

		var layout = new DockPanel();

		Menu menu = CreateMenu();
		Border statusBar = CreateStatusBar();

		DockPanel.SetDock(menu, Dock.Top);
		DockPanel.SetDock(statusBar, Dock.Bottom);

		layout.Children.Add(menu);
		layout.Children.Add(statusBar);
		layout.Children.Add(CreateBody());

		_ = DockState.RestoreAsync();

		Content = layout;
		Workbench.Commands.QuickPick.Attach(layout);

		Workbench.Explorer.UseClipboard(new TreeListFileClipboard(ExplorerView));
		ExplorerView.ContextMenu = CreateExplorerMenu();
		_ = ExpandAsync(Path.Combine(workbench.Files.RootFolderPath, "lib"));
		SyncTabs();
		SelectActiveTab();
		ApplyThemeMode();
		ShowServers();
		CreateIndentationMenu();
		ShowIndentation();
		CreateFormatMenus();
		ShowFormat();
	}

	/// <summary>The workbench that owns the editors.</summary>
	internal SampleWorkbench Workbench { get; }

	/// <summary>The line terminators as the status bar shows them, which a test reads.</summary>
	internal string LineTerminatorText => _lineTerminator.Text;

	/// <summary>The text of the Output tab, which a test reads.</summary>
	internal string OutputText => _output.Text;

	protected override async void OnClosing(CancelEventArgs e)
	{
		base.OnClosing(e);

		if (_isClosing || e.Cancel)
			return;

		// The workbench disposes asynchronously, and the dispatcher stops once the main window is gone, so the window stays until it is done.
		// A document with unsaved changes is asked about first, and the window stays open when the answer is Cancel or a save fails.
		e.Cancel = true;
		_isClosing = true;

		bool closes = false;

		// WPF refuses a Close inside the closing event, which a workbench that confirms and disposes without waiting, as a disposed one does,
		// would make below, so the event ends first.
		await Task.Yield();

		try
		{
			await Workbench.Autosave.SaveBeforeCloseAsync();

			closes = await Workbench.Persister.ConfirmCloseAsync();

			if (closes)
			{
				// The state is saved while the layout holds every tab, and the dock stops following the layout before the window closes, so the floating
				// windows that close with this window close no tab and the saved state is the layout the next start gets back.
				await DockState.SaveAsync();

				_dock.Dispose();

				await Workbench.DisposeAsync();
			}
		}
		finally
		{
			if (closes)
				Close();
			else
				_isClosing = false;
		}
	}

	/// <summary>
	/// Stops the dock following the layout, which a test does before it disposes the workbench under the window.
	/// </summary>
	internal void StopDock() => _dock.Dispose();

	protected override void OnClosed(EventArgs e)
	{
		_isClosed = true;

		_dock.Dispose();
		_taskbarProgressSynchronizer?.Dispose();
		_taskbarProgress?.Dispose();
		_chordCancellation?.Dispose();
		_layoutObservation?.Dispose();

		base.OnClosed(e);
	}

	private void ShowTaskbarProgress()
	{
		// The content renders after a window that closes at once has closed, and a closed window has no handle to give.
		if (_isClosed || _taskbarProgressSynchronizer is not null)
			return;

		_taskbarProgress = this.CreateTaskbarProgress();
		_taskbarProgressSynchronizer = new TaskbarProgressSynchronizer(Workbench.Operations, _taskbarProgress, Workbench.Dispatcher);
	}

	private static ListBox CreateList() => new() { FontFamily = new("Consolas"), BorderThickness = new Thickness(0) };

	private void ShowStatus(string message)
	{
		// A long message is cut with an ellipsis, and the tooltip holds the whole of it.
		StatusLine.Text = message;
		StatusLine.ToolTip = message;
	}

	private void Subscribe()
	{
		SamplePanels panels = Workbench.Panels;

		Workbench.StatusBar.StatusChanged += (_, e) => ShowStatus(e.Message);

		Workbench.OutputLog.OutputChanged += (_, e) =>
		{
			// The output of a run comes to the front. The log of the commands that ran updates the panel without taking the tab from the list in use.
			if (e.Reveal)
				Show(_output, () => _output.Text = e.Output);
			else
				_output.Text = e.Output;

			_output.ScrollToEnd();
		};

		// A double click on a file name, a stack frame or a web address of the output opens the place it names.
		_output.MouseDoubleClick += (_, e) =>
		{
			int index = _output.GetCharacterIndexFromPoint(e.GetPosition(_output), snapToText: false);

			if (index >= 0)
				_ = Workbench.OutputLinks.FollowAsync(_output.Text, index);
		};

		Workbench.Commands.KeyBindings.BindingsChanged += (_, _) => ShowShortcuts();

		Workbench.Chat.Started += (_, _) => _lists.SelectedIndex = _lists.Items.Cast<TabItem>().ToList().FindIndex(tab => tab.Content == _chat);

		Workbench.Tabs.ThemeChanged += (_, _) =>
		{
			_chat.MarkdownTheme = SampleChat.ThemeFor(Workbench.Tabs.Theme);
			ApplyThemeMode();
		};

		Workbench.Servers.Changed += (_, _) => ShowServers();
		Workbench.StatusBar.IndentationChanged += (_, _) => ShowIndentation();
		Workbench.StatusBar.FormatChanged += (_, _) => ShowFormat();
		Workbench.Commands.DialogRequested += (_, e) => _ = OpenAsync(e.Dialog, e.Path);
		Workbench.Reviews.ReviewRequested += (_, e) => ShowReview(e);
		Workbench.Tabs.TabsChanged += (_, _) => SyncTabs();
		Workbench.Tabs.ActivePaneChanged += (_, _) => SelectActiveTab();

		panels.OutlineChanged += (_, _) => _outline.ItemsSource = panels.Outline;
		panels.ProblemsChanged += (_, _) => ShowProblems();
		panels.ReferencesChanged += (_, _) => Show(_references, () => _references.ItemsSource = panels.References);
		panels.SearchResultsChanged += (_, _) => Show(_searchResults, () => _searchResults.ItemsSource = panels.SearchRows);

		panels.HierarchyChanged += (_, _) =>
		{
			// Setting the rows clears the selection, and a toggle keeps the user on the row they toggled.
			int selected = _hierarchy.SelectedIndex;

			Show(_hierarchy, () => _hierarchy.ItemsSource = panels.Hierarchy);
			_hierarchy.SelectedIndex = Math.Min(selected, panels.Hierarchy.Count - 1);
		};

		_outline.ItemsSource = panels.Outline;
		ShowProblems();

		foreach (ListBox list in new[] { _outline, _problems, _references, _hierarchy, _searchResults })
		{
			// A click on a row navigates even when the row is already selected, which a selection change would miss.
			list.MouseLeftButtonUp += (_, _) => NavigateToSelection(list);

			list.KeyDown += (_, e) =>
			{
				if (e.Key == Key.Enter)
					NavigateToSelection(list);
			};
		}

		// A double click, or an arrow key, opens or closes the row: opening asks the language provider for the next level of the hierarchy.
		_hierarchy.MouseDoubleClick += (_, _) => ToggleHierarchyRow();

		_hierarchy.KeyDown += (_, e) =>
		{
			if (e.Key is Key.Right or Key.Left)
				ToggleHierarchyRow();
		};

		// The list reports a double click or Enter on a row as an activation, and the key Delete as a request, as the keys of any tree list do.
		Workbench.Explorer.Controller.ItemsActivated += HandleExplorerActivated;
		Workbench.Explorer.Controller.DeleteRequested += HandleExplorerDeleteRequested;
		Workbench.Explorer.Controller.ClipboardRequested += HandleExplorerClipboardRequested;

		Workbench.Explorer.ConflictResolver.DecideAsync = DecideConflictsAsync;
		Workbench.Explorer.ConfirmMoveAsync = AskMoveAsync;

		// A click on a file opens it in the preview tab, and the double click that may follow opens it to stay through the activation of the row.
		ExplorerView.PreviewMouseLeftButtonUp += (_, e) =>
		{
			if (e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None && SelectedEntry() is { } path && File.Exists(path))
				_ = Workbench.Commands.PreviewFromExplorerAsync(path);
		};

		ExplorerView.KeyDown += (_, e) =>
		{
			if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && e.Key is Key.Z or Key.Y)
			{
				_ = UndoExplorerAsync(redo: e.Key == Key.Y || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
				e.Handled = true;
			}
		};

		// Edit > Undo and Redo act on the explorer while it has the keyboard focus, and on the document of the focused editor otherwise.
		ExplorerView.IsKeyboardFocusWithinChanged += (_, e) =>
		{
			if (e.NewValue is true)
				Workbench.Tabs.IsExplorerFocused = true;
			else if (!IsInMenu(Keyboard.FocusedElement as DependencyObject))
				Workbench.Tabs.IsExplorerFocused = false;
		};

		// The key bindings see every stroke of the window first, so a shortcut works in the explorer and the lists too.
		PreviewKeyDown += (_, e) => e.Handled |= Workbench.Commands.KeyBindings.HandleKeyDown(e);

		// The release of a key completes the double tap of a modifier, and a press of a mouse button is a gesture. The press is dispatched as it
		// bubbles, after the editor put the caret under the pointer, because the command of the gesture acts at the caret.
		PreviewKeyUp += (_, e) => Workbench.Commands.KeyBindings.HandleKeyUp(e);
		MouseDown += (_, e) => Workbench.Commands.KeyBindings.HandleMouseDown(e);

		_chordCancellation = Workbench.Commands.KeyBindings.CancelPendingChordsOnFocusLoss(this);

		// The shortcut text names the keys of the layout in use, so it follows a switch of the input language.
		_layoutObservation = Workbench.Commands.KeyBindings.ObserveLayoutOf(this);

		// The side buttons of the mouse run Back and Forward anywhere in the window, as the buttons of a browser do.
		PreviewMouseDown += (_, e) => e.Handled |= RunNavigationButton(e.ChangedButton);
	}

	private bool RunNavigationButton(MouseButton button)
	{
		string? commandId = button switch
		{
			MouseButton.XButton1 => SampleCommandIds.GoBack,
			MouseButton.XButton2 => SampleCommandIds.GoForward,
			_ => null,
		};

		if (commandId is null)
			return false;

		Workbench.Commands.RunCommand(commandId);

		return true;
	}

	private void ShowProblems()
	{
		_problems.ItemsSource = Workbench.Panels.Problems;
		_problemsTab.Header = Workbench.Panels.ProblemsTitle;
	}

	private DockPanel CreateProblemsPanel()
	{
		var filter = new TextBox
		{
			Margin = new Thickness(left: 0, top: 0, right: 0, bottom: 4),
			ToolTip = "Filter the problems by message, code, source or file",
		};

		filter.TextChanged += (_, _) => Workbench.Panels.ProblemFilterText = filter.Text;

		var panel = new DockPanel();
		DockPanel.SetDock(filter, Dock.Top);

		panel.Children.Add(filter);
		panel.Children.Add(_problems);

		return panel;
	}

	private void Show(UIElement list, Action update)
	{
		update();
		_lists.SelectedIndex = _lists.Items.Cast<TabItem>().ToList().FindIndex(tab => tab.Content == list);
	}

	private void ToggleHierarchyRow()
	{
		if (_hierarchy.SelectedIndex >= 0)
			_ = Workbench.Navigation.ToggleHierarchyRowAsync(_hierarchy.SelectedIndex);
	}

	private void NavigateToSelection(ListBox list)
	{
		if (list.SelectedItem is SampleLocation location)
			_ = Workbench.Tabs.NavigateToAsync(location);
	}

	private void ApplyThemeMode()
	{
		// The editors take their colors from the sample theme, and the chrome around them takes the matching Fluent theme of WPF.
		if (Application.Current is not { } application)
			return;

		application.ThemeMode = Workbench.Tabs.Theme.IsDark ? ThemeMode.Dark : ThemeMode.Light;

		ApplyQuickPickVariant(application);
		ApplyMessageBoxVariant(application);
		ApplyTreeListVariant(application);
		ApplyDragAndDropVariant(application);

		ApplyVariant(application, EditorResourceKeys.DarkThemeUri, ClassicUri("Nickelony.CodeKit.Editor.Wpf"));
		ApplyVariant(application, LanguageFeaturesResourceKeys.DarkThemeUri, ClassicUri("Nickelony.CodeKit.LanguageFeatures.Wpf"));
		ApplyVariant(application, MarkdownResourceKeys.DarkThemeUri, ClassicUri("Nickelony.CodeKit.Markdown.Wpf"));
		ApplyVariant(application, ChatResourceKeys.DarkThemeUri, ClassicUri("Nickelony.CodeKit.Chat.Wpf"));
		ApplyVariant(application, DocumentViewsResourceKeys.DarkThemeUri, ClassicUri("Nickelony.CodeKit.Documents.Views.Wpf"));
		ApplyVariant(application, EditorAvalonDockResourceKeys.DarkThemeUri, ClassicUri("Nickelony.Toolkit.Docking.AvalonDock.Wpf"));
		ApplyVariant(application, ColorPickerResourceKeys.DarkThemeUri, ClassicUri("Nickelony.Toolkit.ColorPicker.Wpf"));
		ApplyVariant(application, NumericUpDownResourceKeys.DarkThemeUri, ClassicUri("Nickelony.Toolkit.NumericUpDown.Wpf"));

		// The tab strip and the tabs follow the keys above. The title bars of the panels, the drop overlays, the frames of the floating windows and the
		// glyph of the close button of a tab are AvalonDock's own chrome, which follows the theme of the manager.
		_dock.Root.Theme = Workbench.Tabs.Theme.IsDark ? new Vs2013DarkTheme() : new Vs2013LightTheme();

		// The Fluent rows are sized for touch, so the lists take a compact style based on the row style of the theme in force.
		var rowStyle = new Style(typeof(ListBoxItem), application.TryFindResource(typeof(ListBoxItem)) as Style);

		rowStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(left: 8, top: 2, right: 8, bottom: 2)));
		rowStyle.Setters.Add(new Setter(MinHeightProperty, 0.0));

		foreach (ListBox list in new[] { _outline, _problems, _references, _hierarchy, _searchResults }.Concat(_dragLists))
			list.ItemContainerStyle = rowStyle;

		// A style of its own would replace the Fluent row, which is what gives a tree row the foreground of the theme, so the tree builds on it too.
		var treeRowStyle = new Style(typeof(TreeViewItem), application.TryFindResource(typeof(TreeViewItem)) as Style);

		treeRowStyle.Setters.Add(new Setter(MinHeightProperty, 0.0));
		treeRowStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(left: 4, top: 2, right: 4, bottom: 2)));

		GroupTree.ItemContainerStyle = treeRowStyle;
	}

	// The quick pick shows Light until its Dark dictionary is merged into the application, and under high contrast it follows the system the way the
	// message box does.
	private void ApplyQuickPickVariant(Application application)
	{
		ResourceDictionary dark = _quickPickDark ??= new ResourceDictionary { Source = QuickPickResourceKeys.DarkThemeUri };

		application.Resources.MergedDictionaries.Remove(dark);

		if (Workbench.Tabs.Theme.IsDark && !SystemParameters.HighContrast)
			application.Resources.MergedDictionaries.Add(dark);
	}

	// The message box shows Light until its Dark dictionary is merged into the application. Under high contrast WPF selects the Classic dictionary
	// of the package by itself, and a merged Dark dictionary would outrank it, so the sample merges none then.
	private void ApplyMessageBoxVariant(Application application)
	{
		ResourceDictionary dark = _messageBoxDark ??= new ResourceDictionary { Source = MessageBoxResourceKeys.DarkThemeUri };

		application.Resources.MergedDictionaries.Remove(dark);

		if (Workbench.Tabs.Theme.IsDark && !SystemParameters.HighContrast)
			application.Resources.MergedDictionaries.Add(dark);
	}

	// The tree list shows Light until its Dark dictionary is merged into the application. Under high contrast WPF selects the Classic dictionary
	// of the package by itself, and NICKELONY_SAMPLE_HIGH_CONTRAST merges that dictionary without the system asking, which shows the keys read
	// from the system colors in force.
	private void ApplyTreeListVariant(Application application)
	{
		ResourceDictionary dark = _treeListDark ??= new ResourceDictionary { Source = TreeListResourceKeys.DarkThemeUri };

		ResourceDictionary classic = _treeListClassic ??= new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/Nickelony.Toolkit.TreeList.Wpf;component/Themes/Classic.xaml"),
		};

		application.Resources.MergedDictionaries.Remove(dark);
		application.Resources.MergedDictionaries.Remove(classic);

		if (Environment.GetEnvironmentVariable("NICKELONY_SAMPLE_HIGH_CONTRAST") is not null)
			application.Resources.MergedDictionaries.Add(classic);
		else if (Workbench.Tabs.Theme.IsDark && !SystemParameters.HighContrast)
			application.Resources.MergedDictionaries.Add(dark);
	}

	// The drop indicator and the drag preview show Light until the Dark dictionary of the drag and drop package is merged in, and
	// they follow the system colors under high contrast or under NICKELONY_SAMPLE_HIGH_CONTRAST, as the tree list does. The preview
	// window reads its keys from the explorer when a drag starts, so a theme switch reaches the next drag.
	private void ApplyDragAndDropVariant(Application application)
	{
		ResourceDictionary dark = _dragAndDropDark ??= new ResourceDictionary { Source = DragAndDropResourceKeys.DarkThemeUri };

		ResourceDictionary classic = _dragAndDropClassic ??= new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/Nickelony.Toolkit.DragAndDrop.Wpf;component/Themes/Classic.xaml"),
		};

		application.Resources.MergedDictionaries.Remove(dark);
		application.Resources.MergedDictionaries.Remove(classic);

		if (Environment.GetEnvironmentVariable("NICKELONY_SAMPLE_HIGH_CONTRAST") is not null)
			application.Resources.MergedDictionaries.Add(classic);
		else if (Workbench.Tabs.Theme.IsDark && !SystemParameters.HighContrast)
			application.Resources.MergedDictionaries.Add(dark);
	}

	// A package of the editor shows Light until its Dark dictionary is merged into the application, and it follows the system colors under high
	// contrast and under NICKELONY_SAMPLE_HIGH_CONTRAST, the way the Toolkit controls do.
	private void ApplyVariant(Application application, Uri darkUri, Uri classicUri)
	{
		ResourceDictionary dark = VariantDictionary(darkUri);
		ResourceDictionary classic = VariantDictionary(classicUri);

		application.Resources.MergedDictionaries.Remove(dark);
		application.Resources.MergedDictionaries.Remove(classic);

		if (Environment.GetEnvironmentVariable("NICKELONY_SAMPLE_HIGH_CONTRAST") is not null)
			application.Resources.MergedDictionaries.Add(classic);
		else if (Workbench.Tabs.Theme.IsDark && !SystemParameters.HighContrast)
			application.Resources.MergedDictionaries.Add(dark);
	}

	private ResourceDictionary VariantDictionary(Uri source)
	{
		if (!_variantDictionaries.TryGetValue(source, out ResourceDictionary? dictionary))
			_variantDictionaries[source] = dictionary = new ResourceDictionary { Source = source };

		return dictionary;
	}

	private static Uri ClassicUri(string assembly) => new($"pack://application:,,,/{assembly};component/Themes/Classic.xaml");

	private void ShowServers() => _servers.Text = $"{Workbench.Servers.LuaFeaturesDescription}    {Workbench.Servers.RoslynDescription}";

	private void ShowIndentation()
	{
		_indentation.Text = Workbench.Format.IndentationDescription;
		_indentation.ToolTip = Workbench.Format.IndentationToolTip;

		foreach ((bool insertSpaces, int size, MenuItem item) in _indentationSizes)
			item.IsChecked = Workbench.Format.UsesIndentation(insertSpaces, size);
	}

	// A click on the indentation in the status bar lists the sizes for spaces and for tabs, then the commands that convert the text.
	private void CreateIndentationMenu()
	{
		_indentationMenu.Items.Add(CreateIndentationSizeMenu("Indent using _spaces", insertSpaces: true));
		_indentationMenu.Items.Add(CreateIndentationSizeMenu("Indent using _tabs", insertSpaces: false));
		_indentationMenu.Items.Add(new Separator());

		foreach (SampleCommand command in Workbench.Commands.IndentationCommands)
			_indentationMenu.Items.Add(CreateMenuItem(command));

		_indentation.MouseLeftButtonUp += (_, _) =>
		{
			_indentationMenu.PlacementTarget = _indentation;
			_indentationMenu.IsOpen = true;
		};
	}

	private MenuItem CreateIndentationSizeMenu(string caption, bool insertSpaces)
	{
		var menu = new MenuItem { Header = caption };

		foreach (int size in SampleDocumentFormat.IndentationSizes)
		{
			MenuItem item = CreateCheckItem(
				size.ToString(System.Globalization.CultureInfo.InvariantCulture),
				() => Workbench.Format.UseIndentation(insertSpaces, size)
			);

			_indentationSizes.Add((insertSpaces, size, item));
			menu.Items.Add(item);
		}

		return menu;
	}

	// The other view of a split follows the publication of the active one, and the document already holds the new style when that view's text changes,
	// so the status shows it then and does not wait for the next change event of the document.
	private void ShowFormatOfOtherView(SamplePane pane)
	{
		if (Workbench.Tabs.ActivePane is { } active && active != pane && SampleDocuments.PathComparer.Equals(active.FilePath, pane.FilePath))
			ShowFormat();
	}

	private void ShowFormat()
	{
		_encoding.Text = Workbench.Format.EncodingDescription;
		_encoding.ToolTip = Workbench.Format.EncodingToolTip;
		_lineTerminator.Text = Workbench.Format.LineTerminatorDescription;
		_lineTerminator.ToolTip = Workbench.Format.LineTerminatorToolTip;

		foreach ((TextFileFormat format, MenuItem item) in _reopenEncodings)
			item.IsChecked = Workbench.Format.UsesEncoding(format.Encoding);

		foreach ((TextFileFormat format, MenuItem item) in _saveEncodings)
			item.IsChecked = Workbench.Format.UsesFormat(format);

		foreach ((LineTerminator terminator, MenuItem item) in _lineTerminators)
			item.IsChecked = Workbench.Format.UsesLineTerminator(terminator);
	}

	// A click on the encoding in the status bar lists the encodings to reopen the file with and to save it with; a click on the line terminators
	// lists the terminators the text converts to.
	private void CreateFormatMenus()
	{
		var reopen = new MenuItem { Header = "_Reopen with encoding" };

		foreach (TextFileFormat format in SampleEncodings.Formats.DistinctBy(format => format.Encoding))
		{
			MenuItem item = CreateCheckItem(format.Encoding.DisplayName, () => _ = Workbench.Format.ReopenWithEncodingAsync(format));

			_reopenEncodings.Add((format, item));
			reopen.Items.Add(item);
		}

		var save = new MenuItem { Header = "_Save with encoding" };

		foreach (TextFileFormat format in SampleEncodings.Formats)
		{
			MenuItem item = CreateCheckItem(format.EncodingDisplayName, () => _ = Workbench.Format.SaveWithEncodingAsync(format));

			_saveEncodings.Add((format, item));
			save.Items.Add(item);
		}

		_encodingMenu.Items.Add(reopen);
		_encodingMenu.Items.Add(save);

		_encoding.MouseLeftButtonUp += (_, _) =>
		{
			_encodingMenu.PlacementTarget = _encoding;
			_encodingMenu.IsOpen = true;
		};

		foreach (LineTerminator terminator in SampleDocumentFormat.LineTerminators)
		{
			MenuItem item = CreateCheckItem(SampleDocumentFormat.GetLabel(terminator), () => _ = Workbench.Format.UseLineTerminatorAsync(terminator));

			_lineTerminators.Add((terminator, item));
			_lineTerminatorMenu.Items.Add(item);
		}

		_lineTerminator.MouseLeftButtonUp += (_, _) =>
		{
			_lineTerminatorMenu.PlacementTarget = _lineTerminator;
			_lineTerminatorMenu.IsOpen = true;
		};
	}

	private void ShowCaret()
	{
		if (Workbench.Tabs.ActivePane?.Editor.TextArea.Caret is { } caret)
			_caret.Text = $"Ln {caret.Line}, Col {caret.Column}";
		else
			_caret.Text = string.Empty;
	}

	// The dock follows the layout by itself, so a change only has to give each document the title and the marker that the panes answer now.
	private void SyncTabs()
	{
		_dock.Refresh();
		SelectActiveTab();
	}

	// The bar of the symbol path sits above the editor, and it is hidden while the pane has no symbols. The find bar sits over the editor.
	private static DockPanel CreatePaneContent(SamplePane pane)
	{
		var content = new DockPanel();

		DockPanel.SetDock(pane.Session.Breadcrumbs, Dock.Top);

		content.Children.Add(pane.Session.Breadcrumbs);

		// The find bar floats over the top-right corner of the editor, so it hides nothing while it is closed, and the overview ruler sits beside the editor.
		var editorArea = new Grid();

		editorArea.ColumnDefinitions.Add(new ColumnDefinition());
		editorArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

		editorArea.Children.Add(pane.Editor);
		editorArea.Children.Add(pane.Session.Search.Bar);
		editorArea.Children.Add(pane.Session.Overview.Ruler);

		Grid.SetColumn(pane.Session.Overview.Ruler, 1);

		content.Children.Add(editorArea);

		return content;
	}

	// A floating window has input of its own, so it routes its strokes to the same bindings as this window does.
	private Attachment AttachKeyBindings(Window window)
	{
		SampleKeyBindings keys = Workbench.Commands.KeyBindings;

		void HandleKeyDown(object sender, KeyEventArgs e) => e.Handled |= keys.HandleKeyDown(e);
		void HandleKeyUp(object sender, KeyEventArgs e) => keys.HandleKeyUp(e);
		void HandleMouseDown(object sender, MouseButtonEventArgs e) => keys.HandleMouseDown(e);

		window.PreviewKeyDown += HandleKeyDown;
		window.PreviewKeyUp += HandleKeyUp;
		window.MouseDown += HandleMouseDown;

		IDisposable cancellation = keys.CancelPendingChordsOnFocusLoss(window);

		return new Attachment(() =>
		{
			window.PreviewKeyDown -= HandleKeyDown;
			window.PreviewKeyUp -= HandleKeyUp;
			window.MouseDown -= HandleMouseDown;

			cancellation.Dispose();
		});
	}

	private sealed class Attachment(Action detach) : IDisposable
	{
		public void Dispose() => detach();
	}

	// The control of a tab is made once, when the dock makes the document of the tab, and it stays the same while the document moves between groups and
	// windows.
	private UIElement CreateTabContent(EditorTab editorTab)
	{
		if (editorTab.Tag is SamplePane pane)
		{
			UIElement content = CreatePaneContent(pane);

			pane.Editor.ContextMenu = CreateEditorMenu();

			// A right press puts the caret under the pointer before the menu opens, unless it lands inside the selection, so Cut and Copy keep
			// their text. A middle press puts it there too, because the command of that gesture acts at the caret.
			pane.Editor.PreviewMouseRightButtonDown += (_, e) =>
			{
				TextArea textArea = pane.Editor.TextArea;

				if (!(textArea.TryGetOffsetOverText(e.GetPosition(textArea), out int offset) && textArea.Selection.Contains(offset)))
					_ = pane.Editor.TryMoveCaretToPointerPosition();
			};

			pane.Editor.PreviewMouseDown += (_, e) =>
			{
				if (e.ChangedButton == MouseButton.Middle)
					_ = pane.Editor.TryMoveCaretToPointerPosition();
			};

			pane.Editor.TextArea.Caret.PositionChanged += (_, _) => ShowCaret();
			pane.Editor.TextChanged += (_, _) => ShowFormatOfOtherView(pane);
			pane.View.DirtyChanged += (_, _) => _dock.Refresh();

			// Every group shows a selected tab, so a click into the editor of another group makes its pane the active one.
			pane.Editor.TextArea.GotKeyboardFocus += (_, _) =>
			{
				Workbench.Tabs.ActivePane = pane;
				Workbench.Tabs.IsExplorerFocused = false;
			};

			return content;
		}

		return editorTab.Tag is MarkdownPreviewView preview ? preview.Content : new TextBlock { Text = "No view" };
	}

	// A right press on the header of a tab makes it the active one first, so the commands of the menu act on the tab that was pressed.
	private ContextMenu? CreateTabMenu(EditorTab editorTab)
	{
		Workbench.Tabs.Layout.Activate(editorTab);
		return CommandSurfaceEmitter.CreateContextMenu(Workbench.Commands.Surface, () => Workbench.Commands.TabContextMenu);
	}

	private static string GetTitle(EditorTab editorTab)
	{
		return editorTab.Tag switch
		{
			SamplePane pane => pane.Title,
			MarkdownPreviewView preview => preview.Title,
			_ => "Preview",
		};
	}

	private static bool IsDirty(EditorTab editorTab) => editorTab.Tag is SamplePane pane && pane.View.IsDirty;

	private void SelectActiveTab()
	{
		// A document without a file is in no folder.
		if (Workbench.Tabs.ActivePane is { IsUntitled: false } pane)
			Workbench.Explorer.RequestReveal(pane.FilePath, ExplorerView.ScrollIntoView);

		ShowCaret();
		ShowIndentation();
		ShowFormat();
	}

	// The menu lists the commands of the editor each time it opens, and the menu key opens it for the focused editor.
	private ContextMenu CreateEditorMenu() =>
		CommandSurfaceEmitter.CreateContextMenu(Workbench.Commands.Surface, () => Workbench.Commands.EditorContextMenu);

	// The Fluent template draws the mark of a menu item only when the item is checkable, and a checkable item toggles itself on a click, so the
	// click shows the status again, which sets each mark from the state of the document.
	private MenuItem CreateCheckItem(string caption, Action execute)
	{
		MenuItem item = CreateMenuItem(caption, execute);
		item.IsCheckable = true;

		item.Click += (_, _) =>
		{
			ShowIndentation();
			ShowFormat();
		};

		return item;
	}

	/// <summary>The status line, which a test reads.</summary>
	internal TextBlock StatusLine { get; } = new() { TextTrimming = TextTrimming.CharacterEllipsis };

	/// <summary>The items of the status bar menus that carry a check mark, which a test reads.</summary>
	internal IReadOnlyList<MenuItem> CheckableStatusItems =>
		[
			.. _indentationSizes.Select(entry => entry.Item),
			.. _reopenEncodings.Select(entry => entry.Item),
			.. _saveEncodings.Select(entry => entry.Item),
			.. _lineTerminators.Select(entry => entry.Item),
		];

	private static MenuItem CreateMenuItem(string caption, Action execute)
	{
		var item = new MenuItem { Header = caption };
		item.Click += (_, _) => execute();

		return item;
	}

	// The explorer is a tree list over the tree of the workbench, so it keeps the folders the user opened and its selection through every change.
	private TreeListView CreateTreeList(ITreeListController controller, ITreeListDragCoordinator coordinator, Func<string?, string?> glyphs) =>
		new(controller, coordinator, exception => Workbench.StatusBar.Report($"Failed: {exception.Message}")) { GetIconGlyph = glyphs };

	private static string? ExplorerGlyph(string? iconKey) => iconKey is null ? null : (iconKey == "folder" ? "\U0001F4C1" : "\U0001F4C4");

	// The reference models and the slots side by side: a drag from the left list copies models into the right one. The shelf and the spare list are
	// plain list boxes under the same hub, so models move and copy between them and the trees with the two attached properties and no code of the list.
	private Grid CreateAssetBins()
	{
		var grid = new Grid();

		grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		grid.RowDefinitions.Add(new RowDefinition());

		(string Caption, UIElement Content)[] columns =
		[
			("Reference models (copy only)", _models),
			("Slots (drop models here)", _slots),
			("Shelf (reorder, drop models or files)", CreateModelList("ShelfList", Workbench.DragLists.Shelf, Workbench.DragLists.ShelfDrop)),
			("Spare (Ctrl copies)", CreateModelList("SpareList", Workbench.DragLists.Spare, Workbench.DragLists.SpareDrop)),
		];

		for (int column = 0; column < columns.Length; column++)
		{
			var caption = new TextBlock { Text = columns[column].Caption, Margin = new Thickness(4) };

			grid.ColumnDefinitions.Add(new ColumnDefinition());

			Grid.SetColumn(caption, column);
			Grid.SetColumn(columns[column].Content, column);

			Grid.SetRow(columns[column].Content, 1);

			grid.Children.Add(caption);
			grid.Children.Add(columns[column].Content);
		}

		return grid;
	}

	// The build steps reorder inside their phase: the policy of the list refuses a drop beside a step of another phase and says why, and Alt+Up and Alt+Down
	// move the selected steps through the same policy.
	private Grid CreateBuildSteps()
	{
		var grid = new Grid();

		grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		grid.RowDefinitions.Add(new RowDefinition());

		var steps = new ListBox { ItemsSource = Workbench.DragLists.Steps, SelectionMode = SelectionMode.Extended };

		AutomationProperties.SetAutomationId(steps, "StepsList");

		_dragLists.Add(steps);

		DragAndDropBehavior.SetIsDragSource(steps, true);
		DragAndDropBehavior.SetIsDropTarget(steps, true);
		DragAndDropBehavior.SetDropPolicy(steps, Workbench.DragLists.StepDrop);
		DragAndDropBehavior.SetReportFault(steps, ReportDragFault);

		var caption = new TextBlock
		{
			Text = "Build steps stay in their phase; Alt+Up and Alt+Down move the selected steps",
			Margin = new Thickness(4),
		};

		Grid.SetRow(steps, 1);

		grid.Children.Add(caption);
		grid.Children.Add(steps);

		return grid;
	}

	/// <summary>The docking manager of the window, whose panels a test hides and shows.</summary>
	internal DockingManager DockManager => _dock.Root;

	/// <summary>The tree of the Nested lists tab, which a test reads.</summary>
	internal TreeView GroupTree { get; private set; } = new();

	// A tree of groups and an inbox of models under the one hub of the window: a node lands before, after or inside another, a model moves between the tree
	// and the inbox, and a group that the pointer rests on expands.
	private Grid CreateNestedLists()
	{
		var grid = new Grid();

		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		grid.RowDefinitions.Add(new RowDefinition());

		var groups = new HierarchicalDataTemplate(typeof(SampleGroup)) { ItemsSource = new Binding { Converter = SampleGroupConverter.Children } };
		var text = new FrameworkElementFactory(typeof(TextBlock));

		text.SetBinding(TextBlock.TextProperty, new Binding { Converter = SampleGroupConverter.Name });
		groups.VisualTree = text;

		var tree = new TreeView { ItemsSource = Workbench.DragLists.Outline };

		tree.Resources.Add(new DataTemplateKey(typeof(SampleGroup)), groups);

		GroupTree = tree;
		AutomationProperties.SetAutomationId(tree, "GroupTree");

		DragAndDropBehavior.SetHub(tree, Workbench.DragHub);
		DragAndDropBehavior.SetIsDragSource(tree, true);
		DragAndDropBehavior.SetIsDropTarget(tree, true);
		DragAndDropBehavior.SetSourcePolicy(tree, Workbench.DragLists.OutlineSource);
		DragAndDropBehavior.SetDropPolicy(tree, Workbench.DragLists.OutlineDrop);
		DragAndDropBehavior.SetReportFault(tree, ReportDragFault);

		ListBox inbox = CreateModelList("InboxList", Workbench.DragLists.Inbox, Workbench.DragLists.InboxDrop);

		var treeCaption = new TextBlock { Text = "Groups (drop before, after or inside a node)", Margin = new Thickness(4) };
		var inboxCaption = new TextBlock { Text = "Inbox (models move to and from the tree)", Margin = new Thickness(4) };

		Grid.SetColumn(inboxCaption, 1);
		Grid.SetColumn(inbox, 1);

		Grid.SetRow(tree, 1);
		Grid.SetRow(inbox, 1);

		grid.Children.Add(treeCaption);
		grid.Children.Add(inboxCaption);
		grid.Children.Add(tree);
		grid.Children.Add(inbox);

		return grid;
	}

	private ListBox CreateModelList(string id, ObservableCollection<SampleModel> models, IDropPolicy dropPolicy)
	{
		var list = new ListBox { ItemsSource = models, SelectionMode = SelectionMode.Extended };

		AutomationProperties.SetAutomationId(list, id);

		_dragLists.Add(list);

		// One hub for the window, so a model dragged out of a list or a tree is found by every other list and tree of the window.
		DragAndDropBehavior.SetHub(list, Workbench.DragHub);
		DragAndDropBehavior.SetIsDragSource(list, true);
		DragAndDropBehavior.SetIsDropTarget(list, true);
		DragAndDropBehavior.SetSourcePolicy(list, Workbench.DragLists.ModelSource);
		DragAndDropBehavior.SetDropPolicy(list, dropPolicy);
		DragAndDropBehavior.SetReportFault(list, ReportDragFault);

		return list;
	}

	private void ReportDragFault(Exception exception) => Workbench.StatusBar.Report($"Failed: {exception.Message}");

	private async Task ExpandAsync(string path)
	{
		try
		{
			await Workbench.Explorer.Controller.ExpandAsync(path);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			Workbench.StatusBar.Report($"Failed: {exception.Message}");
		}
	}

	// A menu that opens takes the keyboard focus while it is open, and the command it runs belongs to the part that had the focus before.
	private static bool IsInMenu(DependencyObject? element)
	{
		for (
			DependencyObject? node = element;
			node is not null;
			node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node)
		)
		{
			if (node is Menu or System.Windows.Controls.ContextMenu or MenuItem)
				return true;
		}

		return false;
	}

	private async Task UndoExplorerAsync(bool redo)
	{
		try
		{
			Workbench.StatusBar.Report(redo ? await Workbench.Explorer.RedoAsync() : await Workbench.Explorer.UndoAsync());
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			Workbench.StatusBar.Report($"Failed: {exception.Message}");
		}
	}

	private ContextMenu CreateExplorerMenu()
	{
		var menu = new ContextMenu();
		menu.Items.Add(CreateMenuItem("_Open", OpenSelectedFile));

		// A file that no candidate encoding decodes opens here, because the chosen encoding replaces the candidates for that file.
		var openWith = new MenuItem { Header = "Open with _encoding" };

		foreach (TextFileFormat format in SampleEncodings.Formats.DistinctBy(format => format.Encoding))
			openWith.Items.Add(CreateMenuItem(format.Encoding.DisplayName, () => OpenSelectedFileWith(format.Encoding)));

		menu.Items.Add(openWith);
		menu.Items.Add(new Separator());
		menu.Items.Add(CreateMenuItem("_New file", () => _ = Workbench.Explorer.BeginCreateAsync(isFolder: false)));
		menu.Items.Add(CreateMenuItem("New f_older", () => _ = Workbench.Explorer.BeginCreateAsync(isFolder: true)));
		menu.Items.Add(CreateMenuItem("Fi_lter the rows", Workbench.Explorer.Controller.BeginFilter));
		menu.Items.Add(new Separator());
		menu.Items.Add(CreateMenuItem("_Rename", () => Workbench.Explorer.Controller.BeginRename()));
		menu.Items.Add(CreateMenuItem("_Delete", () => _ = OpenSelectedAsync(SampleDialogKind.DeleteEntry)));
		menu.Items.Add(new Separator());
		menu.Items.Add(CreateMenuItem("C_ut", () => RunExplorerClipboard(TreeListClipboardKind.Cut)));
		menu.Items.Add(CreateMenuItem("_Copy", () => RunExplorerClipboard(TreeListClipboardKind.Copy)));
		menu.Items.Add(CreateMenuItem("_Paste", () => RunExplorerClipboard(TreeListClipboardKind.Paste)));
		menu.Items.Add(new Separator());
		menu.Items.Add(CreateMenuItem("_Undo", () => _ = UndoExplorerAsync(redo: false)));
		menu.Items.Add(CreateMenuItem("Re_do", () => _ = UndoExplorerAsync(redo: true)));
		menu.Items.Add(new Separator());
		menu.Items.Add(CreateMenuItem("Select for compar_e", SelectForCompare));
		menu.Items.Add(CreateMenuItem("Compare with se_lected", CompareWithSelected));
		menu.Items.Add(CreateMenuItem("Re_view as change to the active file", ReviewSelectedAsChange));
		menu.Items.Add(new Separator());
		menu.Items.Add(CreateMenuItem("Merge: pick as _base", () => PickForMerge("base", path => _mergeBase = path)));
		menu.Items.Add(CreateMenuItem("Merge: pick as curren_t", () => PickForMerge("current", path => _mergeCurrent = path)));
		menu.Items.Add(CreateMenuItem("Merge: pick as inco_ming", () => PickForMerge("incoming", path => _mergeIncoming = path)));
		menu.Items.Add(CreateMenuItem("Merge the pi_cked files", MergePicked));

		return menu;
	}

	private string? SelectedEntry() => Workbench.Explorer.SelectedPath;

	private string? _mergeBase;
	private string? _mergeCurrent;
	private string? _mergeIncoming;

	private void PickForMerge(string role, Action<string> pick)
	{
		if (SelectedEntry() is { } path && File.Exists(path))
		{
			pick(path);
			Workbench.StatusBar.Report($"Picked {Path.GetFileName(path)} as the {role} of a merge.");
		}
	}

	private void MergePicked()
	{
		if (_mergeBase is not { } baseFile || _mergeCurrent is not { } currentFile || _mergeIncoming is not { } incomingFile)
		{
			Workbench.StatusBar.Report("Pick a base, a current and an incoming file first.");
			return;
		}

		new SampleMergeWindow(
			title: $"Merge {Path.GetFileName(currentFile)} and {Path.GetFileName(incomingFile)}",
			baseFile,
			currentFile,
			incomingFile
		)
		{
			Owner = this,
		}.Show();
	}

	// The user accepts or rejects each hunk of the selected file as a change to the active document.
	private void ReviewSelectedAsChange()
	{
		if (SelectedEntry() is not { } path || !File.Exists(path))
		{
			Workbench.StatusBar.Report("Select a file to review as a change to the active file.");
			return;
		}

		_ = ReviewAsync(path);
	}

	private async Task ReviewAsync(string path)
	{
		try
		{
			await Workbench.Reviews.ReviewFileAsync(path);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			Workbench.StatusBar.Report($"Failed: {exception.Message}");
		}
	}

	private void ShowReview(ReviewRequestedEventArgs request) => new SampleReviewWindow(request) { Owner = this }.Show();

	private string? _compareAnchor;

	private void SelectForCompare()
	{
		if (SelectedEntry() is { } path && File.Exists(path))
		{
			_compareAnchor = path;
			Workbench.StatusBar.Report($"Selected {Path.GetFileName(path)} for compare.");
		}
	}

	private void CompareWithSelected()
	{
		if (_compareAnchor is not { } left || SelectedEntry() is not { } right || !File.Exists(right))
		{
			Workbench.StatusBar.Report("Select a file for compare first, then choose another file.");
			return;
		}

		ShowDiff(
			title: $"{Path.GetFileName(left)} and {Path.GetFileName(right)}",
			original: File.ReadAllText(left),
			modified: File.ReadAllText(right),
			apply: null
		);
	}

	private void ShowDiff(string title, string original, string modified, Action<string>? apply) =>
		new SampleDiffWindow(title, originalText: original, modifiedText: modified, apply) { Owner = this }.Show();

	private void HandleExplorerActivated(object? sender, ItemsActivatedEventArgs<string> e) => OpenFiles(e.Keys);

	private void HandleExplorerDeleteRequested(object? sender, DeleteRequestedEventArgs<string> e) =>
		_ = OpenAsync(SampleDialogKind.DeleteEntry, e.Keys[0]);

	private void HandleExplorerClipboardRequested(object? sender, ClipboardRequestedEventArgs<string> e) =>
		_ = Workbench.Entries.RunClipboardAsync(e.Kind, e.Keys);

	// The menu acts on the selection as the keys do: cut and copy take the selected entries, and a paste goes into the selected one.
	private void RunExplorerClipboard(TreeListClipboardKind kind)
	{
		IReadOnlyList<string> paths =
			kind == TreeListClipboardKind.Paste ? (SelectedEntry() is { } selected ? [selected] : []) : Workbench.Explorer.SelectedRootPaths;

		_ = Workbench.Entries.RunClipboardAsync(kind, paths);
	}

	// A move or a copy that meets an item of the same name asks once, before it changes anything, whether to replace the items or keep both.
	private async Task<FileConflictPolicy> DecideConflictsAsync(IReadOnlyList<FileConflict> conflicts)
	{
		string first = Path.GetFileName(conflicts[0].DestinationPath);

		MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
			owner: this,

			message: conflicts.Count == 1
				? $"{first} exists already in the target folder."
				: $"{first} and {conflicts.Count - 1} more exist already in the target folder.",

			caption: "Name conflict",
			buttons: MessageBoxButtons.YesNoCancel,
			icon: MessageBoxIcon.Question,
			defaultButton: MessageBoxDefaultButton.Button2,

			options: MessageBoxPresentationOptions.Default with
			{
				Labels = MessageBoxLabels.Default with { Yes = "_Replace", No = "_Keep both" },
			}
		);

		return answer switch
		{
			MessageBoxOutcome.Yes => FileConflictPolicy.Overwrite,
			MessageBoxOutcome.No => FileConflictPolicy.KeepBoth,
			_ => FileConflictPolicy.Cancel,
		};
	}

	// A drag that moves entries asks first. The second button moves and stops the question for the rest of the session.
	private async Task<bool> AskMoveAsync(FileMoveRequest request)
	{
		MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
			owner: this,
			message: SampleExplorer.DescribeMove(request),
			caption: "Move",
			buttons: MessageBoxButtons.YesNoCancel,
			icon: MessageBoxIcon.Question,
			defaultButton: MessageBoxDefaultButton.Button1,

			options: MessageBoxPresentationOptions.Default with
			{
				Labels = MessageBoxLabels.Default with { Yes = "_Move", No = "Move, _do not ask again" },
			}
		);

		if (answer == MessageBoxOutcome.No)
			Workbench.Explorer.AskBeforeMove = false;

		return answer is MessageBoxOutcome.Yes or MessageBoxOutcome.No;
	}

	private void OpenFiles(IReadOnlyList<string> paths)
	{
		foreach (string path in Workbench.Explorer.Activate(paths))
			_ = Workbench.Commands.OpenFromExplorerAsync(path);
	}

	private void OpenSelectedFile()
	{
		if (SelectedEntry() is { } path)
			OpenFiles([path]);
	}

	private void OpenSelectedFileWith(TextEncoding encoding)
	{
		if (SelectedEntry() is { } path && File.Exists(path))
			_ = Workbench.Format.OpenWithEncodingAsync(path, encoding);
	}

	private Task OpenSelectedAsync(SampleDialogKind dialog) => SelectedEntry() is { } path ? OpenAsync(dialog, path) : Task.CompletedTask;

	private Menu CreateMenu()
	{
		Menu menu = CommandSurfaceEmitter.CreateMenu(Workbench.Commands.Surface);

		KeepExit(menu);
		KeepLast(menu, CreateLayoutMenu());

		return menu;
	}

	// The File menu is the first one the catalog names, and the window adds the command that only it can run. The surface writes the menu bar again
	// when it is rebuilt and when the bar loads again, as a change of theme makes it, so the new File menu gets the command each time.
	private void KeepExit(Menu menu)
	{
		void Add()
		{
			if (
				menu.Items.Count == 0
				|| menu.Items[0] is not MenuItem file
				|| file.Items.OfType<MenuItem>().Any(item => Equals(item.Tag, ExitItemTag))
			)
			{
				return;
			}

			var exit = new MenuItem { Header = "E_xit", Tag = ExitItemTag };
			exit.Click += (_, _) => Close();

			file.Items.Add(new Separator());
			file.Items.Add(exit);
		}

		((INotifyCollectionChanged)menu.Items).CollectionChanged += (_, _) => Add();

		Add();
	}

	// The surface fills the menu bar again when the catalog changes, so the menu that only this window has is put after the menus of the surface each time.
	private static void KeepLast(Menu menu, MenuItem item)
	{
		bool isMoving = false;

		void Put()
		{
			if (isMoving || (menu.Items.Count > 0 && ReferenceEquals(menu.Items[^1], item)))
				return;

			isMoving = true;

			menu.Items.Remove(item);
			_ = menu.Items.Add(item);

			isMoving = false;
		}

		((INotifyCollectionChanged)menu.Items).CollectionChanged += (_, _) => Put();

		Put();
	}

	/// <summary>
	/// The saved layouts and the commands that save, switch and delete them, which the window lists each time
	/// the menu opens.
	/// </summary>
	internal SampleDockState DockState { get; }

	/// <summary>The list of the explorer, which a test focuses.</summary>
	internal TreeListView ExplorerView { get; }

	// The menu is the window's: the store of layouts keeps the names and the state, and the menu lists them and runs the four things the user does.
	/// <summary>The Layout menu, which a test opens.</summary>
	internal MenuItem LayoutMenu { get; private set; } = new();

	private MenuItem CreateLayoutMenu()
	{
		var menu = new MenuItem { Header = "_Layout" };

		LayoutMenu = menu;

		// A menu with no item shows no submenu, so one placeholder stands until the menu opens and lists the layouts.
		_ = menu.Items.Add(new MenuItem());

		menu.SubmenuOpened += (_, _) => FillLayoutMenu(menu);

		return menu;
	}

	private void FillLayoutMenu(MenuItem menu)
	{
		DockingLayoutStore layouts = DockState.Layouts;
		menu.Items.Clear();

		var defaults = new MenuItem
		{
			Header = "_Default layout",
			IsCheckable = true,
			IsChecked = layouts.ActiveName is null,
		};

		defaults.Click += (_, _) => _ = DockState.SwitchLayout(name: null);
		_ = menu.Items.Add(defaults);

		if (layouts.Layouts.Count > 0)
			_ = menu.Items.Add(new Separator());

		foreach (DockingNamedLayout layout in layouts.Layouts)
		{
			string name = layout.Name;

			var item = new MenuItem
			{
				Header = name.Replace("_", "__", StringComparison.Ordinal),
				IsCheckable = true,
				IsChecked = string.Equals(name, layouts.ActiveName, StringComparison.OrdinalIgnoreCase),
			};

			item.Click += (_, _) => _ = DockState.SwitchLayout(name);

			_ = menu.Items.Add(item);
		}

		_ = menu.Items.Add(new Separator());

		var save = new MenuItem { Header = "_Save layout as..." };
		var delete = new MenuItem { Header = "De_lete layout", IsEnabled = layouts.ActiveName is not null };

		save.Click += (_, _) => SaveLayoutAs();
		delete.Click += (_, _) => _ = DockState.DeleteLayout();

		_ = menu.Items.Add(save);
		_ = menu.Items.Add(delete);
	}

	private void SaveLayoutAs()
	{
		string? name = new SampleInputWindow(
			title: "Save layout",
			prompt: "Name of the layout",
			accept: "Save",
			initialText: DockState.Layouts.ActiveName ?? string.Empty
		).Ask(this);

		if (!string.IsNullOrWhiteSpace(name))
			DockState.SaveLayout(name);
	}

	private MenuItem CreateMenuItem(SampleCommand command)
	{
		var item = new MenuItem { Header = command.Caption, InputGestureText = Workbench.Commands.KeyBindings.GetShortcutText(command.Id) };
		item.Click += (_, _) => Workbench.Commands.RunCommand(command.Id);
		_menuItems.Add((command, item));

		return item;
	}

	private void ShowShortcuts()
	{
		// The shortcut is the display text of the key bindings, so a rebinding shows in the menu at once.
		foreach ((SampleCommand command, MenuItem item) in _menuItems)
			item.InputGestureText = Workbench.Commands.KeyBindings.GetShortcutText(command.Id);
	}

	// The explorer, the outline and the lists are panels of the dock, and the dock draws the splitters that let each part take the room it needs.
	private DockingManager CreateBody()
	{
		var filter = new TextBox { Margin = new Thickness(left: 0, top: 0, right: 0, bottom: 4), ToolTip = "Filter the outline" };
		filter.TextChanged += (_, _) => Workbench.Panels.OutlineFilter = filter.Text;

		var outline = new DockPanel();
		DockPanel.SetDock(filter, Dock.Top);

		outline.Children.Add(filter);
		outline.Children.Add(_outline);

		_dock.AddPanel(
			new DockedPanel
			{
				Id = "explorer",
				Title = "Explorer",
				Content = ExplorerView,
				Side = DockedPanelSide.Left,
				Size = 250,
				MinWidth = 120,
			}
		);

		_dock.AddPanel(
			new DockedPanel
			{
				Id = "outline",
				Title = "Outline",
				Content = outline,
				Side = DockedPanelSide.Left,
				Size = 250,
				MinWidth = 120,
			}
		);

		_dock.AddPanel(
			new DockedPanel
			{
				Id = "lists",
				Title = "Lists",
				Content = _lists,
				Side = DockedPanelSide.Bottom,
				Size = 180,
				MinHeight = 80,
			}
		);

		// A double click on the header of a tab keeps it open.
		_dock.Root.MouseDoubleClick += (_, e) =>
		{
			if (e.OriginalSource is DependencyObject source && _dock.TabOfHeader(source) is { IsOpen: true } tab)
				Workbench.Tabs.Layout.KeepOpen(tab);
		};

		return _dock.Root;
	}

	private Border CreateStatusBar()
	{
		var bar = new DockPanel { Margin = new Thickness(left: 8, top: 3, right: 8, bottom: 3) };

		DockPanel.SetDock(_servers, Dock.Right);
		DockPanel.SetDock(_caret, Dock.Right);
		DockPanel.SetDock(_indentation, Dock.Right);
		DockPanel.SetDock(_encoding, Dock.Right);
		DockPanel.SetDock(_lineTerminator, Dock.Right);

		bar.Children.Add(_servers);
		bar.Children.Add(_caret);
		bar.Children.Add(_lineTerminator);
		bar.Children.Add(_encoding);
		bar.Children.Add(_indentation);
		bar.Children.Add(StatusLine);

		return new Border
		{
			Child = bar,
			BorderThickness = new Thickness(left: 0, top: 1, right: 0, bottom: 0),
			BorderBrush = Brushes.Gray,
		};
	}

	// A message box cannot close itself when the bridge stops waiting, so an answer that comes late changes nothing.
	private async Task<bool> ApproveAgentRunAsync(string command, string client, CancellationToken cancellationToken)
	{
		return await Dispatcher.InvokeAsync(
			() =>
				MessageBox.Show(
					owner: this,
					messageBoxText: $"The agent client \"{client}\" (a name it chose) asks to run \"{command}\". Allow this command for the session?",
					caption: "Agent bridge",
					button: MessageBoxButton.YesNo
				) == MessageBoxResult.Yes,

			System.Windows.Threading.DispatcherPriority.Normal,
			cancellationToken
		);
	}

	private async Task<bool> ConfirmReplaceInFilesAsync(int fileCount, int matchCount)
	{
		MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
			owner: this,
			message: $"Replace {matchCount} match(es) in {fileCount} file(s)? A file with an open tab keeps the change unsaved and can be undone, and any other file is saved.",
			caption: "Replace in files",
			buttons: MessageBoxButtons.YesNo,
			icon: MessageBoxIcon.Question,
			defaultButton: MessageBoxDefaultButton.Button2
		);

		return answer == MessageBoxOutcome.Yes;
	}

	private async Task<bool> ConfirmAnnotatedEditAsync(IReadOnlyList<ChangeAnnotationGroup> groups, CancellationToken cancellationToken)
	{
		string changes = string.Join(
			Environment.NewLine,

			groups.Select(group =>
				$"{group.Label} ({group.DocumentUris.Count} file(s)){(group.NeedsConfirmation ? " - needs confirmation" : string.Empty)}"
			)
		);

		MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
			owner: this,
			message: $"The language server asks you to confirm these changes:{Environment.NewLine}{changes}",
			caption: "Confirm the changes",
			buttons: MessageBoxButtons.YesNo,
			icon: MessageBoxIcon.Question,
			defaultButton: MessageBoxDefaultButton.Button2,
			cancellationToken: cancellationToken
		);

		return answer == MessageBoxOutcome.Yes;
	}

	private Task<SampleSaveDecision> DecideSaveAllAsync(IReadOnlyList<SamplePane> panes) =>
		AskToSaveAsync($"Save the changes to {panes.Count} documents?", "_Save all");

	private Task<SampleSaveDecision> DecideSaveAsync(SamplePane pane) => AskToSaveAsync($"Save the changes to {pane.Title}?", "_Save");

	private async Task<SampleSaveDecision> AskToSaveAsync(string question, string saveCaption)
	{
		MessageBoxPresentationOptions defaults = MessageBoxPresenter.DefaultOptions;

		MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
			owner: this,
			message: question,
			caption: "Unsaved changes",
			buttons: MessageBoxButtons.YesNoCancel,
			icon: MessageBoxIcon.Question,
			defaultButton: MessageBoxDefaultButton.Button1,

			options: defaults with
			{
				Labels = defaults.Labels with { Yes = saveCaption, No = "_Don't save" },
			}
		);

		return answer switch
		{
			MessageBoxOutcome.Yes => SampleSaveDecision.Save,
			MessageBoxOutcome.No => SampleSaveDecision.Discard,
			_ => SampleSaveDecision.Cancel,
		};
	}

	// A document without a file is saved in the open folder, and a file keeps its folder; the name is the one the tab shows.
	private Task<string?> ChooseSavePathAsync(SamplePane pane)
	{
		string folder = pane.IsUntitled ? Workbench.Files.RootFolderPath : Path.GetDirectoryName(pane.FilePath) ?? Workbench.Files.RootFolderPath;

		string? name = new SampleInputWindow(
			title: "Save as",
			prompt: $"File name in {Path.GetFileName(folder)}",
			accept: "_Save",
			initialText: SampleDocuments.DisplayNameOf(pane.FilePath)
		)
			.Ask(this)
			?.Trim();

		return Task.FromResult(string.IsNullOrEmpty(name) ? null : Path.Combine(folder, name));
	}

	private async Task OpenAsync(SampleDialogKind dialog, string? path)
	{
		try
		{
			await OpenCoreAsync(dialog, path);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A rename or a server start that fails is a message for the status line, not a crash of the window.
			Workbench.StatusBar.Report($"Failed: {exception.Message}");
		}
	}

	private async Task OpenCoreAsync(SampleDialogKind dialog, string? path)
	{
		switch (dialog)
		{
			case SampleDialogKind.Rename when Workbench.Tabs.ActivePane is { } pane:
				// The provider is asked first, so the window opens with the name it prepared and never for a position that cannot be renamed.
				if (await Workbench.Navigation.PrepareRenameAsync(pane) is not { } offeredName)
					break;

				if (
					new SampleInputWindow(title: "Rename symbol", prompt: "New name", accept: "_Rename", initialText: offeredName).Ask(this) is
					{ } newName
				)
				{
					await Workbench.Commands.RenameSymbolAsync(newName);
				}

				break;

			case SampleDialogKind.CompareWithSaved when Workbench.Tabs.ActivePane is { } comparing:
				if (comparing.View.SavedText is { } saved)
				{
					ShowDiff(
						title: $"{comparing.Title} - saved text and editor",
						original: saved.GetText(),
						modified: comparing.Editor.Text,
						apply: text => comparing.Editor.Document.Replace(0, comparing.Editor.Document.TextLength, text)
					);
				}
				else
				{
					Workbench.StatusBar.Report($"{comparing.Title} has no saved text to compare with.");
				}

				break;

			case SampleDialogKind.KeyBindings:
				new SampleKeyBindingsWindow(Workbench) { Owner = this }.ShowDialog();
				break;

			case SampleDialogKind.LuaServer:
				if (
					PickFile(
						"Choose a LuaLS archive or a lua-language-server executable",
						"LuaLS archive or executable|*.zip;lua-language-server*",
						null
					) is
					{ } luaServer
				)
				{
					await Workbench.Servers.UseLuaServerAsync(luaServer);
				}

				break;

			case SampleDialogKind.RoslynServer:
				if (
					PickFile("Choose the Roslyn language server executable", "Roslyn language server|Microsoft.CodeAnalysis.LanguageServer*", path) is
					{ } roslynServer
				)
				{
					await Workbench.Servers.UseRoslynServerAsync(roslynServer);
				}

				break;

			case SampleDialogKind.NewFile when path is not null:
				if (
					new SampleInputWindow("New file", $"Name of the new file in {Path.GetFileName(path)}", "_Create").Ask(this) is
					{ Length: > 0 } fileName
				)
				{
					await Workbench.Entries.CreateFileAsync(path, fileName);
				}

				break;

			case SampleDialogKind.NewFolder when path is not null:
				if (
					new SampleInputWindow("New folder", $"Name of the new folder in {Path.GetFileName(path)}", "_Create").Ask(this) is
					{ Length: > 0 } folderName
				)
				{
					await Workbench.Entries.CreateFolderAsync(path, folderName);
				}

				break;

			case SampleDialogKind.RenameEntry when path is not null:
				if (
					new SampleInputWindow(
						title: "Rename",
						prompt: $"New name of {Path.GetFileName(path)}",
						accept: "_Rename",
						initialText: Path.GetFileName(path)
					).Ask(this) is
					{ Length: > 0 } entryName
				)
				{
					await Workbench.Entries.RenameEntryAsync(path, entryName);
				}

				break;

			case SampleDialogKind.DeleteEntry when path is not null:
				if (
					await MessageBoxPresenter.ShowAsync(
						owner: this,
						message: $"Move {Path.GetFileName(path)} to the trash?",
						caption: "Delete",
						buttons: MessageBoxButtons.OKCancel,
						icon: MessageBoxIcon.Warning,

						options: MessageBoxPresenter.DefaultOptions with
						{
							Labels = MessageBoxPresenter.DefaultOptions.Labels with { OK = "_Delete" },
						}
					) == MessageBoxOutcome.OK
				)
				{
					await Workbench.Entries.DeleteEntryAsync(path);
				}

				break;

			case SampleDialogKind.ColorPicker:
				new SampleColorPickerWindow { Owner = this }.Show();
				break;

			case SampleDialogKind.NumericUpDown:
				new SampleNumericUpDownWindow { Owner = this }.Show();
				break;

			case SampleDialogKind.MessageBoxInWindow:
				await ShowSampleMessageBoxAsync(ModalPresentationMode.Window);
				break;

			case SampleDialogKind.MessageBoxAsOverlay:
				await ShowSampleMessageBoxAsync(ModalPresentationMode.Overlay);
				break;

			case SampleDialogKind.MessageBoxWithPrompt:
				Workbench.StatusBar.Report(await SampleMessageBoxes.AskForFileNameAsync(this));
				break;

			case SampleDialogKind.MessageBoxWithForm:
				Workbench.StatusBar.Report(await SampleMessageBoxes.SignInAsync(this));
				break;
		}
	}

	// The hook of the call narrows the wrap width of this one box, which shows how a call reaches the content of a box.
	private async Task ShowSampleMessageBoxAsync(ModalPresentationMode presentation)
	{
		MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
			owner: this,
			message: $"Save the changes to Sample.cs? This box shows as {(presentation == ModalPresentationMode.Overlay ? "an overlay in the window" : "a window")}.",
			caption: "Unsaved changes",
			buttons: MessageBoxButtons.YesNoCancel,
			icon: MessageBoxIcon.Question,
			defaultButton: MessageBoxDefaultButton.Button1,

			options: MessageBoxPresentationOptions.Default with
			{
				Modal = ModalOptions.Default with { Presentation = presentation },
				ConfigureContent = (MessageBoxContent content) => content.MaxTextWidth = 420,
			}
		);

		Workbench.StatusBar.Report($"The message box answered {answer}.");
	}

	private string? PickFile(string title, string filter, string? suggestedFile)
	{
		var picker = new OpenFileDialog
		{
			Title = title,
			Filter = filter,
			InitialDirectory = Path.GetDirectoryName(suggestedFile) ?? string.Empty,
		};

		return picker.ShowDialog(this) == true ? picker.FileName : null;
	}
}
