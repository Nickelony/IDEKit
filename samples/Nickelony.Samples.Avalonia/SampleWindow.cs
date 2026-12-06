using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Chat.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using Nickelony.Toolkit.Commands.Surface.Avalonia;
using Nickelony.Toolkit.Docking;
using Nickelony.Toolkit.Docking.Dock.Avalonia;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.DragAndDrop.Avalonia;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.KeyBindings.Avalonia;
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Avalonia;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Theming.Avalonia;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Avalonia;
using Nickelony.Toolkit.TreeList.Files;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Avalonia;
using Nickelony.Toolkit.Windowing.OperationTracking;
using DockSide = Avalonia.Controls.Dock;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// The main window of the Avalonia sample: a menu, the explorer and the outline, the editor tabs and a status bar.
/// </summary>
/// <remarks>
/// The window also shows the lists of the workbench and a second group of editor tabs for split views and previews.
/// The window lays out Avalonia controls over the workbench, whose collaborators own every feature, so the WPF head
/// shows the same menus and rows. The window chrome takes the light or dark variant of the editor theme.
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The window disposes the dock when it closes."
)]
internal sealed class SampleWindow : Window
{
	// The tag that tells the Exit item of the File menu from the items of the catalog.
	private const string ExitItemTag = "ExitMenuItem";

	// The tag that tells the Layout menu from the menus of the catalog.
	private const string LayoutMenuTag = "LayoutMenu";

	private readonly TabControl _lists = new();
	private readonly ChatTranscriptView _chat = new();

	private readonly TreeListView _models;
	private readonly TreeListView _slots;

	private readonly ListBox _outline = CreateList();
	private readonly ListBox _problems = CreateList();

	private readonly TabItem _problemsTab = new();

	private readonly ListBox _references = CreateList();
	private readonly ListBox _hierarchy = CreateList();
	private readonly ListBox _searchResults = CreateList();

