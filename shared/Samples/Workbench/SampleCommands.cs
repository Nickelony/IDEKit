using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>Lists the commands of the window, with the runner, the key bindings and the palette that run them.</summary>
/// <remarks>
/// One catalog and one runner serve the keys, the menus, the palette and the dialogs. The runner starts every handler on the UI thread and
/// raises <see cref="CommandRunner.Ran"/> there, so the output panel is written from the thread it belongs to.
/// </remarks>
internal sealed partial class SampleCommands : IDisposable
{
	private static readonly string[] s_contextMenuCommandIds =
	[
		SampleCommandIds.GoToDefinition,
		SampleCommandIds.FindReferences,
		SampleCommandIds.Rename,
		SampleCommandIds.CodeActions,
		SampleCommandIds.ToggleComment,
		SampleCommandIds.Format,
		SampleCommandIds.Split,
		SampleCommandIds.Preview,
	];

	private readonly SampleFiles _files;
	private readonly ILogger _logger;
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
		SampleQueries queries
	)
	{
		_files = files;
		_logger = logger;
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

		CommandDescriptor openFile = CreateOpenFileCommand();
		MenuCommands = CreateMenuCommands(openFile);

		Catalog = new CommandCatalog(
			[.. MenuCommands.Select(command => command.Descriptor), openFile, CreateRenameToCommand(), .. edits.CreateCommands(), .. queries.CreateCommands()]
		);

		Runner = new CommandRunner(Catalog, new CommandRunnerOptions { Dispatcher = dispatcher });
		Runner.Ran += (_, e) => HandleCommandRan(e);

		KeyBindings = CreateKeyBindings(files);
		ThrowForUnknownCommands();

		// No window listens yet, so the notice waits in the status bar.
		if (KeyBindings.RejectionNotice is { } rejection)
			statusBar.Report(rejection);

		QuickPick = new SampleQuickPick(files, tabs, servers, Runner, KeyBindings, OpenFromExplorerAsync, dispatcher, logger);
	}

	/// <summary>Raised when a command needs a child window, which only the window can open.</summary>
	internal event EventHandler<DialogRequestedEventArgs>? DialogRequested;

	/// <summary>The commands that the menus list, in menu order.</summary>
	internal IReadOnlyList<SampleCommand> MenuCommands { get; }

	/// <summary>Every command of the sample: the ones the menus list, and the ones that take arguments.</summary>
	internal CommandCatalog Catalog { get; }

	/// <summary>Runs the commands of <see cref="Catalog"/> for a key, a menu item, the palette and a window.</summary>
	internal CommandRunner Runner { get; }

	/// <summary>The commands of the editor's context menu, in menu order, after its clipboard commands.</summary>
	internal IReadOnlyList<SampleCommand> ContextMenuCommands =>
		[.. s_contextMenuCommandIds.Select(id => MenuCommands.First(command => command.Id == id))];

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

	/// <summary>The key bindings that run the commands.</summary>
	internal SampleKeyBindings KeyBindings { get; }

	/// <summary>The command palette, which lists the commands with their shortcuts and runs the one the user picks.</summary>
	internal SampleQuickPick QuickPick { get; }

	/// <summary>Starts a command and returns, as a key press or a menu click does; <see cref="CommandRunner.Ran"/> reports how it ended.</summary>
	/// <param name="commandId">The identifier of a command in <see cref="SampleCommandIds"/>.</param>
	internal void RunCommand(string commandId) => Runner.Start(new CommandRunRequest(commandId));

	/// <summary>The title of a command as the palette and the key bindings window list it, or its identifier when the catalog lacks the command.</summary>
	internal string GetTitle(string commandId) => Catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor) ? descriptor.Title ?? commandId : commandId;

	/// <summary>Shows a file in a tab as the explorer does, and reports a failure in the status line with the failure code of the store.</summary>
	/// <param name="path">The file to show.</param>
	internal Task OpenFromExplorerAsync(string path) => Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.OpenFile, new OpenFileArguments(path)));

	/// <summary>Runs the command that renames the symbol at the caret, which the rename window does once it has collected the new name.</summary>
	internal Task RenameSymbolAsync(string newName) => Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.RenameTo, new RenameToArguments(newName)));

	public void Dispose() => QuickPick.Dispose();

	private static string PlainText(string menuText) => menuText.Replace("_", string.Empty, StringComparison.Ordinal);

	// A keybindings.json that the store cannot read or that the service rejects, such as one of another schema version or with two commands on one
	// chord, leaves the catalog defaults in force. The store then refuses every save, so the file stays as the user wrote it.
	private SampleKeyBindings CreateKeyBindings(SampleFiles files)
	{
		var overridesStore = new JsonKeyBindingOverrideStore(files.KeyBindingsPath);

		try
		{
			return CreateKeyBindings(overridesStore);
		}
		catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException or ArgumentException)
		{
			LogKeyBindingsRejected(_logger, exception, files.KeyBindingsPath);
			overridesStore.Reject(exception.Message);

			return CreateKeyBindings(overridesStore);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The key bindings in {Path} were rejected, so the default key bindings apply.")]
	private static partial void LogKeyBindingsRejected(ILogger logger, Exception exception, string path);

	private SampleKeyBindings CreateKeyBindings(JsonKeyBindingOverrideStore overridesStore) =>
		new(
			overridesStore,
			isEditorFocused: () => _tabs.ActivePane?.Editor.TextArea.IsKeyboardFocusWithin == true,
			runsAnywhere: commandId => MenuCommands.Any(command => command.Id == commandId && command.RunsAnywhere),
			canRun: Runner.CanRun,
			run: RunCommand
		);

	// Every run ends here, whichever surface started it: a key, a menu item, the palette or a window. The output panel is the log of the runs,
	// and the status line carries the reason of a run that did not complete, so the menu and the palette need no error handling of their own.
	private void HandleCommandRan(RanEventArgs e)
	{
		CommandRunResult result = e.Result;

		_outputLog.Append(result.Message is null ? $"{e.Request} -> {result.Outcome}" : $"{e.Request} -> {result.Outcome}: {result.Message}", reveal: false);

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
					string path = Path.GetFullPath(arguments.Path, _files.Root);

					if (!File.Exists(path))
						throw new CommandUnavailableException($"{Path.GetFileName(path)} does not exist.");

					SamplePane pane = await _tabs.OpenAsync(path);

					return new OpenedFile(pane.FilePath, pane.Title);
				}
			)
			.WithTitle("Open file")
			.WithCategory("File")
			.WithDescription(
				"Shows a file in a tab and makes it the active document. Call it to read or edit a file that is not open yet. The path is absolute or relative to "
					+ "the open folder, and a file that does not exist is unavailable."
			);
	}

	// The command that the rename window runs once it has collected the new name. The command that opens the window is Interactive, and this
	// one is an Action that a script or a replay can run, because a command never opens a window itself.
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

	private SampleCommand Command(
		string id,
		string caption,
		string menu,
		Func<Task> run,
		CommandKind kind = CommandKind.Action,
		bool beginsGroup = false,
		bool runsAnywhere = false,
		string? description = null,
		Func<string?>? availability = null
	)
	{
		CommandDescriptor created = CommandDescriptor.CreateWithoutResult(id, kind, (_, _) => run());

		return ToSampleCommand(created, caption, menu, beginsGroup, runsAnywhere, description, availability);
	}

	// A command that takes a document as an argument and answers with data, so a caller with no window reads what it did. A key, a menu item
	// and the palette run it with no arguments, which act on the active document.
	private SampleCommand Command<TArguments, TAnswer>(
		string id,
		string caption,
		string menu,
		Func<TArguments, Task<TAnswer>> run,
		string description,
		bool beginsGroup = false,
		bool runsAnywhere = false,
		Func<string?>? availability = null
	)
	{
		CommandDescriptor created = CommandDescriptor.Create<TArguments, TAnswer>(id, CommandKind.Action, (arguments, _, _) => run(arguments));

		return ToSampleCommand(created, caption, menu, beginsGroup, runsAnywhere, description, availability);
	}

	private SampleCommand ToSampleCommand(
		CommandDescriptor created,
		string caption,
		string menu,
		bool beginsGroup,
		bool runsAnywhere,
		string? description,
		Func<string?>? availability
	)
	{
		// The title and the category are the caption and the menu without the mark of the access key.
		CommandDescriptor descriptor = created.WithTitle(PlainText(caption)).WithCategory(PlainText(menu));

		if (description is not null)
			descriptor = descriptor.WithDescription(description);

		// A command that acts on the window applies at any time. One that acts on the editor needs a tab, and the keys, the menus and the palette ask.
		Func<string?>? check = availability ?? (runsAnywhere ? null : _tabs.FindNoDocumentReason);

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
		Func<string?>? availability = null
	)
	{
		return Command(
			id,
			caption,
			menu,

			() =>
			{
				run();
				return Task.CompletedTask;
			},

			kind,
			beginsGroup,
			runsAnywhere,
			description,
			availability
		);
	}

	// A command that opens a window or a popup waits for a person, so it is Interactive. Every other command is an Action. Each reads the
	// active pane when it runs, so it acts on the editor that has the focus.
	private List<SampleCommand> CreateMenuCommands(CommandDescriptor openFile)
	{
#pragma warning disable IDE0200
		return
		[
			Command(
				SampleCommandIds.NewFile,
				"_New file...",
				"_File",
				() => RequestDialog(SampleDialogKind.NewFile, _entries.ActiveFolder()),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				SampleCommandIds.NewFolder,
				"New f_older...",
				"_File",
				() => RequestDialog(SampleDialogKind.NewFolder, _entries.ActiveFolder()),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			// The menu runs a preset of the open command, which gives the command its argument.
			new SampleCommand(
				CommandDescriptor
					.Preset(SampleCommandIds.OpenSettings, openFile, new OpenFileArguments(_files.SettingsPath))
					.WithTitle("Open settings")
					.WithCategory("File"),
				"Open s_ettings",
				"_File",
				RunsAnywhere: true
			),

			new SampleCommand(_operations.CreateSaveCommand(), "_Save", "_File", BeginsGroup: true, RunsAnywhere: true),
			new SampleCommand(_operations.CreateSaveAllCommand(), "Save _all", "_File", RunsAnywhere: true),
			Command<DocumentArguments, ChangedDocument>(
				SampleCommandIds.Revert,
				"_Revert",
				"_File",
				_operations.RevertDocumentAsync,
				description: "Drops the unsaved changes of a document, in every tab that shows it, and keeps what is on disk. Answers the document after the revert. Prefer edit.undo to step back one change.",
				runsAnywhere: true,
				availability: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, ClosedFile>(
				SampleCommandIds.CloseTab,
				"_Close tab",
				"_File",
				_operations.CloseTabAsync,
				description: "Closes the tab of a document and answers the tab it closed. When no other tab shows the document and it has unsaved changes, the window asks the person what to do with them, so save with file.save first. A tab that stays open is unavailable, with the reason.",
				beginsGroup: true,
				runsAnywhere: true,
				availability: _tabs.FindNoDocumentReason
			),

			Command(
				SampleCommandIds.Complete,
				"_Complete word",
				"_Edit",
				() => _tabs.RequirePane().Session.Language.Completion?.RequestAsync() ?? Task.CompletedTask,
				CommandKind.Interactive
			),

			Command(SampleCommandIds.CodeActions, "_Quick fix", "_Edit", _edits.QuickFixAsync, CommandKind.Interactive),

			Command<DocumentArguments, ChangedDocument>(
				SampleCommandIds.ToggleComment,
				"Toggle line _comment",
				"_Edit",
				_edits.ToggleCommentAsync,
				description: "Comments or uncomments the line at the caret, or the selected lines, of a document with the line comment of its language, and answers the document after the change. Only Lua, C# and Visual Basic documents have one.",
				beginsGroup: true,
				availability: () => _tabs.ActivePane is { } pane ? SampleEdits.FindLineCommentsReason(pane) : SampleTabs.NoDocumentReason
			),

			Command<DocumentArguments, ChangedDocument>(
				SampleCommandIds.TrimWhitespace,
				"_Trim trailing whitespace",
				"_Edit",
				_edits.TrimWhitespaceAsync,
				description: "Removes the trailing whitespace of every line of a document as one undo step, and answers the document after the change. Prefer it to edit.replaceText for whitespace-only cleanup."
			),

			Command<DocumentArguments, ChangedDocument>(
				SampleCommandIds.Format,
				"_Format document",
				"_Edit",
				_edits.FormatDocumentAsync,
				description: "Formats a document with the formatting provider of its language, and answers the document after the change. A language with no provider has its trailing whitespace trimmed instead. A formatting that applied no edit because the document changed meanwhile, or because the edits conflict, is unavailable."
			),

			Command<DocumentArguments, ChangedDocument>(
				SampleCommandIds.ConvertIndentationToSpaces,
				"Convert indentation to s_paces",
				"_Edit",

				arguments =>
					_edits.ChangeIndentationAsync(
						arguments,
						editing => editing.ConvertIndentationToSpaces(),
						"Converted the indentation to spaces",
						"No line is indented with a tab; the editor now inserts spaces"
					),

				description: "Replaces the tab indentation of a document with spaces, makes the editor insert spaces from then on, and answers the document after the change. Prefer it to edit.replaceText for a change that touches every indented line.",
				beginsGroup: true
			),

			Command<DocumentArguments, ChangedDocument>(
				SampleCommandIds.ConvertIndentationToTabs,
				"Convert indentation to t_abs",
				"_Edit",

				arguments =>
					_edits.ChangeIndentationAsync(
						arguments,
						editing => editing.ConvertIndentationToTabs(),
						"Converted the indentation to tabs",
						"No indentation fills a tab stop; the editor now inserts tabs"
					),

				description: "Replaces the space indentation of a document that fills whole tab stops with tabs, makes the editor insert tabs from then on, and answers the document after the change."
			),

			Command<DocumentArguments, ChangedDocument>(
				SampleCommandIds.ReindentSpaces,
				"Re_indent spaces to the indent size",
				"_Edit",

				arguments =>
					_edits.ChangeIndentationAsync(
						arguments,
						editing => editing.ReindentSpaces(),
						"Resized the space indentation to the indent size",
						"The text shows no space indentation of another size"
					),

				description: "Resizes the space indentation of a document to the indent size of the editor, for text that is indented with another number of spaces, and answers the document after the change."
			),

			Command(
				SampleCommandIds.Rename,
				"_Rename symbol...",
				"_Edit",
				() => RequestDialog(SampleDialogKind.Rename),
				CommandKind.Interactive,
				beginsGroup: true
			),

			Command(
				SampleCommandIds.ToggleBookmark,
				"Toggle _bookmark",
				"_Edit",

				() =>
				{
					SamplePane pane = _tabs.RequirePane();

					pane.Session.LineStatus.ToggleBookmark(pane.Editor.CaretOffset);
				},

				description: "Adds or removes a bookmark on the caret line of the active document. A bookmark is a marker in the margin and changes no text."
			),

			Command(
				SampleCommandIds.FindAndReplace,
				"_Find and replace...",
				"_Search",
				() => RequestDialog(SampleDialogKind.FindAndReplace),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			Command<FindArguments, SelectionReading>(
				SampleCommandIds.FindNext,
				"Find _next",
				"_Search",
				arguments => Task.FromResult(_find.FindNext(arguments)),
				description: "Selects the next match of a search in a document, wrapping to the start of the text, and answers the selection. Pass search, or omit it to use the text and the options of the find and replace window. A search with no match is unavailable.",
				beginsGroup: true
			),

			Command<FindArguments, SelectionReading>(
				SampleCommandIds.FindPrevious,
				"Find _previous",
				"_Search",
				arguments => Task.FromResult(_find.FindPrevious(arguments)),
				description: "Selects the previous match of a search in a document, wrapping to the end of the text, and answers the selection. Pass search, or omit it to use the text and the options of the find and replace window. A search with no match is unavailable."
			),

			Command<FindAllArguments, LocationsReading>(
				SampleCommandIds.FindAll,
				"Find _all",
				"_Search",
				arguments => Task.FromResult(_find.FindAll(arguments)),
				description: "Lists every match of a search in a document in the search results panel of the window, and answers the matches with their positions and lines. Pass search, or omit it to use the text and the options of the find and replace window. Offsets are zero-based UTF-16 code units."
			),

			Command<FindInFilesArguments, LocationsReading>(
				SampleCommandIds.FindInFiles,
				"Find in f_iles",
				"_Search",
				arguments => Task.FromResult(_find.FindInFiles(arguments)),
				description: "Lists every match of a search in every file of the open folder in the search results panel of the window, and answers the matches with their files, positions and lines. Pass search, or omit it to use the text and the options of the find and replace window. Offsets are zero-based UTF-16 code units.",
				runsAnywhere: true
			),

			Command<ReplaceAllArguments, ReplacedText>(
				SampleCommandIds.ReplaceAll,
				"_Replace all",
				"_Search",
				_find.ReplaceAllAsync,
				description: "Replaces every match of a search in a document with the replacement text as one undo step, leaves the file unsaved, and answers how many matches it replaced and the document after the change. Pass search and replacementText, or omit them to use the find and replace window. Prefer edit.replaceText for one known edit."
			),

			Command(
				SampleCommandIds.QuickOpen,
				"Go to _file...",
				"_Navigate",
				() => QuickPick.OpenFiles(),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(SampleCommandIds.GoToLine, "Go to _line...", "_Navigate", () => QuickPick.OpenGoToLine(), CommandKind.Interactive),
			Command(SampleCommandIds.GoToSymbol, "Go to _symbol in editor...", "_Navigate", () => QuickPick.OpenSymbols(), CommandKind.Interactive),

			Command(
				SampleCommandIds.GoToWorkspaceSymbol,
				"Go to symbol in _workspace...",
				"_Navigate",
				() => QuickPick.OpenWorkspaceSymbols(),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			Command<DocumentArguments, SelectionReading>(
				SampleCommandIds.GoToDefinition,
				"Go to _definition",
				"_Navigate",
				_navigation.GoToDefinitionAsync,
				description: "Moves the caret of a document to the definition of the symbol at the caret, when the language provider finds one, and answers the selection where the caret is now, which can be in another document. A symbol with no definition is unavailable.",
				beginsGroup: true
			),

			Command<FindReferencesArguments, LocationsReading>(
				SampleCommandIds.FindReferences,
				"Find all _references",
				"_Navigate",
				_navigation.FindReferencesAsync,
				description: "Lists the references of the symbol at the caret of a document in the references panel of the window, and answers them with their files, positions and lines. Offsets are zero-based UTF-16 code units."
			),

			Command<DocumentArguments, SelectionReading>(
				SampleCommandIds.NextProblem,
				"Next _problem",
				"_Navigate",
				arguments => Task.FromResult(_navigation.GoToNextProblem(arguments)),
				description: "Selects the first problem after the caret in a document, wrapping to the first one, and answers the selection. A document with no problems is unavailable. Read the problems themselves with diagnostics.read.",
				beginsGroup: true
			),

			Command<DocumentArguments, OpenedFile>(
				SampleCommandIds.Split,
				"_Split editor",
				"_View",
				_tabs.SplitTabAsync,
				description: "Opens a document in a second editor beside the first, and answers the new tab. Both show one document, so an edit in either one appears in both.",
				runsAnywhere: true,
				availability: _tabs.FindNoDocumentReason
			),

			Command<DocumentArguments, OpenedFile>(
				SampleCommandIds.Preview,
				"Open _preview",
				"_View",
				_tabs.OpenPreviewTabAsync,
				description: "Opens the rendered Markdown of a document in a preview that follows each edit, and answers the new tab. Only a Markdown document has a preview; any other is unavailable.",
				runsAnywhere: true,
				availability: _tabs.FindNoDocumentReason
			),

			Command(
				SampleCommandIds.ToggleTheme,
				"Toggle _theme",
				"_View",
				_tabs.ToggleTheme,
				beginsGroup: true,
				runsAnywhere: true,
				description: "Switches the editors and the previews between the light and the dark theme."
			),

			Command(
				SampleCommandIds.CommandPalette,
				"Command _palette...",
				"_View",
				() => QuickPick.OpenCommands(),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				SampleCommandIds.KeyBindings,
				"_Key bindings...",
				"_View",
				() => RequestDialog(SampleDialogKind.KeyBindings),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				SampleCommandIds.StartLuaServer,
				"Start the _Lua language server...",
				"_Language",
				() => RequestDialog(SampleDialogKind.LuaServer),
				CommandKind.Interactive,
				runsAnywhere: true
			),

			Command(
				SampleCommandIds.UseInProcessLua,
				"Use the _in-process Lua providers",
				"_Language",
				() => _servers.UseLuaServerAsync(null),
				runsAnywhere: true,
				description: "Answers the Lua documents from the in-process providers instead of a Lua language server."
			),

			Command(
				SampleCommandIds.StartRoslynServer,
				"Start the _Roslyn language server...",
				"_Language",
				() => RequestDialog(SampleDialogKind.RoslynServer, SampleServerOptions.FindInstalledRoslynServer()),
				CommandKind.Interactive,
				beginsGroup: true,
				runsAnywhere: true
			),

			Command(
				SampleCommandIds.StopRoslynServer,
				"St_op the Roslyn language server",
				"_Language",
				() => _servers.UseRoslynServerAsync(null),
				runsAnywhere: true,
				description: "Stops the Roslyn language server, so the C# and Visual Basic documents have highlighting only."
			),

			Command(
				SampleCommandIds.Run,
				"_Run command",
				"_Run",
				() => _outputLog.RunAsync(_tabs.Settings.RunCommand, _files.Root),
				runsAnywhere: true
			),

			Command(
				SampleCommandIds.StartAgentBridge,
				"Start the _agent bridge",
				"_Run",
				() => _agentBridge.Start(Runner),
				beginsGroup: true,
				runsAnywhere: true
			),

			Command(SampleCommandIds.StopAgentBridge, "Sto_p the agent bridge", "_Run", _agentBridge.StopAsync, runsAnywhere: true),
		];
#pragma warning restore IDE0200
	}

	private void RequestDialog(SampleDialogKind dialog, string? path = null) =>
		DialogRequested?.Invoke(this, new DialogRequestedEventArgs(dialog, path));
}
