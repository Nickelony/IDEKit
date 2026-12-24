using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor.LineEditing;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Surface;
using Nickelony.Toolkit.OperationTracking;
using Nickelony.Toolkit.Settings.KeyBindings;
using Nickelony.Toolkit.Undo;
using Nickelony.Toolkit.Undo.Commands;

namespace Nickelony.Samples;

/// <summary>
/// Lists the commands of the window, with the runner, the key bindings and the palette that run them.
/// </summary>
/// <remarks>
/// One catalog and one runner serve the keys, the menus, the palette and the dialogs. The runner starts every handler
/// on the UI thread and raises <see cref="CommandRunner.CommandRunCompleted"/> there, so the output panel is written
/// from the thread it belongs to.
/// </remarks>
internal sealed partial class SampleCommands : IDisposable
{
	private readonly UndoCommandSet _undoCommands;

	private static readonly IReadOnlyList<ContextMenuEntry> s_editorContextMenu =
	[
		SampleCommandIds.Cut,
		SampleCommandIds.Copy,
		SampleCommandIds.Paste,
		ContextMenuEntry.Separator,
		SampleCommandIds.GoToDefinition,
		SampleCommandIds.FindReferences,
		SampleCommandIds.Rename,
		SampleCommandIds.CodeActions,
		ContextMenuEntry.Separator,
		SampleCommandIds.ToggleComment,
		SampleCommandIds.Format,
		ContextMenuEntry.Separator,
		SampleCommandIds.Split,
		SampleCommandIds.Preview,
	];

	private static readonly IReadOnlyList<ContextMenuEntry> s_tabContextMenu =
	[
		SampleCommandIds.CloseTab,
		SampleCommandIds.CloseOtherTabs,
		SampleCommandIds.CloseTabsToTheRight,
		SampleCommandIds.CloseSavedTabs,
		SampleCommandIds.CloseAllTabs,
		ContextMenuEntry.Separator,
		SampleCommandIds.PinTab,
		SampleCommandIds.UnpinTab,
		SampleCommandIds.KeepTabOpen,
		ContextMenuEntry.Separator,
		SampleCommandIds.Split,
		SampleCommandIds.SplitDown,
		SampleCommandIds.Preview,
	];

	private readonly SampleFiles _files;
	private readonly ILogger _logger;
	private readonly IUiDispatcher _dispatcher;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleOutputLog _outputLog;
	private readonly SampleTabs _tabs;
	private readonly SampleDocumentPersister _operations;
	private readonly SampleEdits _edits;
	private readonly SampleFindAndReplace _find;
	private readonly SampleNavigation _navigation;
	private readonly SampleServerSet _servers;
	private readonly SampleEntries _entries;
	private readonly SampleAgentBridge _agentBridge;
	private readonly SampleChat _chat;
	private readonly SampleDocuments _documents;
	private readonly SampleTasks _tasks;
	private readonly SampleExplorer _explorer;

	/// <param name="files">The files of the sample, which the key bindings and the palette store beside.</param>
	/// <param name="logger">Receives the contained failures of the commands, the key bindings and the palette.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread, on which the runner starts every handler.</param>
	/// <param name="statusBar">Receives the reason of a run that did not complete.</param>
	/// <param name="outputLog">Logs every run.</param>
	/// <param name="tabs">The tabs that the editing commands act on.</param>
	/// <param name="operations">Saves, reverts and closes the documents.</param>
	/// <param name="edits">Changes the text of the documents.</param>
	/// <param name="find">Finds and replaces text.</param>
	/// <param name="navigation">Moves the caret and renames symbols.</param>
	/// <param name="servers">Starts and stops the language servers, and lists their symbols for the palette.</param>
	/// <param name="entries">Creates, renames and deletes files and folders.</param>
	/// <param name="agentBridge">Starts and stops the bridge that serves the commands to an agent.</param>
	/// <param name="queries">Reads the state that a caller with no screen cannot see.</param>
	/// <param name="reviews">Offers the command that proposes a change for the user to review.</param>
	/// <param name="editorContext">
	/// Offers the commands that read the editor context and move around the open documents.
	/// </param>
	/// <param name="chat">Streams the scripted answer of the chat panel.</param>
	/// <param name="documents">
	/// Holds the history of the workspace edits, which one run of a command is one step of.
	/// </param>
	/// <param name="tasks">Runs the tasks of the Run menu.</param>
	internal SampleCommands(
		SampleFiles files,
		ILogger logger,
		IUiDispatcher dispatcher,
		SampleStatusBar statusBar,
		SampleOutputLog outputLog,
		SampleTabs tabs,
		SampleDocumentPersister operations,
		SampleEdits edits,
		SampleFindAndReplace find,
		SampleNavigation navigation,
		SampleServerSet servers,
		SampleEntries entries,
		SampleAgentBridge agentBridge,
		SampleQueries queries,
		SampleReviews reviews,
		SampleEditorContext editorContext,
		SampleChat chat,
		SampleDocuments documents,
		SampleTasks tasks,
		SampleExplorer explorer
	)
	{
		_files = files;
		_logger = logger;
		_dispatcher = dispatcher;
		_statusBar = statusBar;
		_outputLog = outputLog;
		_tabs = tabs;
		_operations = operations;
		_edits = edits;
		_find = find;
		_navigation = navigation;
		_servers = servers;
		_entries = entries;
		_agentBridge = agentBridge;
		_chat = chat;
		_documents = documents;
		_tasks = tasks;
		_explorer = explorer;

		_undoCommands = new UndoCommandSet(
			documents.Undo.UndoTracker,

			new UndoCommandOptions
			{
				Dispatcher = dispatcher,
				PrepareAsync = documents.Undo.PublishAsync,
				HasPendingChanges = documents.Undo.HasPendingChanges,
			}
		);

		documents.Undo.PendingChangesChanged += (_, _) => _undoCommands.RaiseCommandStateChanged();

		CommandDescriptor openFile = CreateOpenFileCommand();
		MenuCommands = [.. CreateMenuCommands(openFile).Select(PlaceInMenu)];

		Catalog = new CommandCatalog([
			.. MenuCommands.Select(command => command.Descriptor),
			openFile,
			CreateRenameToCommand(),
			CreateToggleHierarchyRowCommand(),
			operations.CreateSaveAsToCommand(),
			.. edits.CreateCommands(),
			.. queries.CreateCommands(),
			.. reviews.CreateCommands(),
			.. editorContext.CreateCommands(),
		]);

		Operations = new OperationTracker(dispatcher);

		Runner = new CommandRunner(
			Catalog,

			new CommandRunnerOptions
			{
				Dispatcher = dispatcher,
				BeginUndoGroup = CreateUndoGroup,
				OperationTracker = Operations,
			}
		);

		_undoCommands.Attach(Runner);

		editorContext.Runner = Runner;

		// A command that reports nothing leaves no message of its own, so the line must not keep the one of an earlier command.
		bool reported = false;

		statusBar.StatusChanged += (_, _) => reported = true;
		Runner.CommandRunStarted += (_, _) => reported = false;

		Runner.CommandRunCompleted += (_, e) =>
		{
			if (e.Result.Outcome is CommandRunOutcome.Completed or CommandRunOutcome.Canceled && !reported)
				statusBar.Report(string.Empty);
		};

		Runner.CommandRunCompleted += (_, e) => HandleCommandRunCompleted(e);

		KeyBindings = CreateKeyBindings(files);
		ThrowForUnknownCommands();

		// The menus list the catalog by the placement of each command, with the shortcut the key bindings give it now.
		Surface = new CommandSurface(
			Runner,

			new CommandSurfaceHooks
			{
				GetShortcutText = descriptor => KeyBindings.GetShortcutText(descriptor.Id),
				GetMenuAccessKey = FindMenuAccessKey,
			}
		);

		KeyBindings.BindingsChanged += (_, _) => Surface.Refresh();

		// The menus and the palette offer one of the two watch commands, so they ask again whenever the watch task starts or stops.
		_tasks.WatchingChanged += (_, _) =>
		{
			Runner.RaiseCommandStateChanged(SampleCommandIds.TaskWatch);
			Runner.RaiseCommandStateChanged(SampleCommandIds.TaskStopWatch);
		};

		_tabs.ThemeChanged += (_, _) => Runner.RaiseCommandStateChanged(SampleCommandIds.ToggleTheme);

		// Pinning a tab enables its opposite, and the menus ask again.
		_tabs.TabsChanged += (_, _) =>
		{
			Runner.RaiseCommandStateChanged(SampleCommandIds.PinTab);
			Runner.RaiseCommandStateChanged(SampleCommandIds.UnpinTab);
			Runner.RaiseCommandStateChanged(SampleCommandIds.KeepTabOpen);
		};

		// The menus and the palette enable Back, Forward and the edit steps from the history, so they ask again whenever it changes.
		_tabs.History.AvailabilityChanged += (_, _) =>
		{
			Runner.RaiseCommandStateChanged(SampleCommandIds.GoBack);
			Runner.RaiseCommandStateChanged(SampleCommandIds.GoForward);
			Runner.RaiseCommandStateChanged(SampleCommandIds.GoToPreviousEdit);
			Runner.RaiseCommandStateChanged(SampleCommandIds.GoToNextEdit);
		};

		// The two ways around a blocked step are enabled only while a step of another file is in its way, so the menus ask again after each undo and
		// with each history that gets the focus.
		documents.Undo.UndoTracker.RunCompleted += (_, _) => RefreshBlockedStepCommands();
		documents.Undo.UndoTracker.ActiveHistoryChanged += (_, _) => RefreshBlockedStepCommands();

		// No window listens yet, so the notice waits in the status bar.
		if (KeyBindings.RejectionNotice is { } rejection)
			statusBar.Report(rejection);

		QuickPick = new SampleQuickPick(files, tabs, servers, Runner, KeyBindings, openFileAsync: OpenFromExplorerAsync, logger);
		servers.OpenFileAsync = OpenFromExplorerAsync;
	}