	private readonly TextBox _output = new() { IsReadOnly = true, FontFamily = new("Consolas, Menlo, monospace") };
	private readonly TextBlock _caret = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0) };

	private readonly TextBlock _indentation = new()
	{
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(left: 0, top: 0, right: 16, bottom: 0),
		Cursor = new Cursor(StandardCursorType.Hand),
	};

	private readonly ContextMenu _indentationMenu = new();
	private readonly List<(bool InsertSpaces, int Size, MenuItem Item)> _indentationSizes = [];

	private readonly TextBlock _encoding = new()
	{
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(left: 0, top: 0, right: 16, bottom: 0),
		Cursor = new Cursor(StandardCursorType.Hand),
	};

	private readonly ContextMenu _encodingMenu = new();

	private readonly List<(TextFileFormat Format, MenuItem Item)> _reopenEncodings = [];
	private readonly List<(TextFileFormat Format, MenuItem Item)> _saveEncodings = [];

	private readonly TextBlock _lineTerminator = new()
	{
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(left: 0, top: 0, right: 16, bottom: 0),
		Cursor = new Cursor(StandardCursorType.Hand),
	};

	private readonly ContextMenu _lineTerminatorMenu = new();
	private readonly List<(LineTerminator Terminator, MenuItem Item)> _lineTerminators = [];
	private readonly TextBlock _servers = new() { VerticalAlignment = VerticalAlignment.Center };
	private readonly List<(SampleCommand Command, TextBlock Shortcut)> _shortcuts = [];

	private readonly IDisposable? _nativeMenuSubscription;

	private IDisposable? _chordCancellation;
	private IDisposable? _layoutObservation;

	private IDisposable? _themeSubscription;
	private TaskbarProgressHandle? _taskbarProgress;
	private TaskbarProgressSynchronizer? _taskbarProgressSynchronizer;
	private bool _isClosing;

	/// <param name="workbench">The workbench that owns the editors; the window disposes it when it closes.</param>
	internal SampleWindow(SampleWorkbench workbench)
	{
		Workbench = workbench;

		Dock = new EditorDockPresenter(
			layout: Workbench.Tabs.Layout,
			closer: Workbench.Tabs.Closer,
			dispatcher: UiDispatcher.FromCurrent(),

			hooks: new EditorDockPresenterHooks
			{
				GetTitle = GetTitle,
				GetContent = CreateTabContent,
				IsDirty = IsDirty,
				AttachWindow = AttachKeyBindings,
			},

			logger: Workbench.Logger
		);

		DockState = new SampleDockState(Workbench, Dock);

		Title = "Nickelony sample (Avalonia)";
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
		Opened += (_, _) => ShowTaskbarProgress();

		// The workbench may hold a notice from its start, which no event carried to this window.
		if (Workbench.StatusBar.Message.Length > 0)
			ShowStatus(Workbench.StatusBar.Message);

		var layout = new DockPanel();

		Border statusBar = CreateStatusBar();

		DockPanel.SetDock(statusBar, DockSide.Bottom);

		if (OperatingSystem.IsMacOS())
		{
			// macOS draws the menu bar itself, so the window hands the menus to the platform instead of placing a Menu control.
			_nativeMenuSubscription = AttachNativeMenu();
		}
		else
		{
			Menu menu = CreateMenu();

			DockPanel.SetDock(menu, DockSide.Top);
			layout.Children.Add(menu);
		}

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
		ApplyThemeVariant();
		ShowServers();
		CreateIndentationMenu();
		ShowIndentation();
		CreateFormatMenus();
		ShowFormat();
	}

	/// <summary>The workbench that owns the editors.</summary>
	internal SampleWorkbench Workbench { get; }

	/// <summary>The line terminators as the status bar shows them, which a test reads.</summary>
	internal string? LineTerminatorText => _lineTerminator.Text;

	/// <summary>The text of the Output tab, which a test reads.</summary>
	internal string? OutputText => _output.Text;

	/// <summary>
	/// The menus that the indentation, the encoding and the line terminators of the status bar open,
	/// which a test reads.
	/// </summary>
	internal IReadOnlyList<ContextMenu> StatusMenus => [_indentationMenu, _encodingMenu, _lineTerminatorMenu];

	/// <summary>
	/// Stops the dock following the layout, which a test does before it disposes the workbench under the window.
	/// </summary>
	internal void StopDock() => Dock.Dispose();

	protected override void OnClosed(EventArgs e)
	{
		_taskbarProgressSynchronizer?.Dispose();
		_taskbarProgress?.Dispose();
		Dock.Dispose();
		_nativeMenuSubscription?.Dispose();
		Workbench.Commands.KeyBindings.RepeatGate?.Dispose();
		_chordCancellation?.Dispose();
		_layoutObservation?.Dispose();
		_themeSubscription?.Dispose();

		base.OnClosed(e);
	}

	protected override async void OnClosing(WindowClosingEventArgs e)
	{
		base.OnClosing(e);

		if (_isClosing || e.Cancel)
			return;

		// The workbench disposes asynchronously, and the application exits once the main window is gone, so the window stays until it is done.
		// A document with unsaved changes is asked about first, and the window stays open when the answer is Cancel or a save fails.
		e.Cancel = true;
		_isClosing = true;

		bool closes = false;

		try
		{
			await Workbench.Autosave.SaveBeforeCloseAsync();

			closes = await Workbench.Persister.ConfirmCloseAsync();

			if (closes)
			{
				// The state is saved while the layout holds every tab, and the dock stops following the layout before the window closes, so the floating
				// windows that close with this window close no tab and the saved state is the layout the next start gets back.
				await DockState.SaveAsync();

				Dock.Dispose();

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

	private void ShowTaskbarProgress()
	{
		if (_taskbarProgressSynchronizer is not null)
			return;

		_taskbarProgress = this.CreateTaskbarProgress();
		_taskbarProgressSynchronizer = new TaskbarProgressSynchronizer(Workbench.Operations, _taskbarProgress, Workbench.Dispatcher);
	}

	private static ListBox CreateList() => new() { FontFamily = new("Consolas, Menlo, monospace"), FontSize = 12 };

	private void ShowStatus(string message)
	{
		// A long message is cut with an ellipsis, and the tooltip holds the whole of it.
		StatusLine.Text = message;
		ToolTip.SetTip(StatusLine, message);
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

			_output.CaretIndex = e.Output.Length;
		};

		// A double click on a file name, a stack frame or a web address of the output opens the place it names.
		_output.AddHandler(DoubleTappedEvent, (_, _) => FollowOutputLink(), handledEventsToo: true);

		Workbench.Commands.KeyBindings.BindingsChanged += (_, _) => ShowShortcuts();

		Workbench.Chat.Started += (_, _) => _lists.SelectedIndex = _lists.Items.Cast<TabItem>().ToList().FindIndex(tab => tab.Content == _chat);

		Workbench.Tabs.ThemeChanged += (_, _) =>
		{
			_chat.MarkdownTheme = SampleChat.ThemeFor(Workbench.Tabs.Theme);
			ApplyThemeVariant();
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
			// A tap on a row navigates even when the row is already selected, which a selection change would miss.
			list.Tapped += (_, _) => NavigateToSelection(list);

			list.KeyDown += (_, e) =>
			{
				if (e.Key == Key.Enter)
					NavigateToSelection(list);
			};
		}

		// A double click, or an arrow key, opens or closes the row: opening asks the language provider for the next level of the hierarchy.
		_hierarchy.DoubleTapped += (_, _) => ToggleHierarchyRow();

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
		int explorerClicks = 0;

		ExplorerView.AddHandler(
			routedEvent: PointerPressedEvent,
			handler: (_, e) => explorerClicks = e.ClickCount,
			routes: RoutingStrategies.Tunnel,
			handledEventsToo: true
		);

		ExplorerView.AddHandler(
			routedEvent: PointerReleasedEvent,

			handler: (_, e) =>
			{
				if (
					e.InitialPressMouseButton == MouseButton.Left
					&& explorerClicks == 1
					&& e.KeyModifiers == KeyModifiers.None
					&& SelectedEntry() is { } path
					&& File.Exists(path)
				)
				{
					_ = Workbench.Commands.PreviewFromExplorerAsync(path);
				}
			},

			routes: RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		ExplorerView.KeyDown += (_, e) =>
		{
			if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key is Key.Z or Key.Y)
			{
				_ = UndoExplorerAsync(redo: e.Key == Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
				e.Handled = true;
			}
		};

		// Edit > Undo and Redo act on the explorer while it has the keyboard focus, and on the document of the focused editor otherwise.
		ExplorerView.PropertyChanged += (_, e) =>
		{
			if (e.Property != InputElement.IsKeyboardFocusWithinProperty)
				return;

			if (e.NewValue is true)
				Workbench.Tabs.IsExplorerFocused = true;
			else
				Dispatcher.UIThread.Post(ReleaseExplorerFocus, DispatcherPriority.Input);
		};

		// The key bindings see every stroke of the window first, so a shortcut works in the explorer and the lists too.
		Workbench.Commands.KeyBindings.RepeatGate = new KeyRepeatGate(this);
		AddHandler(KeyDownEvent, (_, e) => e.Handled |= Workbench.Commands.KeyBindings.HandleKeyDown(e), RoutingStrategies.Tunnel);

		// The release of a key completes the double tap of a modifier, and a press of a mouse button is a gesture. The press is dispatched as it
		// bubbles, after the editor put the caret under the pointer, because the command of the gesture acts at the caret.
		AddHandler(KeyUpEvent, (_, e) => Workbench.Commands.KeyBindings.HandleKeyUp(e), RoutingStrategies.Tunnel);
		AddHandler(PointerPressedEvent, (_, e) => Workbench.Commands.KeyBindings.HandlePointerPressed(e), RoutingStrategies.Bubble);

		_chordCancellation = Workbench.Commands.KeyBindings.CancelPendingChordsOnFocusLoss(this);

		// The shortcut text names the keys of the layout in use, so it follows a switch of the keyboard layout.
		_layoutObservation = Workbench.Commands.KeyBindings.ObserveLayoutOf(this);

		// The side buttons of the mouse run Back and Forward anywhere in the window, as the buttons of a browser do.
		AddHandler(PointerPressedEvent, (_, e) => e.Handled |= RunNavigationButton(e), RoutingStrategies.Tunnel);
	}

	private bool RunNavigationButton(PointerPressedEventArgs e)
	{
		string? commandId = e.GetCurrentPoint(this).Properties.PointerUpdateKind switch
		{
			PointerUpdateKind.XButton1Pressed => SampleCommandIds.GoBack,
			PointerUpdateKind.XButton2Pressed => SampleCommandIds.GoForward,
			_ => null,
		};

		if (commandId is null)
			return false;

		Workbench.Commands.RunCommand(commandId);

		return true;
	}

	private void FollowOutputLink()
	{
		// The double click has selected the word under the pointer, so the start of the selection is a character of the link.
		int index = Math.Min(_output.SelectionStart, _output.SelectionEnd);
		_ = Workbench.OutputLinks.FollowAsync(_output.Text ?? string.Empty, index);
	}

	private void ShowProblems()
	{
		_problems.ItemsSource = Workbench.Panels.Problems;
		_problemsTab.Header = Workbench.Panels.ProblemsTitle;
	}

	private DockPanel CreateProblemsPanel()
	{
		var filter = new TextBox { PlaceholderText = "Filter the problems", Margin = new Thickness(left: 0, top: 0, right: 0, bottom: 4) };
		filter.TextChanged += (_, _) => Workbench.Panels.ProblemFilterText = filter.Text ?? string.Empty;

		var panel = new DockPanel();
		DockPanel.SetDock(filter, DockSide.Top);

		panel.Children.Add(filter);
		panel.Children.Add(_problems);

		return panel;
	}

	private void Show(Control list, Action update)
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

	private void ApplyThemeVariant()
	{
		// The editors take their colors from the sample theme, and the chrome around them takes the matching Fluent variant.
		if (Application.Current is { } application)
		{
			ThemeVariant requested = Workbench.Tabs.Theme.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

			_themeSubscription?.Dispose();
			_themeSubscription = null;

			// The platform asks for high contrast through its contrast preference, and the variable shows the HighContrast variant without it.
			if (Environment.GetEnvironmentVariable("NICKELONY_SAMPLE_HIGH_CONTRAST") is not null)
				application.RequestedThemeVariant = ThemeVariantResolver.HighContrast;
			else
				_themeSubscription = ThemeVariantResolver.Follow(application, requested);
		}
	}

	private void ShowServers() => _servers.Text = $"{Workbench.Servers.LuaFeaturesDescription}    {Workbench.Servers.RoslynDescription}";

	private void ShowIndentation()
	{
		_indentation.Text = Workbench.Format.IndentationDescription;
		ToolTip.SetTip(_indentation, Workbench.Format.IndentationToolTip);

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

		_indentation.PointerReleased += (_, _) => _indentationMenu.Open(_indentation);
	}

	private MenuItem CreateIndentationSizeMenu(string caption, bool insertSpaces)
	{
		var menu = new MenuItem { Header = caption };

		foreach (int size in SampleDocumentFormat.IndentationSizes)
		{
			MenuItem item = CreateMenuItem(
				size.ToString(System.Globalization.CultureInfo.InvariantCulture),
				() => Workbench.Format.UseIndentation(insertSpaces, size)
			);

			item.ToggleType = MenuItemToggleType.CheckBox;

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
		ToolTip.SetTip(_encoding, Workbench.Format.EncodingToolTip);
		_lineTerminator.Text = Workbench.Format.LineTerminatorDescription;
		ToolTip.SetTip(_lineTerminator, Workbench.Format.LineTerminatorToolTip);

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
			MenuItem item = CreateMenuItem(format.Encoding.DisplayName, () => _ = Workbench.Format.ReopenWithEncodingAsync(format));
			item.ToggleType = MenuItemToggleType.CheckBox;

			_reopenEncodings.Add((format, item));
			reopen.Items.Add(item);
		}

		var save = new MenuItem { Header = "_Save with encoding" };

		foreach (TextFileFormat format in SampleEncodings.Formats)
		{
			MenuItem item = CreateMenuItem(format.EncodingDisplayName, () => _ = Workbench.Format.SaveWithEncodingAsync(format));
			item.ToggleType = MenuItemToggleType.CheckBox;

			_saveEncodings.Add((format, item));
			save.Items.Add(item);
		}

		_encodingMenu.Items.Add(reopen);
		_encodingMenu.Items.Add(save);

		_encoding.PointerReleased += (_, _) => _encodingMenu.Open(_encoding);

		foreach (LineTerminator terminator in SampleDocumentFormat.LineTerminators)
		{
			MenuItem item = CreateMenuItem(SampleDocumentFormat.GetLabel(terminator), () => _ = Workbench.Format.UseLineTerminatorAsync(terminator));
			item.ToggleType = MenuItemToggleType.CheckBox;

			_lineTerminators.Add((terminator, item));
			_lineTerminatorMenu.Items.Add(item);
		}

		_lineTerminator.PointerReleased += (_, _) => _lineTerminatorMenu.Open(_lineTerminator);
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
		Dock.Refresh();
		SelectActiveTab();
	}

	// The bar of the symbol path sits above the editor, and it is hidden while the pane has no symbols. The find bar sits over the editor.
	private static DockPanel CreatePaneContent(SamplePane pane)
	{
		var content = new DockPanel();

		DockPanel.SetDock(pane.Session.Breadcrumbs, DockSide.Top);

		content.Children.Add(pane.Session.Breadcrumbs);

		// The find bar floats over the top-right corner of the editor, so it hides nothing while it is closed, and the overview ruler sits beside the editor.
		var editorArea = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

		editorArea.Children.Add(pane.Editor);
		editorArea.Children.Add(pane.Session.Search.Bar);
		editorArea.Children.Add(pane.Session.Overview.Ruler);

		Grid.SetColumn(pane.Session.Overview.Ruler, 1);

		content.Children.Add(editorArea);

		return content;
	}

	// A floating window has input of its own, so it routes its strokes to the same bindings as this window does.
	private IDisposable AttachKeyBindings(Window window)
	{
		SampleKeyBindings keys = Workbench.Commands.KeyBindings;

		window.AddHandler(KeyDownEvent, (_, e) => e.Handled |= keys.HandleKeyDown(e), RoutingStrategies.Tunnel);
		window.AddHandler(KeyUpEvent, (_, e) => keys.HandleKeyUp(e), RoutingStrategies.Tunnel);
		window.AddHandler(PointerPressedEvent, (_, e) => keys.HandlePointerPressed(e), RoutingStrategies.Bubble);

		return keys.CancelPendingChordsOnFocusLoss(window);
	}

	// The control of a tab is made once, when the dock first shows the tab, and it stays the same while the document moves between groups and windows.
	private Control CreateTabContent(EditorTab editorTab)
	{
		if (editorTab.Tag is SamplePane pane)
		{
			Control content = CreatePaneContent(pane);

			pane.Editor.ContextMenu = CreateEditorMenu();

			// A right press puts the caret under the pointer before the menu opens, unless it lands inside the selection, so Cut and Copy keep
			// their text. A middle press puts it there too, because the command of that gesture acts at the caret.
			pane.Editor.AddHandler(
				PointerPressedEvent,

				(_, e) =>
				{
					TextArea textArea = pane.Editor.TextArea;
					PointerPointProperties properties = e.GetCurrentPoint(pane.Editor).Properties;

					if (
						properties.IsMiddleButtonPressed
						|| (
							properties.IsRightButtonPressed
							&& !(textArea.TryGetOffsetOverText(e.GetPosition(textArea), out int offset) && textArea.Selection.Contains(offset))
						)
					)
					{
						_ = pane.Editor.TryMoveCaretToPointerPosition(e);
					}
				},

				RoutingStrategies.Tunnel
			);

			pane.Editor.TextArea.Caret.PositionChanged += (_, _) => ShowCaret();
			pane.Editor.TextChanged += (_, _) => ShowFormatOfOtherView(pane);
			pane.View.DirtyChanged += (_, _) => Dock.Refresh();

			// Every group shows a selected tab, so a click into the editor of another group makes its pane the active one.
			pane.Editor.TextArea.GotFocus += (_, _) =>
			{
				Workbench.Tabs.ActivePane = pane;
				Workbench.Tabs.IsExplorerFocused = false;
			};

			return content;
		}

		return editorTab.Tag is MarkdownPreviewView preview ? preview.Content : new TextBlock { Text = "No view" };
	}

	// The tab shows a pin in front of the title of a pinned tab and a note behind the title of a preview tab, because the dock has no italic header.
	private static string GetTitle(EditorTab editorTab)
	{
		string title = editorTab.Tag switch
		{
			SamplePane pane => pane.Title,
			MarkdownPreviewView preview => preview.Title,
			_ => "Preview",
		};

		return (editorTab.IsPinned ? "\U0001F4CC " : string.Empty) + title + (editorTab.IsPreview ? " (preview)" : string.Empty);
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
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), RowDefinitions = new RowDefinitions("Auto,*") };

		(string Caption, Control Content)[] columns =
		[
			("Reference models (copy only)", _models),
			("Slots (drop models here)", _slots),
			("Shelf (reorder, drop models or files)", CreateModelList("ShelfList", Workbench.DragLists.Shelf, Workbench.DragLists.ShelfDrop)),
			("Spare (Ctrl copies)", CreateModelList("SpareList", Workbench.DragLists.Spare, Workbench.DragLists.SpareDrop)),
		];

		for (int column = 0; column < columns.Length; column++)
		{
			var caption = new TextBlock { Text = columns[column].Caption, Margin = new Thickness(4) };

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
		var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
		var steps = new ListBox { ItemsSource = Workbench.DragLists.Steps, SelectionMode = SelectionMode.Multiple };

		AutomationProperties.SetAutomationId(steps, "StepsList");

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

	// A tree of groups and an inbox of models under the one hub of the window: a node lands before, after or inside another, a model moves between the tree
	// and the inbox, and a group that the pointer rests on expands.
	private Grid CreateNestedLists()
	{
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,*") };

		var tree = new TreeView { ItemsSource = Workbench.DragLists.Outline };

		tree.DataTemplates.Add(new FuncTreeDataTemplate<SampleGroup>((group, _) => new TextBlock { Text = group.Name }, group => group.Children));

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
		var list = new ListBox { ItemsSource = models, SelectionMode = SelectionMode.Multiple };

		AutomationProperties.SetAutomationId(list, id);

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

	/// <summary>The status line, which a test reads.</summary>
	internal TextBlock StatusLine { get; } = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

	/// <summary>The list of the explorer, which a test reads and scrolls.</summary>
	internal TreeListView ExplorerView { get; }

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

	// The focus manager names the new element only after the explorer reports that it lost the focus, so the check waits for the change to finish.
	private void ReleaseExplorerFocus()
	{
		if (!ExplorerView.IsKeyboardFocusWithin && !IsInMenu(TopLevel.GetTopLevel(ExplorerView)?.FocusManager?.GetFocusedElement() as Visual))
			Workbench.Tabs.IsExplorerFocused = false;
	}

	// A menu that opens takes the keyboard focus while it is open, and the command it runs belongs to the part that had the focus before.
	private static bool IsInMenu(Visual? element) => element?.GetSelfAndVisualAncestors().Any(static node => node is MenuItem or MenuBase) == true;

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
		).Show(this);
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

	private void ShowReview(ReviewRequestedEventArgs request) => new SampleReviewWindow(request).Show(this);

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
		new SampleDiffWindow(title, originalText: original, modifiedText: modified, apply).Show(this);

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

	private IDisposable AttachNativeMenu()
	{
		var nativeMenu = new NativeMenu();

		IDisposable subscription = NativeMenuEmitter.Attach(
			nativeMenu,
			Workbench.Commands.Surface,
			new NativeMenuHooks { GetGesture = FindGesture }
		);

		NativeMenu.SetMenu(this, nativeMenu);

		return subscription;
	}

	// The native item draws a gesture of the platform, so the first binding of one stroke is read back from its canonical text; a key the
	// gesture parser does not know leaves the item without one.
	private KeyGesture? FindGesture(string commandId)
	{
		IReadOnlyList<Nickelony.Toolkit.KeyBindings.KeyChord> bindings = Workbench.Commands.KeyBindings.GetBindings(commandId);

		if (bindings is not [{ StrokeCount: 1 } chord, ..])
			return null;

		try
		{
			return KeyGesture.Parse(chord.ToString());
		}
		catch (Exception exception) when (exception is ArgumentException or FormatException)
		{
			return null;
		}
	}

	private Menu CreateMenu()
	{
		Menu menu = CommandSurfaceEmitter.CreateMenu(Workbench.Commands.Surface);

		KeepExit(menu);
		KeepLayoutMenu(menu);

		return menu;
	}

	// The File menu is the first one the catalog names, and the window adds the command that only it can run. The surface writes the menu bar again
	// when it is rebuilt and when the bar is attached again, so the new File menu gets the command each time.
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

		menu.Items.CollectionChanged += (_, _) => Add();

		Add();
	}

	// The surface writes the menu bar again on each rebuild, so the menu that only this window has is made again after the menus of the surface.
	// The new menu waits for the dispatcher, because a menu item that the bar dropped a moment ago keeps its visual parent until the bar has
	// finished the change that dropped it.
	private void KeepLayoutMenu(Menu menu)
	{
		bool isPending = false;

		void Put()
		{
			isPending = false;

			if (menu.Items.Count > 0 && menu.Items[^1] is MenuItem { Tag: LayoutMenuTag })
				return;

			foreach (MenuItem stale in menu.Items.OfType<MenuItem>().Where(item => Equals(item.Tag, LayoutMenuTag)).ToArray())
				menu.Items.Remove(stale);

			_ = menu.Items.Add(CreateLayoutMenu());
		}

		menu.Items.CollectionChanged += (_, _) =>
		{
			if (isPending)
				return;

			isPending = true;
			Dispatcher.UIThread.Post(Put);
		};

		Put();
	}

	/// <summary>
	/// The saved layouts and the commands that save, switch and delete them, which the window lists each time
	/// the menu opens.
	/// </summary>
	internal SampleDockState DockState { get; }

	/// <summary>The dock of the window, whose panels a test hides and shows.</summary>
	internal EditorDockPresenter Dock { get; }

	/// <summary>The Layout menu, which a test opens.</summary>
	internal MenuItem LayoutMenu { get; private set; } = new();

	private MenuItem CreateLayoutMenu()
	{
		var menu = new MenuItem { Header = "_Layout", Tag = LayoutMenuTag };

		LayoutMenu = menu;

		// A menu with no item shows no submenu, so one placeholder stands until the menu opens and lists the layouts.
		_ = menu.Items.Add(new MenuItem { Header = "_Default layout" });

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
			ToggleType = MenuItemToggleType.CheckBox,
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
				ToggleType = MenuItemToggleType.CheckBox,
				IsChecked = string.Equals(name, layouts.ActiveName, StringComparison.OrdinalIgnoreCase),
			};

			item.Click += (_, _) => _ = DockState.SwitchLayout(name);

			_ = menu.Items.Add(item);
		}

		_ = menu.Items.Add(new Separator());

		var save = new MenuItem { Header = "_Save layout as..." };
		var delete = new MenuItem { Header = "De_lete layout", IsEnabled = layouts.ActiveName is not null };

		save.Click += (_, _) => _ = SaveLayoutAsAsync();
		delete.Click += (_, _) => _ = DockState.DeleteLayout();

		_ = menu.Items.Add(save);
		_ = menu.Items.Add(delete);
	}

	private async Task SaveLayoutAsAsync()
	{
		string? name = await new SampleInputWindow(
			title: "Save layout",
			prompt: "Name of the layout",
			accept: "_Save",
			initialText: DockState.Layouts.ActiveName ?? string.Empty
		).ShowDialog<string?>(this);

		if (!string.IsNullOrWhiteSpace(name))
			DockState.SaveLayout(name);
	}

	private MenuItem CreateMenuItem(SampleCommand command)
	{
		// The shortcut is the display text of the key bindings, so a rebinding shows in the menu at once.
		var shortcut = new TextBlock { Margin = new Thickness(left: 32, top: 0, right: 0, bottom: 0), Opacity = 0.6 };
		var header = new DockPanel();

		DockPanel.SetDock(shortcut, DockSide.Right);

		header.Children.Add(shortcut);
		header.Children.Add(new AccessText { Text = command.Caption });
		_shortcuts.Add((command, shortcut));

		shortcut.Text = Workbench.Commands.KeyBindings.GetShortcutText(command.Id);

		var item = new MenuItem { Header = header };

		// A panel header gives the item no name of its own, so the item takes the title, which is the caption without its access key.
		AutomationProperties.SetName(item, command.Descriptor.Title);
		item.Click += (_, _) => Workbench.Commands.RunCommand(command.Id);

		return item;
	}

	private void ShowShortcuts()
	{
		foreach ((SampleCommand command, TextBlock shortcut) in _shortcuts)
			shortcut.Text = Workbench.Commands.KeyBindings.GetShortcutText(command.Id);
	}

	// The explorer, the outline and the lists are panels of the dock, and the dock draws the splitters that let each part take the room it needs.
	private Control CreateBody()
	{
		var filter = new TextBox { PlaceholderText = "Filter the outline", Margin = new Thickness(left: 0, top: 0, right: 0, bottom: 4) };
		filter.TextChanged += (_, _) => Workbench.Panels.OutlineFilter = filter.Text ?? string.Empty;

		var outline = new DockPanel();
		DockPanel.SetDock(filter, DockSide.Top);

		outline.Children.Add(filter);
		outline.Children.Add(_outline);

		Dock.AddPanel(
			new DockedPanel
			{
				Id = "explorer",
				Title = "Explorer",
				Content = ExplorerView,
				Side = DockedPanelSide.Left,
				Share = 0.2,
			}
		);

		Dock.AddPanel(
			new DockedPanel
			{
				Id = "outline",
				Title = "Outline",
				Content = outline,
				Side = DockedPanelSide.Left,
				Share = 0.2,
			}
		);

		Dock.AddPanel(
			new DockedPanel
			{
				Id = "lists",
				Title = "Lists",
				Content = _lists,
				Side = DockedPanelSide.Bottom,
				Share = 0.25,
			}
		);

		return Dock.Root;
	}

	private static TextBlock CreateCaption(string text)
	{
		return new()
		{
			Text = text,
			FontWeight = FontWeight.SemiBold,
			Opacity = 0.7,
			Margin = new Thickness(left: 2, top: 2, right: 0, bottom: 4),
		};
	}

	private static void AddToRow(Grid grid, Control control, int row)
	{
		Grid.SetRow(control, row);
		grid.Children.Add(control);
	}

	private Border CreateStatusBar()
	{
		var bar = new DockPanel { Margin = new Thickness(8, 3) };

		DockPanel.SetDock(_servers, DockSide.Right);
		DockPanel.SetDock(_caret, DockSide.Right);
		DockPanel.SetDock(_indentation, DockSide.Right);
		DockPanel.SetDock(_encoding, DockSide.Right);
		DockPanel.SetDock(_lineTerminator, DockSide.Right);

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

	private async Task<bool> ApproveAgentRunAsync(string command, string client, CancellationToken cancellationToken)
	{
		return await Dispatcher.UIThread.InvokeAsync(async () =>
		{
			var question = new SampleChoiceWindow(
				"Agent bridge",
				$"The agent client \"{client}\" (a name it chose) asks to run \"{command}\". Allow this command for the session?",
				"_Allow",
				"Deny"
			);

			// The window closes itself when the bridge stops waiting, and a closed window answers null, which denies.
			using CancellationTokenRegistration registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(question.Close));

			return await question.ShowDialog<int?>(this) == 0;
		});
	}

	private Task<SampleSaveDecision> DecideSaveAsync(SamplePane pane) => AskToSaveAsync($"Save the changes to {pane.Title}?", "_Save");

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
	private async Task<string?> ChooseSavePathAsync(SamplePane pane)
	{
		string folder = pane.IsUntitled ? Workbench.Files.RootFolderPath : Path.GetDirectoryName(pane.FilePath) ?? Workbench.Files.RootFolderPath;

		string? name = (
			await new SampleInputWindow(
				title: "Save as",
				prompt: $"File name in {Path.GetFileName(folder)}",
				accept: "_Save",
				initialText: SampleDocuments.DisplayNameOf(pane.FilePath)
			).ShowDialog<string?>(this)
		)?.Trim();

		return string.IsNullOrEmpty(name) ? null : Path.Combine(folder, name);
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

				string? newName = await new SampleInputWindow(
					title: "Rename symbol",
					prompt: "New name",
					accept: "_Rename",
					initialText: offeredName
				).ShowDialog<string?>(this);

				if (newName is not null)
					await Workbench.Commands.RenameSymbolAsync(newName);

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
				await new SampleKeyBindingsWindow(Workbench).ShowDialog(this);
				break;

			case SampleDialogKind.LuaServer:
				if (
					await PickFileAsync("Choose a LuaLS archive or a lua-language-server executable", ["*.zip", "lua-language-server*"], null) is
					{ } luaServer
				)
				{
					await Workbench.Servers.UseLuaServerAsync(luaServer);
				}

				break;

			case SampleDialogKind.RoslynServer:
				if (
					await PickFileAsync("Choose the Roslyn language server executable", ["Microsoft.CodeAnalysis.LanguageServer*"], path) is
					{ } roslynServer
				)
				{
					await Workbench.Servers.UseRoslynServerAsync(roslynServer);
				}

				break;

			case SampleDialogKind.NewFile when path is not null:
				if (
					await new SampleInputWindow("New file", $"Name of the new file in {Path.GetFileName(path)}", "_Create").ShowDialog<string?>(
						this
					) is
					{ Length: > 0 } fileName
				)
				{
					await Workbench.Entries.CreateFileAsync(path, fileName);
				}

				break;

			case SampleDialogKind.NewFolder when path is not null:
				if (
					await new SampleInputWindow("New folder", $"Name of the new folder in {Path.GetFileName(path)}", "_Create").ShowDialog<string?>(
						this
					) is
					{ Length: > 0 } folderName
				)
				{
					await Workbench.Entries.CreateFolderAsync(path, folderName);
				}

				break;

			case SampleDialogKind.RenameEntry when path is not null:
				if (
					await new SampleInputWindow(
						title: "Rename",
						prompt: $"New name of {Path.GetFileName(path)}",
						accept: "_Rename",
						initialText: Path.GetFileName(path)
					).ShowDialog<string?>(this) is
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
				new SampleColorPickerWindow().Show(this);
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

	private async Task<string?> PickFileAsync(string title, IReadOnlyList<string> patterns, string? suggestedFile)
	{
		IStorageFolder? start = Path.GetDirectoryName(suggestedFile) is { } folder ? await StorageProvider.TryGetFolderFromPathAsync(folder) : null;

		IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
			new FilePickerOpenOptions
			{
				Title = title,
				SuggestedStartLocation = start,
				FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns }],
			}
		);

		return files.Count > 0 ? files[0].TryGetLocalPath() : null;
	}
}