	/// <summary>
	/// Shows a file in the preview tab of the active group, as a click on its row in the explorer does.
	/// </summary>
	/// <param name="path">The file to show.</param>
	internal Task PreviewFromExplorerAsync(string path) =>
		Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.OpenFile, new OpenFileArguments(path, Preview: true)));

	/// <summary>Raised when a command needs a child window, which only the window can open.</summary>
	internal event EventHandler<DialogRequestedEventArgs>? DialogRequested;

	/// <summary>The commands that the menus list, in menu order.</summary>
	internal IReadOnlyList<SampleCommand> MenuCommands { get; }

	/// <summary>Every command of the sample: the ones the menus list, and the ones that take arguments.</summary>
	internal CommandCatalog Catalog { get; }

	/// <summary>Runs the commands of <see cref="Catalog"/> for a key, a menu item, the palette and a window.</summary>
	internal CommandRunner Runner { get; }

	/// <summary>
	/// Tracks each run of <see cref="Runner"/> as an operation, which the taskbar button of a window shows as progress.
	/// </summary>
	internal OperationTracker Operations { get; }

	/// <summary>The entries of the context menu of an editor, which the menu lists each time it opens.</summary>
	internal IReadOnlyList<ContextMenuEntry> EditorContextMenu => s_editorContextMenu;

	/// <summary>
	/// The entries of the context menu of a tab, which the menu lists each time it opens and which act on the tab
	/// the pointer pressed.
	/// </summary>
	internal IReadOnlyList<ContextMenuEntry> TabContextMenu => s_tabContextMenu;

	/// <summary>The commands that convert the indentation of the active pane, in menu order.</summary>
	internal IReadOnlyList<SampleCommand> IndentationCommands =>
		[
			.. MenuCommands.Where(command =>
				command.Id
					is SampleCommandIds.ConvertIndentationToSpaces
						or SampleCommandIds.ConvertIndentationToTabs
						or SampleCommandIds.ReindentSpaces
			),
		];

	/// <summary>The menus of the window, which the placement of each menu command gives their entries.</summary>
	internal CommandSurface Surface { get; }

	/// <summary>The key bindings that run the commands.</summary>
	internal SampleKeyBindings KeyBindings { get; }

	/// <summary>
	/// The command palette, which lists the commands with their shortcuts and runs the one the user picks.
	/// </summary>
	internal SampleQuickPick QuickPick { get; }

	/// <summary>
	/// Starts a command and returns, as a key press
	/// or a menu click does; <see cref="CommandRunner.CommandRunCompleted"/> reports how it ended.
	/// </summary>
	/// <param name="commandId">The identifier of a command in <see cref="SampleCommandIds"/>.</param>
	internal void RunCommand(string commandId) => Runner.Start(new CommandRunRequest(commandId));

	/// <summary>
	/// The title of a command as the palette and the key bindings window list it, or its identifier when the catalog
	/// lacks the command.
	/// </summary>
	internal string GetTitle(string commandId) =>
		Catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor) ? descriptor.Title ?? commandId : commandId;

	/// <summary>
	/// Shows a file in a tab as the explorer does, and reports a failure in the status line with the failure code
	/// of the store.
	/// </summary>
	/// <param name="path">The file to show.</param>
	internal Task OpenFromExplorerAsync(string path) =>
		Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.OpenFile, new OpenFileArguments(path)));

	/// <summary>
	/// Runs the command that renames the symbol at the caret, which the rename window does once it has collected
	/// the new name.
	/// </summary>
	internal Task RenameSymbolAsync(string newName) =>
		Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.RenameTo, new RenameToArguments(newName)));

	public void Dispose()
	{
		Surface.Dispose();
		QuickPick.Dispose();
	}

	private static string PlainText(string menuText) => menuText.Replace("_", string.Empty, StringComparison.Ordinal);

	// The access key of a caption is the character after its underscore.
	private static char? FindAccessKey(string caption)
	{
		int mark = caption.IndexOf('_', StringComparison.Ordinal);
		return mark >= 0 && mark + 1 < caption.Length ? caption[mark + 1] : null;
	}

	private char? FindMenuAccessKey(string path)
	{
		string? caption = MenuCommands.Select(command => command.Menu).FirstOrDefault(menu => PlainText(menu) == path);
		return caption is null ? null : FindAccessKey(caption);
	}

	// A menu entry takes its menu, its separator and its access key from the caption, the menu name and the group flag of the command.
	private static SampleCommand PlaceInMenu(SampleCommand command)
	{
		CommandDescriptor descriptor = command.Descriptor.WithMenuPlacement(PlainText(command.Menu), command.BeginsGroup);

		if (FindAccessKey(command.Caption) is { } accessKey)
			descriptor = descriptor.WithAccessKey(accessKey);

		return command with
		{
			Descriptor = descriptor,
		};
	}

	// A keybindings.json that the store cannot read or that the service rejects, such as one of another schema version or with two commands on one
	// chord, leaves the catalog defaults in force. The store then refuses every save, so the file stays as the user wrote it. The sample reads the
	// file once and never calls ReloadAsync, so it rejects a file that is locked at startup for the whole session; a host that reloads rejects only
	// an InvalidDataException and lets a later ReloadAsync read a file that is free again.
	private SampleKeyBindings CreateKeyBindings(SampleFiles files)
	{
		var overridesStore = JsonKeyBindingOverrideStore.Create(files.KeyBindingsPath);

		try
		{
			return CreateKeyBindings(overridesStore);
		}
		catch (Exception exception)
			when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
		{
			LogKeyBindingsRejected(_logger, exception, files.KeyBindingsPath);
			overridesStore.Reject(exception.Message);

			return CreateKeyBindings(overridesStore);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The key bindings in {Path} were rejected, so the default key bindings apply.")]
	private static partial void LogKeyBindingsRejected(ILogger logger, Exception exception, string path);

	private SampleKeyBindings CreateKeyBindings(JsonKeyBindingOverrideStore overridesStore)
	{
		return new(
			overridesStore,
			dispatcher: _dispatcher,
			isEditorFocused: () => _tabs.ActivePane?.Editor.TextArea.IsKeyboardFocusWithin == true,
			runsAnywhere: commandId => MenuCommands.Any(command => command.Id == commandId && command.RunsAnywhere),
			canRun: Runner.CanRun,
			run: RunCommand
		);
	}

	// Every run ends here, whichever surface started it: a key, a menu item, the palette or a window. The output panel is the log of the runs,
	// and the status line carries the reason of a run that did not complete, so the menu and the palette need no error handling of their own.
	private void ToggleShowAllFiles()
	{
		_files.Visibility.ShowAllFiles = !_files.Visibility.ShowAllFiles;
		_statusBar.Report(_files.Visibility.ShowAllFiles ? "The explorer shows all files" : "The explorer shows the files of the sample");
	}

	private void ToggleFuzzyFilter()
	{
		_explorer.ToggleFuzzyFilter();
		_statusBar.Report(_explorer.UsesFuzzyFilter ? "The filter of the explorer is fuzzy" : "The filter of the explorer holds the text whole");
	}

	private void HandleCommandRunCompleted(CommandRunCompletedEventArgs e)
	{
		CommandRunResult result = e.Result;

		_outputLog.Append(
			result.Message is null ? $"{e.Request} -> {result.Outcome}" : $"{e.Request} -> {result.Outcome}: {result.Message}",
			reveal: false
		);

		switch (result.Outcome)
		{
			case CommandRunOutcome.Completed:
			case CommandRunOutcome.Canceled:
				break;

			case CommandRunOutcome.Failed:
				LogCommandFailed(_logger, result.Exception, e.Request.ToString());
				_statusBar.Report($"Failed: {result.Message}");
				break;

			default:
				_statusBar.Report(result.Message ?? result.Outcome.ToString());
				break;
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The command {Request} failed.")]
	private static partial void LogCommandFailed(ILogger logger, Exception? exception, string request);

	// The key bindings and the commands are two catalogs of strings that the sample writes twice, so a mistyped id would bind a key to nothing.
	private void ThrowForUnknownCommands()
	{
		IReadOnlyList<string> unknown = KeyBindings.FindUnknownCommands(Catalog.Descriptors.Select(command => command.Id));

		if (unknown.Count > 0)
			throw new InvalidOperationException($"No command has the id of these key bindings: {string.Join(", ", unknown)}.");
	}

	// The command that opens a tab for a document that has no file yet. It answers the URI of the document, which the commands that act on a
	// document accept as its path until a save as gives it a file.
	private CommandDescriptor CreateNewFileCommand()
	{
		return CommandDescriptor
			.Create<OpenedFile>(
				SampleCommandIds.NewFile,
				CommandKind.Action,

				async (_, _) =>
				{
					SamplePane pane = await _tabs.NewUntitledAsync();
					return new OpenedFile(pane.FilePath, pane.Title);
				}
			)
			.WithTitle("New file")
			.WithCategory("File")
			.WithDescription(
				"Opens a new untitled document in a tab and makes it the active document. It has no file, so the answer names it by an untitled URI, "
					+ "which the other document commands take as the path. Give it a file with file.saveAsTo."
			);
	}

	// The color is the one whose swatch the user pressed, or else the one that holds the caret. The list opens in the quick pick unless the
	// arguments name a presentation, which an agent without a screen writes directly.
	private async Task<ColorReading> ChangeColorAsync(ChangeColorArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (pane.Session.Language.Colors is not { } colors)
			throw new CommandUnavailableException($"No language provider answers colors for {pane.Title}.");

		if (colors.TakePressedOrAtCaret() is not { } color)
			throw new CommandUnavailableException($"The caret of {pane.Title} is not in a color.");

		string text = color.Range.GetText(pane.Editor.Text);
		IReadOnlyList<ColorPresentation> presentations = await colors.GetPresentationsAsync(color);

		if (presentations.Count == 0)
			throw new CommandUnavailableException($"Nothing can write the color {text} of {pane.Title} another way.");

		IReadOnlyList<string> labels = [.. presentations.Select(presentation => presentation.Label)];

		if (arguments.Presentation is not { } index)
		{
			QuickPick.OpenColorPresentations(presentations, colors.TryApply);

			return new ColorReading(
				Path: pane.FilePath,
				Offset: color.Range.Offset,
				Length: color.Range.Length,
				text,
				Presentations: labels,
				Applied: false
			);
		}

		if (index < 0 || index >= presentations.Count)
			throw new CommandInvalidArgumentsException($"presentation must be between 0 and {presentations.Count - 1}.");

		if (!colors.TryApply(presentations[index]))
			throw new CommandUnavailableException($"The document {pane.Title} changed before the color could be written.");

		_statusBar.Report($"Wrote the color as {labels[index]}");

		return new ColorReading(
			Path: pane.FilePath,
			Offset: color.Range.Offset,
			Length: color.Range.Length,
			text,
			Presentations: labels,
			Applied: true
		);
	}

	// The command that shows a file in a tab. It takes the file as an argument, so a key or the palette cannot run it, and the menu runs the
	// preset of it that names the settings file. The explorer and the quick open run it with the file they picked.
	private CommandDescriptor CreateOpenFileCommand()
	{
		return CommandDescriptor
			.Create<OpenFileArguments, OpenedFile>(
				SampleCommandIds.OpenFile,
				CommandKind.Action,

				async (arguments, _, _) =>
				{
					string path = Path.GetFullPath(arguments.Path, _files.RootFolderPath);

					if (!File.Exists(path))
						throw new CommandUnavailableException($"{Path.GetFileName(path)} does not exist.");

					SamplePane pane = await _tabs.OpenAsync(path, preview: arguments.Preview);

					return new OpenedFile(pane.FilePath, pane.Title);
				}
			)
			.WithTitle("Open file")
			.WithCategory("File")
			.WithDescription(
				"Shows a file in a tab and makes it the active document. Call it to read or edit a file that is not open yet. The path is absolute or relative to "
					+ "the open folder, and a file that does not exist is unavailable. With preview the tab is the preview tab of the active group, which the next "
					+ "preview replaces unless the document is edited, pinned or kept open."
			);
	}

	// The command that a window runs on a double click of a row of the hierarchy panel. It takes the index of the row, so no menu lists it.
	private CommandDescriptor CreateToggleHierarchyRowCommand()
	{
		return CommandDescriptor
			.Create<ToggleHierarchyArguments, HierarchyReading>(
				SampleCommandIds.ToggleHierarchyRow,
				CommandKind.Action,
				(arguments, _, _) => _navigation.ToggleHierarchyAsync(arguments)
			)
			.WithTitle("Expand or collapse hierarchy row")
			.WithCategory("Navigate")
			.WithDescription(
				"Expands a collapsed row of the hierarchy panel, which asks the language provider for the next level once, or collapses an expanded row, "
					+ "and answers the rows of the panel. A double click on a row does the same. No open hierarchy, a row that does not exist, and a provider "
					+ "with no answer are unavailable."
			);
	}

	private void RefreshBlockedStepCommands()
	{
		Runner.RaiseCommandStateChanged(SampleCommandIds.UndoHereOnly);
		Runner.RaiseCommandStateChanged(SampleCommandIds.DiscardStep);
	}

	// The two ways around a blocked step, cutting it and discarding it, apply only while something is in its way.
	private string? FindNotBlockedReason()
	{
		if (_documents.Undo.UndoTracker.ActiveHistory?.NextUndo is not { } newest)
			return "There is no step to undo";

		return newest.FindBlockingStep() is null ? "No step of another file is in the way of the newest step" : null;
	}

	private UndoStep RequireNewestStep() =>
		_documents.Undo.UndoTracker.ActiveHistory?.NextUndo ?? throw new CommandUnavailableException("There is no step to undo.");

	// The command that the rename window runs once it has collected the new name. The command that opens the window is Interactive, and this
	// one is an Action that a script or a replay can run, because a command never opens a window itself.
	private async Task UndoHereOnlyAsync()
	{
		UndoStep newest = RequireNewestStep();
		UndoResult result = await newest.History.UndoHereOnlyAsync(newest);

		if (result.Outcome is not (UndoOutcome.Applied or UndoOutcome.Incomplete))
			throw new CommandUnavailableException(result.Message ?? "The step cannot be cut.");
	}

	private void DiscardStep()
	{
		UndoStep newest = RequireNewestStep();

		newest.History.Discard(newest, "the step that was discarded");
		_statusBar.Report("Discarded the newest step without running it");
	}

	// The rename names its own step after the new name, which only its arguments know, so the runner opens no group for it.
	private UndoGroup? CreateUndoGroup(CommandDescriptor descriptor) =>
		descriptor.Id == SampleCommandIds.RenameTo ? null : _undoCommands.BeginGroup(descriptor);

	private CommandDescriptor CreateRenameToCommand()
	{
		return CommandDescriptor
			.Create<RenameToArguments, RenamedSymbol>(
				SampleCommandIds.RenameTo,
				CommandKind.Action,
				async (arguments, _, _) => new RenamedSymbol(await _navigation.RenameAsync(_tabs.RequirePane(), arguments.NewName))
			)
			.WithTitle("Rename symbol to")
			.WithCategory("Edit")
			.WithDescription(
				"Renames the symbol at the caret of the active document in every document the language provider names, open or not, and returns how many "
					+ "documents changed. Prefer it to edit.replaceText for a symbol, because it follows the references."
			);
	}

	// A command of the Transform menu: it applies one transform of the selected text or lines, as one undo step, and answers the changed document.
	private SampleCommand Transform(string id, string caption, LineEditKind kind, string unchanged, string description, bool beginsGroup = false)
	{
		return Command<DocumentArguments, ChangedDocument>(
			id,
			caption,
			menu: "_Transform",
			runAsync: arguments => _edits.EditLinesAsync(arguments, kind, unchanged),
			description,
			beginsGroup
		);
	}

	private SampleCommand Command(
		string id,
		string caption,
		string menu,
		Func<Task> runAsync,
		CommandKind kind = CommandKind.Action,
		bool beginsGroup = false,
		bool runsAnywhere = false,
		string? description = null,
		Func<string?>? getUnavailableReason = null
	)
	{
		var created = CommandDescriptor.CreateWithoutResult(id, kind, (_, _) => runAsync());
		return ToSampleCommand(created, caption, menu, beginsGroup, runsAnywhere, description, getUnavailableReason);
	}

	// A command that takes a document as an argument and answers with data, so a caller with no window reads what it did. A key, a menu item
	// and the palette run it with no arguments, which act on the active document.
	private SampleCommand Command<TArguments, TAnswer>(
		string id,
		string caption,
		string menu,
		Func<TArguments, Task<TAnswer>> runAsync,
		string description,
		bool beginsGroup = false,
		bool runsAnywhere = false,
		Func<string?>? getUnavailableReason = null
	)
	{
		var created = CommandDescriptor.Create<TArguments, TAnswer>(id, CommandKind.Action, (arguments, _, _) => runAsync(arguments));
		return ToSampleCommand(created, caption, menu, beginsGroup, runsAnywhere, description, getUnavailableReason);
	}

	// A command that takes no arguments and answers with data, so a caller with no window reads what it did.
	private SampleCommand Command<TAnswer>(
		string id,
		string caption,
		string menu,
		Func<Task<TAnswer>> runAsync,
		string description,
		bool beginsGroup = false,
		bool runsAnywhere = false,
		Func<string?>? getUnavailableReason = null
	)
	{
		var created = CommandDescriptor.Create<TAnswer>(id, CommandKind.Action, (_, _) => runAsync());
		return ToSampleCommand(created, caption, menu, beginsGroup, runsAnywhere, description, getUnavailableReason);
	}

	private SampleCommand ToSampleCommand(
		CommandDescriptor created,
		string caption,
		string menu,
		bool beginsGroup,
		bool runsAnywhere,
		string? description,
		Func<string?>? getUnavailableReason
	)
	{
		// The title and the category are the caption and the menu without the mark of the access key.
		CommandDescriptor descriptor = created.WithTitle(PlainText(caption)).WithCategory(PlainText(menu));

		if (description is not null)
			descriptor = descriptor.WithDescription(description);

		// A command that acts on the window applies at any time. One that acts on the editor needs a tab, and the keys, the menus and the palette ask.
		Func<string?>? check = getUnavailableReason ?? (runsAnywhere ? null : _tabs.FindNoDocumentReason);

		if (check is not null)
			descriptor = descriptor.WithAvailability(check);

		return new SampleCommand(descriptor, caption, menu, beginsGroup, runsAnywhere);
	}

	private SampleCommand Command(
		string id,
		string caption,
		string menu,
		Action run,
		CommandKind kind = CommandKind.Action,
		bool beginsGroup = false,
		bool runsAnywhere = false,
		string? description = null,
		Func<string?>? getUnavailableReason = null
	)
	{
		return Command(
			id,
			caption,
			menu,

			runAsync: () =>
			{
				run();
				return Task.CompletedTask;
			},

			kind,
			beginsGroup,
			runsAnywhere,
			description,
			getUnavailableReason
		);
	}

	// The steps of a command that only passes the time, so the progress of an operation can be watched on the taskbar button of the window.
	private static async Task ReportProgressAsync(CommandContext context, CancellationToken cancellationToken)
	{
		const int Steps = 20;

		for (int step = 1; step <= Steps; step++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
			context.Report(step / (double)Steps, $"Step {step} of {Steps}");
		}
	}

	private string? FindBookmarkTitle()
	{
		if (_tabs.ActivePane is not { } pane)
			return null;

		return pane.Session.LineStatus.BookmarkedLineNumbers.Contains(pane.Editor.TextArea.Caret.Line) ? "Remove bookmark" : "Add bookmark";
	}

	// A copy of the command whose descriptor carries a change that the factory methods above have no parameter for.
	private static SampleCommand WithDescriptor(SampleCommand command, Func<CommandDescriptor, CommandDescriptor> change)
	{
		return command with { Descriptor = change(command.Descriptor) };
	}

	// The menu shows the command with a check mark while the check holds.
	private static SampleCommand WithChecked(SampleCommand command, Func<bool> isChecked)
	{
		return command with { Descriptor = command.Descriptor.WithChecked(isChecked) };
	}

	// A command that opens a window or a popup waits for the user, so it is Interactive. Every other command is an Action. Each reads the
	// active pane when it runs, so it acts on the editor that has the focus.
	private List<SampleCommand> CreateMenuCommands(CommandDescriptor openFile)
	{
#pragma warning disable IDE0200
		return
		[
			new SampleCommand(Descriptor: CreateNewFileCommand(), Caption: "_New file", Menu: "_File", RunsAnywhere: true),

			Command(
				id: SampleCommandIds.NewFileInFolder,
				caption: "New file in _folder...",
				menu: "_File",
				run: () => RequestDialog(SampleDialogKind.NewFile, _entries.ActiveFolder()),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.NewFolder,
				caption: "New f_older...",
				menu: "_File",
				run: () => RequestDialog(SampleDialogKind.NewFolder, _entries.ActiveFolder()),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			// The menu runs a preset of the open command, which gives the command its argument.
			new SampleCommand(
				Descriptor: CommandDescriptor
					.Preset(SampleCommandIds.OpenSettings, openFile, new OpenFileArguments(_files.SettingsPath))
					.WithTitle("Open settings")
					.WithCategory("File"),

				Caption: "Open s_ettings",
				Menu: "_File",
				RunsAnywhere: true
			),

			new SampleCommand(Descriptor: _operations.CreateSaveCommand(), Caption: "_Save", Menu: "_File", BeginsGroup: true, RunsAnywhere: true),

			Command(
				id: SampleCommandIds.SaveAs,
				caption: "Sa_ve as...",
				menu: "_File",
				runAsync: _operations.SaveAsWithPromptAsync,
				kind: CommandKind.Interactive,
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			new SampleCommand(Descriptor: _operations.CreateSaveAllCommand(), Caption: "Save _all", Menu: "_File", RunsAnywhere: true),

			Command(
				id: SampleCommandIds.CompareWithSaved,
				caption: "Co_mpare with saved...",
				menu: "_File",
				run: () => RequestDialog(SampleDialogKind.CompareWithSaved),
				kind: CommandKind.Interactive,
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.Revert,
				caption: "_Revert",
				menu: "_File",
				runAsync: _operations.RevertDocumentAsync,
				description: "Drops the unsaved changes of a document, in every tab that shows it, and keeps what is on disk. Answers the document after the revert. Prefer edit.undo to step back one change.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, ClosedFile>(
				id: SampleCommandIds.CloseTab,
				caption: "_Close tab",
				menu: "_File",
				runAsync: _operations.CloseTabAsync,
				description: "Closes the tab of a document and answers the tab it closed. When no other tab shows the document and it has unsaved changes, the window asks the user what to do with them, so save with file.save first. A tab that stays open is unavailable, with the reason.",
				beginsGroup: true,
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, ClosedFiles>(
				id: SampleCommandIds.CloseOtherTabs,
				caption: "Close _other tabs",
				menu: "_File",
				runAsync: _operations.CloseOtherTabsAsync,
				description: "Closes the other tabs of the group that shows a document, and keeps that tab and the pinned tabs. Answers the tabs it closed, in the order they closed. A tab whose document has unsaved changes and no other tab asks the user first, so save with file.saveAll first; a tab that stays open ends the run as unavailable, with the reason.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, ClosedFiles>(
				id: SampleCommandIds.CloseTabsToTheRight,
				caption: "Close tabs to the _right",
				menu: "_File",
				runAsync: _operations.CloseTabsToTheRightAsync,
				description: "Closes the tabs that follow the tab of a document in its group, the pinned ones excepted. Answers the tabs it closed. Unsaved changes ask the user first, as file.closeOtherTabs does.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<ClosedFiles>(
				id: SampleCommandIds.CloseSavedTabs,
				caption: "Close sa_ved tabs",
				menu: "_File",
				runAsync: _operations.CloseSavedTabsAsync,
				description: "Closes the tabs of every group whose documents have no unsaved changes, the pinned ones excepted, and answers the tabs it closed.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<ClosedFiles>(
				id: SampleCommandIds.CloseAllTabs,
				caption: "Close all _tabs",
				menu: "_File",
				runAsync: _operations.CloseAllTabsAsync,
				description: "Closes every tab of every group, the pinned ones excepted, and answers the tabs it closed. A document with unsaved changes asks the user first, and a tab that stays open ends the run as unavailable, with the reason.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, OpenedFile>(
				id: SampleCommandIds.PinTab,
				caption: "_Pin tab",
				menu: "_File",
				runAsync: _tabs.PinTabAsync,
				description: "Pins the tab of a document, which moves it to the end of the pinned tabs at the start of its group, and answers the tab. Closing the other tabs, the tabs to the right, the saved tabs or all tabs leaves a pinned tab open.",
				beginsGroup: true,
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindPinReason
			),

			Command<DocumentArguments, OpenedFile>(
				id: SampleCommandIds.UnpinTab,
				caption: "Unpin ta_b",
				menu: "_File",
				runAsync: _tabs.UnpinTabAsync,
				description: "Unpins the tab of a document, which moves it to the first place after the pinned tabs of its group, and answers the tab.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindUnpinReason
			),

			Command<DocumentArguments, OpenedFile>(
				id: SampleCommandIds.KeepTabOpen,
				caption: "_Keep tab open",
				menu: "_File",
				runAsync: _tabs.KeepTabOpenAsync,
				description: "Makes the preview tab of a document a tab that the next preview does not replace, and answers the tab. A tab opened by a click or a jump is a preview until it is edited, pinned, opened again or kept open; a tab that is open to stay already is unavailable.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindKeepReason
			),

			.. _undoCommands.Commands.Select(
				(descriptor, index) => new SampleCommand(descriptor, Caption: index == 0 ? "_Undo" : "_Redo", Menu: "_Edit", RunsAnywhere: true)
			),

			Command(
				id: SampleCommandIds.UndoHereOnly,
				caption: "Undo in this _file only",
				menu: "_Edit",
				runAsync: UndoHereOnlyAsync,
				runsAnywhere: true,

				description: "Undoes the part of the newest step that belongs to the history that has the focus, when newer steps of another file are in its way and "
					+ "each of its changes touches one file. The rest of the step stays below those steps.",

				getUnavailableReason: FindNotBlockedReason
			),

			Command(
				id: SampleCommandIds.DiscardStep,
				caption: "Discard the _blocked step",
				menu: "_Edit",

				runAsync: () =>
				{
					DiscardStep();
					return Task.CompletedTask;
				},

				runsAnywhere: true,

				description: "Drops the newest step of the history that has the focus without running it, and ends the steps before it, because they were made for the "
					+ "state that the step changed. The steps above it stay.",

				getUnavailableReason: FindNotBlockedReason
			),

			Command(
				id: SampleCommandIds.Cut,
				beginsGroup: true,
				caption: "Cu_t",
				menu: "_Edit",
				run: () => _tabs.RequirePane().Editor.Cut(),
				description: "Cuts the selection of the active document to the clipboard."
			),

			Command(
				id: SampleCommandIds.Copy,
				caption: "_Copy",
				menu: "_Edit",
				run: () => _tabs.RequirePane().Editor.Copy(),
				description: "Copies the selection of the active document to the clipboard."
			),

			Command(
				id: SampleCommandIds.Paste,
				caption: "_Paste",
				menu: "_Edit",
				run: () => _tabs.RequirePane().Editor.Paste(),
				description: "Pastes the clipboard into the active document at the caret."
			),

			Command(
				id: SampleCommandIds.Complete,
				beginsGroup: true,
				caption: "_Complete word",
				menu: "_Edit",
				runAsync: () => _tabs.RequirePane().Session.Language.Completion?.RequestAsync() ?? Task.CompletedTask,
				kind: CommandKind.Interactive
			),

			Command(id: SampleCommandIds.CodeActions, caption: "_Quick fix", menu: "_Edit", runAsync: _edits.QuickFixAsync, kind: CommandKind.Interactive),

			Command(
				id: SampleCommandIds.TriggerInlineCompletion,
				caption: "Trigger inline s_uggestion",
				menu: "_Edit",
				run: () => _tabs.RequirePane().Session.Language.InlineCompletions?.Trigger(),
				kind: CommandKind.Interactive
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.ToggleComment,
				caption: "Toggle line _comment",
				menu: "_Edit",
				runAsync: _edits.ToggleCommentAsync,
				description: "Comments or uncomments the line at the caret, or the selected lines, of a document with the line comment of its language, and answers the document after the change. Only Lua, C# and Visual Basic documents have one.",
				beginsGroup: true,
				getUnavailableReason: () => _tabs.ActivePane is { } pane ? SampleEdits.FindLineCommentsReason(pane) : SampleTabs.NoDocumentReason
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.ToggleBlockComment,
				caption: "Toggle _block comment",
				menu: "_Edit",
				runAsync: _edits.ToggleBlockCommentAsync,
				description: "Wraps the selection of a document in a block comment, or removes the block comment around it, and answers the document after the change. A caret with no selection inserts an empty block comment, or removes the one it is in. Lua and C# have block comments, and a Visual Basic document comments the selected lines instead.",
				getUnavailableReason: () => _tabs.ActivePane is { } pane ? SampleEdits.FindLineCommentsReason(pane) : SampleTabs.NoDocumentReason
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.TrimWhitespace,
				caption: "_Trim trailing whitespace",
				menu: "_Edit",
				runAsync: _edits.TrimWhitespaceAsync,
				description: "Removes the trailing whitespace of every line of a document as one undo step, and answers the document after the change. Prefer it to edit.replaceText for whitespace-only cleanup."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.Format,
				caption: "_Format document",
				menu: "_Edit",
				runAsync: _edits.FormatDocumentAsync,
				description: "Formats a document with the formatting provider of its language, and answers the document after the change. A language with no provider has its trailing whitespace trimmed instead. A formatting that applied no edit because the document changed meanwhile, or because the edits conflict, is unavailable."
			),

			Command<DocumentArguments, SelectionReading>(
				id: SampleCommandIds.ExpandSelection,
				caption: "E_xpand selection",
				menu: "_Edit",
				runAsync: _navigation.ExpandSelectionAsync,
				description: "Grows the selection of a document to the next syntax range that encloses it, from the ranges of the language server, and answers the selection. Each call grows it one step. A document with no language server, and a selection that is the outermost range, are unavailable.",
				beginsGroup: true
			),

			Command<DocumentArguments, SelectionReading>(
				id: SampleCommandIds.ShrinkSelection,
				caption: "S_hrink selection",
				menu: "_Edit",
				runAsync: arguments => Task.FromResult(_navigation.ShrinkSelection(arguments)),
				description: "Restores the selection of a document before its last expansion, one step back at a time, and answers the selection. A selection that the expansion did not make is unavailable."
			),

			Command<ChangeColorArguments, ColorReading>(
				id: SampleCommandIds.ChangeColor,
				caption: "Change _color...",
				menu: "_Edit",
				runAsync: ChangeColorAsync,
				description: "Lists the ways to write the color that holds the caret of a document, or that a press on its swatch chose, in the color mode of the quick pick, and answers the color and the labels of its presentations. A press on the swatch of a color does the same. With a presentation index, it writes that presentation as one undo step instead of opening the list. A caret outside a color, a language with no color provider, and a color that nothing can write are unavailable."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.FormatSelection,
				caption: "Format _selection",
				menu: "_Edit",
				runAsync: _edits.FormatSelectionAsync,
				description: "Formats the selected text of a document with the range formatting of the language server, and answers the document after the change. A language server also formats the line around the caret as a trigger character is typed, such as a closing brace. A document with no language server, and an empty selection, are unavailable."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.DuplicateLinesUp,
				caption: "Duplicate lines _up",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.DuplicateLinesUp, "Nothing to duplicate"),
				description: "Copies the lines of the selection, or the caret line, above themselves as one undo step, and answers the document after the change. A collapsed fold counts as one line.",
				beginsGroup: true
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.DuplicateLinesDown,
				caption: "Duplicate lines _down",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.DuplicateLinesDown, "Nothing to duplicate"),
				description: "Copies the lines of the selection, or the caret line, below themselves as one undo step, and answers the document after the change. A collapsed fold counts as one line."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.MoveLinesUp,
				caption: "Move lines u_p",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.MoveLinesUp, "The lines are already at the top"),
				description: "Swaps the lines of the selection, or the caret line, with the line above as one undo step, and answers the document after the change. A collapsed fold counts as one line."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.MoveLinesDown,
				caption: "Move lines dow_n",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.MoveLinesDown, "The lines are already at the bottom"),
				description: "Swaps the lines of the selection, or the caret line, with the line below as one undo step, and answers the document after the change. A collapsed fold counts as one line."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.JoinLines,
				caption: "_Join lines",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.JoinLines, "There is no next line to join"),
				description: "Joins the lines of the selection, or the caret line with the next line, into one line as one undo step, and answers the document after the change. A joined line loses its indentation and a single space separates the parts."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.DeleteLines,
				caption: "Delete _line",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.DeleteLines, "There is no line to delete"),
				description: "Deletes the lines of the selection, or the caret line, with their line breaks as one undo step, and answers the document after the change. A collapsed fold counts as one line."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.InsertLineBelow,
				caption: "Insert line _below",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.InsertLineBelow, "There is no line to start below"),
				description: "Starts a new line below the caret line, or below the lines of the selection, at the indentation the language gives a line there, and puts the caret on it as one undo step. Answers the document after the change. A collapsed fold counts as one line."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.InsertLineAbove,
				caption: "Insert line _above",
				menu: "_Edit",
				runAsync: arguments => _edits.EditLinesAsync(arguments, LineEditKind.InsertLineAbove, "There is no line to start above"),
				description: "Starts a new line above the caret line, or above the lines of the selection, at the indentation the language gives a line there, and puts the caret on it as one undo step. Answers the document after the change. A collapsed fold counts as one line."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.CutToLineEnd,
				caption: "Cut to line _end",
				menu: "_Edit",
				runAsync: _edits.CutToLineEndAsync,
				description: "Cuts the text from the caret to the end of its line to the clipboard as one undo step, or the line break when the caret is at the end of the line, and answers the document after the change."
			),

			Transform(
				id: SampleCommandIds.ToggleCase,
				caption: "To_ggle case",
				kind: LineEditKind.ToggleCase,
				unchanged: "There is no letter to change",
				description: "Turns the selected text, or the word at the caret, into upper case, or into lower case when it is upper case already, as one undo step, and answers the document after the change."
			),

			Transform(
				id: SampleCommandIds.ConvertToTitleCase,
				caption: "Convert to t_itle case",
				kind: LineEditKind.ConvertToTitleCase,
				unchanged: "There is no text to turn into title case",
				description: "Converts the selected text, or the word at the caret, to Title Case, with a capital on each word and a space between the words, as one undo step, and answers the document after the change. Underscores, hyphens and whitespace separate words, and so do the humps of camel case.",
				beginsGroup: true
			),

			Transform(
				id: SampleCommandIds.ConvertToCamelCase,
				caption: "Convert to _camel case",
				kind: LineEditKind.ConvertToCamelCase,
				unchanged: "There is no text to turn into camel case",
				description: "Converts the selected text, or the word at the caret, to camelCase: the words are joined and each but the first starts with a capital, as one undo step, and answers the document after the change."
			),

			Transform(
				id: SampleCommandIds.ConvertToSnakeCase,
				caption: "Convert to s_nake case",
				kind: LineEditKind.ConvertToSnakeCase,
				unchanged: "There is no text to turn into snake case",
				description: "Converts the selected text, or the word at the caret, to snake_case: the words are in lower case and joined with underscores, as one undo step, and answers the document after the change."
			),

			Transform(
				id: SampleCommandIds.ConvertToKebabCase,
				caption: "Convert to _kebab case",
				kind: LineEditKind.ConvertToKebabCase,
				unchanged: "There is no text to turn into kebab case",
				description: "Converts the selected text, or the word at the caret, to kebab-case: the words are in lower case and joined with hyphens, as one undo step, and answers the document after the change."
			),

			Transform(
				id: SampleCommandIds.SortLinesAscending,
				caption: "_Sort lines ascending",
				kind: LineEditKind.SortLinesAscending,
				unchanged: "There are no two lines to sort, or they are in order already",
				description: "Sorts the lines of the selection in ordinal order, as one undo step, and answers the document after the change. A collapsed fold counts as one line, sorted by its first line.",
				beginsGroup: true
			),

			Transform(
				id: SampleCommandIds.SortLinesDescending,
				caption: "Sort lines _descending",
				kind: LineEditKind.SortLinesDescending,
				unchanged: "There are no two lines to sort, or they are in order already",
				description: "Sorts the lines of the selection in descending ordinal order, as one undo step, and answers the document after the change. A collapsed fold counts as one line, sorted by its first line."
			),

			Transform(
				id: SampleCommandIds.ReverseLines,
				caption: "_Reverse lines",
				kind: LineEditKind.ReverseLines,
				unchanged: "There are no two different lines to reverse",
				description: "Reverses the order of the lines of the selection, as one undo step, and answers the document after the change. A collapsed fold counts as one line."
			),

			Transform(
				id: SampleCommandIds.RemoveDuplicateLines,
				caption: "Remove d_uplicate lines",
				kind: LineEditKind.RemoveDuplicateLines,
				unchanged: "No line of the selection repeats an earlier one",
				description: "Removes every line of the selection whose text an earlier selected line already has, as one undo step, and answers the document after the change. A collapsed fold counts as one line."
			),

			Transform(
				id: SampleCommandIds.TrimLineWhitespace,
				caption: "_Trim trailing whitespace of lines",
				kind: LineEditKind.TrimTrailingWhitespace,
				unchanged: "No selected line ends in whitespace",
				description: "Removes the spaces and tabs at the end of the lines of the selection, or of the caret line, as one undo step, and answers the document after the change. Prefer edit.trimWhitespace for the whole document."
			),

			WithDescriptor(
				Transform(
					id: SampleCommandIds.TransposeCharacters,
					caption: "Swap c_haracters",
					kind: LineEditKind.TransposeCharacters,
					unchanged: "There are no two characters to swap here",
					description: "Swaps the characters before and after the caret, or the last two characters of the line when the caret is at its end, as one undo step, and answers the document after the change. The selection plays no part.",
					beginsGroup: true
				),

				descriptor => descriptor.WithFormerIds(SampleCommandIds.FormerTransposeCharacters)
			),

			WithDescriptor(
				Transform(
					id: SampleCommandIds.TransposeWords,
					caption: "Swap _words",
					kind: LineEditKind.TransposeWords,
					unchanged: "There are no two words to swap on this line",
					description: "Swaps the word at the caret with the next word of the line, or the last two words when no word follows, as one undo step, and answers the document after the change. The selection plays no part."
				),

				descriptor => descriptor.WithFormerIds(SampleCommandIds.FormerTransposeWords)
			),

			WithChecked(
				Command(
					id: SampleCommandIds.TogglePasteReindent,
					caption: "Re-indent pasted te_xt",
					menu: "_Edit",
					run: _tabs.TogglePasteReindent,
					runsAnywhere: true,
					description: "Turns on or off the re-indentation of pasted text in every editor: while it is on, a pasted block of lines moves to the indentation of the place it was pasted at and keeps the indentation of its lines relative to each other. On by default."
				),

				() => _tabs.PasteReindentEnabled
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.ConvertIndentationToSpaces,
				caption: "Convert indentation to s_paces",
				menu: "_Edit",

				runAsync: arguments =>
					_edits.ChangeIndentationAsync(
						arguments,
						change: editing => editing.ConvertIndentationToSpaces(),
						changed: "Converted the indentation to spaces",
						unchanged: "No line is indented with a tab; the editor now inserts spaces"
					),

				description: "Replaces the tab indentation of a document with spaces, makes the editor insert spaces from then on, and answers the document after the change. Prefer it to edit.replaceText for a change that touches every indented line.",
				beginsGroup: true
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.ConvertIndentationToTabs,
				caption: "Convert indentation to t_abs",
				menu: "_Edit",

				runAsync: arguments =>
					_edits.ChangeIndentationAsync(
						arguments,
						change: editing => editing.ConvertIndentationToTabs(),
						changed: "Converted the indentation to tabs",
						unchanged: "No indentation fills a tab stop; the editor now inserts tabs"
					),

				description: "Replaces the space indentation of a document that fills whole tab stops with tabs, makes the editor insert tabs from then on, and answers the document after the change."
			),

			Command<DocumentArguments, ChangedDocument>(
				id: SampleCommandIds.ReindentSpaces,
				caption: "Re_indent spaces to the indent size",
				menu: "_Edit",

				runAsync: arguments =>
					_edits.ChangeIndentationAsync(
						arguments,
						change: editing => editing.ReindentSpaces(),
						changed: "Resized the space indentation to the indent size",
						unchanged: "The text shows no space indentation of another size"
					),

				description: "Resizes the space indentation of a document to the indent size of the editor, for text that is indented with another number of spaces, and answers the document after the change."
			),

			Command(
				id: SampleCommandIds.Rename,
				caption: "_Rename symbol...",
				menu: "_Edit",
				run: () => RequestDialog(SampleDialogKind.Rename),
				kind: CommandKind.Interactive,
				beginsGroup: true
			),

			// The menu says what the command does to the caret line: it reads the bookmarks each time a menu opens or the palette lists.
			WithDescriptor(
				Command(
					id: SampleCommandIds.ToggleBookmark,
					caption: "Toggle _bookmark",
					menu: "_Edit",

					run: () =>
					{
						SamplePane pane = _tabs.RequirePane();
						pane.Session.LineStatus.ToggleBookmark(pane.Editor.CaretOffset);
					},

					description: "Adds or removes a bookmark on the caret line of the active document. A bookmark is a marker in the margin and changes no text."
				),

				descriptor => descriptor.WithContextTitle(FindBookmarkTitle).WithSearchAliases("mark line", "flag line")
			),

			Command(
				id: SampleCommandIds.OpenFind,
				caption: "_Find...",
				menu: "_Search",
				run: () => _find.OpenBar(showReplace: false),
				kind: CommandKind.Interactive
			),

			Command(
				id: SampleCommandIds.OpenReplace,
				caption: "_Replace...",
				menu: "_Search",
				run: () => _find.OpenBar(showReplace: true),
				kind: CommandKind.Interactive
			),

			Command<FindArguments, SelectionReading>(
				id: SampleCommandIds.FindNext,
				caption: "Find _next",
				menu: "_Search",
				runAsync: arguments => Task.FromResult(_find.FindNext(arguments)),
				description: "Selects the next match of a search in a document, wrapping to the start of the text, and answers the selection. Pass search, or omit it to use the text and the options of the find bar. A search with no match is unavailable.",
				beginsGroup: true
			),

			Command<FindArguments, SelectionReading>(
				id: SampleCommandIds.FindPrevious,
				caption: "Find _previous",
				menu: "_Search",
				runAsync: arguments => Task.FromResult(_find.FindPrevious(arguments)),
				description: "Selects the previous match of a search in a document, wrapping to the end of the text, and answers the selection. Pass search, or omit it to use the text and the options of the find bar. A search with no match is unavailable."
			),

			Command<FindAllArguments, LocationsReading>(
				id: SampleCommandIds.FindAll,
				caption: "Find _all",
				menu: "_Search",
				runAsync: arguments => Task.FromResult(_find.FindAll(arguments)),
				description: "Lists every match of a search in a document in the search results panel of the window, and answers the matches with their positions and lines. Pass search, or omit it to use the text and the options of the find bar. Offsets are zero-based UTF-16 code units."
			),

			Command<FindInFilesArguments, LocationsReading>(
				id: SampleCommandIds.FindInFiles,
				caption: "Find in f_iles",
				menu: "_Search",
				runAsync: arguments => _find.FindInFilesAsync(arguments),
				description: "Lists every match of a search in every file of the open folder in the search results panel of the window, and answers the matches with their files, positions and lines. Pass search, or omit it to use the text and the options of the find bar. Offsets are zero-based UTF-16 code units.",
				runsAnywhere: true
			),

			Command<ReplaceAllArguments, ReplacedText>(
				id: SampleCommandIds.ReplaceAll,
				caption: "_Replace all",
				menu: "_Search",
				runAsync: _find.ReplaceAllAsync,
				description: "Replaces every match of a search in a document with the replacement text as one undo step, leaves the file unsaved, and answers how many matches it replaced and the document after the change. Pass search and replacementText, or omit them to use the find bar. Prefer edit.replaceText for one known edit."
			),

			Command<ReplaceInFilesArguments, ReplacedInFiles>(
				id: SampleCommandIds.ReplaceInFiles,
				caption: "Replace in _files...",
				menu: "_Search",
				runAsync: arguments => _find.ReplaceInFilesAsync(arguments),
				description: "Replaces every match of a search in every file of the open folder with the replacement text, one change for each file through the document store, and answers how many matches and files it changed. An open document changes in its editor as one undo step and stays unsaved, and a file no tab shows is saved. Pass search or replacementText, or omit both to use the find bar, which asks first. Use include to limit the files, such as [\"*.lua\"].",
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.GoBack,
				caption: "Go _back",
				menu: "_Navigate",
				runAsync: _navigation.GoBackAsync,
				runsAnywhere: true,
				description: "Moves the caret to the place before the one it is at, in the same document or in another, which opens in its tab when it is closed. The history keeps the places the caret left by a go to definition, a reference, a search result, a problem or a move of ten lines or more, and it follows the text as it is edited. No earlier place is unavailable.",
				getUnavailableReason: () => _tabs.FindNoDocumentReason() ?? (_tabs.History.CanGoBack ? null : "There is no place to go back to.")
			),

			Command(
				id: SampleCommandIds.GoForward,
				caption: "Go for_ward",
				menu: "_Navigate",
				runAsync: _navigation.GoForwardAsync,
				runsAnywhere: true,
				description: "Moves the caret to the place that Go back came from. A new navigation empties the list. No later place is unavailable.",
				getUnavailableReason: () => _tabs.FindNoDocumentReason() ?? (_tabs.History.CanGoForward ? null : "There is no place to go forward to.")
			),

			Command(
				id: SampleCommandIds.GoToPreviousEdit,
				caption: "Go to last _edit",
				menu: "_Navigate",
				runAsync: _navigation.GoToPreviousEditAsync,
				runsAnywhere: true,
				description: "Moves the caret to the place that was edited last and away from the caret, and to older edit places when it is run again. An edit within ten lines of the last edit place replaces it. No earlier edit place is unavailable.",
				getUnavailableReason: () => _tabs.FindNoDocumentReason() ?? (_tabs.History.CanGoToPreviousEdit ? null : "There is no earlier edit place.")
			),

			Command(
				id: SampleCommandIds.GoToNextEdit,
				caption: "Go to ne_xt edit",
				menu: "_Navigate",
				runAsync: _navigation.GoToNextEditAsync,
				runsAnywhere: true,
				description: "Moves the caret to the edit place after the one that Go to last edit reached. No later edit place is unavailable.",
				getUnavailableReason: () => _tabs.FindNoDocumentReason() ?? (_tabs.History.CanGoToNextEdit ? null : "There is no later edit place.")
			),

			Command(
				id: SampleCommandIds.QuickOpen,
				caption: "Go to _file...",
				menu: "_Navigate",
				run: () => QuickPick.OpenFiles(),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.GoToLine,
				caption: "Go to _line...",
				menu: "_Navigate",
				run: () => QuickPick.OpenGoToLine(),
				kind: CommandKind.Interactive
			),

			Command(
				id: SampleCommandIds.GoToSymbol,
				caption: "Go to _symbol in editor...",
				menu: "_Navigate",
				run: () => QuickPick.OpenSymbols(),
				kind: CommandKind.Interactive
			),

			Command<DocumentArguments, SelectionReading>(
				id: SampleCommandIds.GoToMatchingBracket,
				caption: "Go to matching _bracket",
				menu: "_Navigate",
				runAsync: arguments => Task.FromResult(_navigation.GoToMatchingBracket(arguments)),
				description: "Moves the caret of a document to the partner of the round, square or curly bracket it touches, on the same side of it, and answers the selection. A caret that touches no bracket, or a bracket with no partner, is unavailable."
			),

			Command(
				id: SampleCommandIds.GoToWorkspaceSymbol,
				caption: "Go to symbol in _workspace...",
				menu: "_Navigate",
				run: () => QuickPick.OpenWorkspaceSymbols(),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			WithDescriptor(
				Command<DocumentArguments, SelectionReading>(
					id: SampleCommandIds.GoToDefinition,
					caption: "Go to _definition",
					menu: "_Navigate",
					runAsync: _navigation.GoToDefinitionAsync,
					description: "Moves the caret of a document to the definition of the symbol at the caret, when the language provider finds one, and answers the selection where the caret is now, which can be in another document. A symbol with no definition is unavailable.",
					beginsGroup: true
				),

				descriptor => descriptor.WithFormerIds(SampleCommandIds.FormerGoToDefinition)
			),

			Command<FindReferencesArguments, LocationsReading>(
				id: SampleCommandIds.FindReferences,
				caption: "Find all _references",
				menu: "_Navigate",
				runAsync: _navigation.FindReferencesAsync,
				description: "Lists the references of the symbol at the caret of a document in the references panel of the window, and answers them with their files, positions and lines. Offsets are zero-based UTF-16 code units."
			),

			Command<DocumentArguments, SelectionReading>(
				id: SampleCommandIds.GoToTypeDefinition,
				caption: "Go to _type definition",
				menu: "_Navigate",
				runAsync: _navigation.GoToTypeDefinitionAsync,
				description: "Moves the caret of a document to the definition of the type of the symbol at the caret, when the language server finds one, and answers the selection where the caret is now, which can be in another document. A symbol with no type definition, and a document with no language server, are unavailable."
			),

			Command<DocumentArguments, SelectionReading>(
				id: SampleCommandIds.GoToDeclaration,
				caption: "Go to d_eclaration",
				menu: "_Navigate",
				runAsync: _navigation.GoToDeclarationAsync,
				description: "Moves the caret of a document to the declaration of the symbol at the caret, when the language server finds one, and answers the selection where the caret is now, which can be in another document. A symbol with no declaration, and a document with no language server, are unavailable."
			),

			Command<FindReferencesArguments, LocationsReading>(
				id: SampleCommandIds.GoToImplementation,
				caption: "Go to _implementations",
				menu: "_Navigate",
				runAsync: _navigation.FindImplementationsAsync,
				description: "Lists the implementations of the symbol at the caret of a document in the references panel of the window, moves the caret there when the language server names exactly one, and answers the locations with their files, positions and lines. Offsets are zero-based UTF-16 code units. A symbol with no implementation, and a document with no language server, are unavailable."
			),

			Command<DocumentArguments, SelectionReading>(
				id: SampleCommandIds.OpenLink,
				caption: "Open _link",
				menu: "_Navigate",
				runAsync: _navigation.OpenLinkAsync,
				description: "Opens the target of the link that holds the caret of a document in a tab, and answers the selection where the caret is now, which is in the tab of the target. A Ctrl+click on a link does the same. A caret outside a link, a link with no target the language resolves, and a document with no link provider are unavailable."
			),

			Command<DocumentArguments, HierarchyReading>(
				id: SampleCommandIds.IncomingCalls,
				caption: "Show _incoming calls",
				menu: "_Navigate",
				runAsync: arguments => _navigation.ShowCallHierarchyAsync(arguments, HierarchyDirection.IncomingCalls),
				description: "Opens the call hierarchy of the function at the caret of a document in the hierarchy panel, with the functions that call it listed below it, and answers the rows of the panel. Toggle a row with navigate.toggleHierarchyRow to list the callers of that function, one level per request. A caret outside a function, and a document with no call hierarchy, are unavailable."
			),

			Command<DocumentArguments, HierarchyReading>(
				id: SampleCommandIds.OutgoingCalls,
				caption: "Show _outgoing calls",
				menu: "_Navigate",
				runAsync: arguments => _navigation.ShowCallHierarchyAsync(arguments, HierarchyDirection.OutgoingCalls),
				description: "Opens the call hierarchy of the function at the caret of a document in the hierarchy panel, with the functions it calls listed below it, and answers the rows of the panel. Toggle a row with navigate.toggleHierarchyRow to list the calls of that function, one level per request. A caret outside a function, and a document with no call hierarchy, are unavailable."
			),

			Command<DocumentArguments, SelectionReading>(
				id: SampleCommandIds.NextProblem,
				caption: "Next _problem",
				menu: "_Navigate",
				runAsync: arguments => Task.FromResult(_navigation.GoToNextProblem(arguments)),
				description: "Selects the first problem after the caret in a document, wrapping to the first one, and answers the selection. A document with no problems is unavailable. Read the problems themselves with diagnostics.read.",
				beginsGroup: true
			),

			Command<DocumentArguments, OpenedFile>(
				id: SampleCommandIds.Split,
				caption: "_Split editor",
				menu: "_View",
				runAsync: _tabs.SplitTabAsync,
				description: "Opens a document in a second editor in a new group to the right of the group that shows it, and answers the new tab. Both show one document, so an edit in either one appears in both.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, OpenedFile>(
				id: SampleCommandIds.SplitDown,
				caption: "Split editor _down",
				menu: "_View",
				runAsync: _tabs.SplitTabDownAsync,
				description: "Opens a document in a second editor in a new group below the group that shows it, and answers the new tab. Both show one document, so an edit in either one appears in both.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<OpenedFile>(
				id: SampleCommandIds.NextRecentTab,
				caption: "_Next recent tab",
				menu: "_View",
				runAsync: () => _tabs.ShowRecentTabAsync(1),
				description: "Shows the tab that the active group showed before the tab it shows now, as Ctrl+Tab does, and answers it. Run it again to go back, because the tabs keep the order they were shown in. A group with fewer than two tabs is unavailable.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<OpenedFile>(
				id: SampleCommandIds.PreviousRecentTab,
				caption: "Pre_vious recent tab",
				menu: "_View",
				runAsync: () => _tabs.ShowRecentTabAsync(-1),
				description: "Shows the tab that the active group showed least recently, as Ctrl+Shift+Tab does, and answers it. A group with fewer than two tabs is unavailable.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, OpenedFile>(
				id: SampleCommandIds.Preview,
				caption: "Open _preview",
				menu: "_View",
				runAsync: _tabs.OpenPreviewTabAsync,
				description: "Opens the rendered Markdown of a document in a preview that follows each edit, and answers the new tab. Only a Markdown document has a preview; any other is unavailable.",
				runsAnywhere: true,
				getUnavailableReason: _tabs.FindNoDocumentReason
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleTheme,
					caption: "Toggle _theme",
					menu: "_View",
					run: _tabs.ToggleTheme,
					beginsGroup: true,
					runsAnywhere: true,
					description: "Switches the editors and the previews between the light and the dark theme."
				),

				() => _tabs.Theme.IsDark
			),

			Command(
				id: SampleCommandIds.ImportTheme,
				caption: "_Import Visual Studio Code theme",
				menu: "_View",
				run: _tabs.ImportThemes,
				runsAnywhere: true,
				description: "Writes two color theme files in the format of Visual Studio Code, a night theme and a day theme that includes a base file, into the themes folder of the open folder, reads them, lists them beside the Light and Dark themes and switches to the night theme. Toggle theme then steps through every theme. The editor colors, the token colors and the semantic token styles of a file apply to every editor."
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleModernLook,
					caption: "Toggle _modern editor look",
					menu: "_View",
					run: _tabs.ToggleModernLook,
					runsAnywhere: true,
					description: "Turns the parts of the modern look that the sample adds on and off for every editor: the line height, the gutter, the highlight of the current line, a smooth caret, smooth scrolling and the marks on the other occurrences of the selection. The soft selection, the thin scroll bars and the fading fold chevrons come from the style of the library and stay."
				),

				() => _tabs.ModernLookEnabled
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleInlayHints,
					caption: "Toggle inlay _hints",
					menu: "_View",
					run: _tabs.ToggleInlayHints,
					runsAnywhere: true,
					description: "Shows or hides the inlay hints that the language of a document draws between its characters, such as the names of parameters, in every editor."
				),

				() => _tabs.InlayHintsEnabled
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleInlineCompletions,
					caption: "Toggle inline _suggestions",
					menu: "_View",
					run: _tabs.ToggleInlineCompletions,
					runsAnywhere: true,
					description: "Turns the inline suggestions that the language of a document draws as faded text after the caret off or on in every editor. Tab accepts a suggestion, Ctrl+Right accepts its next word, Alt+] and Alt+[ step through the alternatives, and Escape dismisses it."
				),

				() => _tabs.InlineCompletionsEnabled
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleShowAllFiles,
					caption: "Show _all files",
					menu: "_View",
					run: ToggleShowAllFiles,
					runsAnywhere: true,
					description: "Shows the files that the sample does not own, such as a log, and the hidden entries, dimmed in the explorer, where they stay out otherwise. The file list of the quick open lists only the files that the sample owns either way."
				),

				() => _files.Visibility.ShowAllFiles
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleFuzzyFilter,
					caption: "Fuzzy _filter of the explorer",
					menu: "_View",
					run: ToggleFuzzyFilter,
					runsAnywhere: true,
					description: "Matches the text of the filter box of the explorer, which Control+F opens, as the quick open matches a name: the characters of the text appear in the name in order, and the matched characters show in bold. Off by default, which keeps the rows whose name holds the text."
				),

				() => _explorer.UsesFuzzyFilter
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleDocumentColors,
					caption: "Toggle color _swatches",
					menu: "_View",
					run: _tabs.ToggleDocumentColors,
					runsAnywhere: true,
					description: "Shows or hides the swatches that the language of a document draws in front of the text of each color, such as a quoted hexadecimal color, in every editor."
				),

				() => _tabs.DocumentColorsEnabled
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleLinkedEditing,
					caption: "Toggle linked _editing",
					menu: "_View",
					run: _tabs.ToggleLinkedEditing,
					runsAnywhere: true,
					description: "Turns on or off the linked editing of every editor: while it is on, an edit of a name is written into every other occurrence of the name that the language links to it, as it is typed, and a click or a key that moves the caret out of the name ends the link. Off by default."
				),

				() => _tabs.LinkedEditingEnabled
			),

			WithChecked(
				Command(
					id: SampleCommandIds.ToggleInlineValues,
					caption: "Toggle inline _values",
					menu: "_View",
					run: _tabs.ToggleInlineValues,
					runsAnywhere: true,
					description: "Turns on or off the inline values of every editor: while it is on, the editor draws the values that a stopped debugger holds at the end of the lines up to the caret line, and the values follow the caret. The sample has no debugger, so the value of a local variable is the literal it is declared with. Off by default."
				),

				() => _tabs.InlineValuesEnabled
			),

			Command(
				id: SampleCommandIds.ZoomIn,
				caption: "_Zoom in",
				menu: "_View",
				run: () => _tabs.Zoom(1),
				runsAnywhere: true,
				description: "Makes the font of every editor one step larger. Ctrl and the mouse wheel over an editor do the same, and a trackpad adds its small steps up to whole ones."
			),

			Command(
				id: SampleCommandIds.ZoomOut,
				caption: "Zoom _out",
				menu: "_View",
				run: () => _tabs.Zoom(-1),
				runsAnywhere: true,
				description: "Makes the font of every editor one step smaller. Ctrl and the mouse wheel over an editor do the same."
			),

			Command(
				id: SampleCommandIds.ResetZoom,
				caption: "_Reset zoom",
				menu: "_View",
				run: _tabs.ResetZoom,
				runsAnywhere: true,
				description: "Gives every editor the font size of the settings again."
			),

			Command(
				id: SampleCommandIds.CommandPalette,
				caption: "Command _palette...",
				menu: "_View",
				run: () => QuickPick.OpenCommands(),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.KeyBindings,
				caption: "_Key bindings...",
				menu: "_View",
				run: () => RequestDialog(SampleDialogKind.KeyBindings),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.ColorPicker,
				caption: "_Color picker...",
				menu: "_View",
				run: () => RequestDialog(SampleDialogKind.ColorPicker),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

#if !AVALONIA
			Command(
				id: SampleCommandIds.NumericUpDown,
				caption: "_Numeric field...",
				menu: "_View",
				run: () => RequestDialog(SampleDialogKind.NumericUpDown),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

#endif // !AVALONIA
			Command(
				id: SampleCommandIds.MessageBoxInWindow,
				caption: "Message box in a _window",
				menu: "_View",
				run: () => RequestDialog(SampleDialogKind.MessageBoxInWindow),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.MessageBoxAsOverlay,
				caption: "Message box as an _overlay",
				menu: "_View",
				run: () => RequestDialog(SampleDialogKind.MessageBoxAsOverlay),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.MessageBoxWithPrompt,
				caption: "Message box with a _prompt",
				menu: "_View",
				run: () => RequestDialog(SampleDialogKind.MessageBoxWithPrompt),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.MessageBoxWithForm,
				caption: "Message box with a _form in an overlay",
				menu: "_View",
				run: () => RequestDialog(SampleDialogKind.MessageBoxWithForm),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.StartLuaServer,
				caption: "Start the _Lua language server...",
				menu: "_Language",
				run: () => RequestDialog(SampleDialogKind.LuaServer),
				kind: CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.UseInProcessLua,
				caption: "Use the _in-process Lua providers",
				menu: "_Language",
				runAsync: () => _servers.UseLuaServerAsync(null),
				runsAnywhere: true,
				description: "Answers the Lua documents from the in-process providers instead of a Lua language server.",
				getUnavailableReason: () => _servers.UsesLuaServer ? null : "The in-process providers answer the Lua files already"
			),

			Command(
				id: SampleCommandIds.StartRoslynServer,
				caption: "Start the _Roslyn language server...",
				menu: "_Language",
				run: () => RequestDialog(SampleDialogKind.RoslynServer, SampleServerOptions.FindInstalledRoslynServer()),
				kind: CommandKind.Interactive,
				beginsGroup: true,
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.StopRoslynServer,
				caption: "St_op the Roslyn language server",
				menu: "_Language",
				runAsync: () => _servers.UseRoslynServerAsync(null),
				runsAnywhere: true,
				description: "Stops the Roslyn language server, so the C# and Visual Basic documents have the providers that need no server.",
				getUnavailableReason: () => _servers.UsesRoslynServer ? null : "No Roslyn language server runs"
			),

			WithDescriptor(
				Command(
					id: SampleCommandIds.Run,
					caption: "_Run command",
					menu: "_Run",
					runAsync: () => _outputLog.RunAsync(_tabs.Settings.RunCommand, _files.RootFolderPath),
					runsAnywhere: true
				),

				descriptor => descriptor.WithSingleRun()
			),

			WithDescriptor(
				Command(
					id: SampleCommandIds.TaskCheck,
					caption: "_Check the Lua files",
					menu: "_Run",
					runAsync: () => _tasks.RunAsync(_tasks.Check),
					beginsGroup: true,
					runsAnywhere: true,
					description: "Runs the check task: a compiler-like tool reads the Lua files of the folder, and each error and warning it prints, as file(line,column): severity CODE: message, becomes a problem in the Problems tab."
				),

				descriptor => descriptor.WithSingleRun()
			),

			WithDescriptor(
				Command(
					id: SampleCommandIds.TaskLint,
					caption: "_Lint the Lua files",
					menu: "_Run",
					runAsync: () => _tasks.RunAsync(_tasks.Lint),
					runsAnywhere: true,
					description: "Runs the lint task: a style checker prints each Lua file with findings once and then an indented line for each finding, which becomes a problem in the Problems tab."
				),

				descriptor => descriptor.WithSingleRun()
			),

			WithDescriptor(
				Command(
					id: SampleCommandIds.TaskCheckFile,
					caption: "Check the active _file",
					menu: "_Run",
					runAsync: () => _tasks.RunAsync(_tasks.CheckFile),
					runsAnywhere: true,
					description: "Runs the check task on the file of the active tab, which the variable ${file} names, and refuses to run while no file is open."
				),

				descriptor => descriptor.WithSingleRun()
			),

			Command(
				id: SampleCommandIds.TaskWatch,
				caption: "Start the watch _task",
				menu: "_Run",
				run: _tasks.StartWatch,
				runsAnywhere: true,
				description: "Starts the watch task, which checks the Lua files again each time one changes and replaces the problems of its earlier pass.",
				getUnavailableReason: () => _tasks.IsWatching ? "The watch task is already running" : null
			),

			Command(
				id: SampleCommandIds.TaskStopWatch,
				caption: "Stop the watch tas_k",
				menu: "_Run",
				runAsync: _tasks.StopWatchAsync,
				runsAnywhere: true,
				description: "Stops the watch task and its tool; the problems of its last complete pass stay in the Problems tab.",
				getUnavailableReason: () => _tasks.IsWatching ? null : "The watch task is not running"
			),

			WithDescriptor(
				ToSampleCommand(
					created: CommandDescriptor.CreateWithoutResult(
						id: SampleCommandIds.ShowProgress,
						kind: CommandKind.Action,
						handlerAsync: ReportProgressAsync
					),

					caption: "Show pro_gress",
					menu: "_Run",
					beginsGroup: false,
					runsAnywhere: true,
					description: "Reports its progress for a few seconds as an operation of the tracker, and the taskbar button of the window shows the fraction done on Windows. It can be canceled.",
					getUnavailableReason: null
				),

				descriptor => descriptor.WithSingleRun()
			),

			Command(
				id: SampleCommandIds.StreamAnswer,
				caption: "Stream a scripted ans_wer",
				menu: "_Run",
				run: _chat.Start,
				beginsGroup: true,
				runsAnywhere: true,
				description: "Streams a scripted answer into the chat panel: Markdown that grows chunk by chunk, a code block and a tool call that waits for approval. No model is called."
			),

			Command(
				id: SampleCommandIds.StartAgentBridge,
				caption: "Start the _agent bridge",
				menu: "_Run",
				run: () => _agentBridge.Start(Runner),
				runsAnywhere: true
			),

			Command(
				id: SampleCommandIds.StopAgentBridge,
				caption: "Sto_p the agent bridge",
				menu: "_Run",
				runAsync: _agentBridge.StopAsync,
				runsAnywhere: true,
				getUnavailableReason: () => _agentBridge.IsRunning ? null : "The agent bridge is not running"
			),

			Command(
				id: SampleCommandIds.ShowAgentSetup,
				caption: "Show the agent s_etup",
				menu: "_Run",
				run: ShowAgentSetup,
				runsAnywhere: true,
				description: "Writes the command line and the configuration entry that each common agent needs to reach the running agent bridge to the Output tab."
			),
		];
#pragma warning restore IDE0200
	}

	private void ShowAgentSetup()
	{
		if (_agentBridge.DescribeSetup() is not { } setup)
		{
			_statusBar.Report("Start the agent bridge first, so the setup names the bridge that runs");
			return;
		}

		_outputLog.Append(setup, reveal: true);
		_statusBar.Report("The agent setup is in the Output tab");
	}

	private void RequestDialog(SampleDialogKind dialog, string? path = null) =>
		DialogRequested?.Invoke(this, new DialogRequestedEventArgs(dialog, path));
}
