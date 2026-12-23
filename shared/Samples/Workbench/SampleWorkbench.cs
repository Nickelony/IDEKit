using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.Documents.Views.FileOperations;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.OperationTracking;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Composes the collaborators of the sample window: the tabs, the document persister, the explorer,
/// the language servers and the commands.
/// </summary>
/// <remarks>
/// The constructor builds each collaborator over the state it needs, in an order in which every collaborator
/// is built after the ones it uses. <see cref="CreateAsync"/> then starts the language servers and the agent bridge
/// that the options name and opens the script and the settings, and <see cref="DisposeAsync"/> stops them in an order
/// that keeps a command away from a closed store. A window reads and changes the sample through the collaborators;
/// the workbench holds no feature code of its own.
/// </remarks>
internal sealed class SampleWorkbench : IAsyncDisposable
{
	private readonly SampleDocuments _documents;
	private readonly SampleProjectDiagnostics _projectDiagnostics;

	private bool _isDisposed;

	private SampleWorkbench(
		SampleFiles files,
		SampleStatusBar statusBar,
		SampleOutputLog outputLog,
		ILogger logger,
		SampleDocuments documents,
		UiDispatcher dispatcher,
		SampleSettings settings
	)
	{
		Files = files;
		Dispatcher = dispatcher;

		_documents = documents;

		StatusBar = statusBar;
		OutputLog = outputLog;
		Logger = logger;

		Panels = new SamplePanels(files.RootFolderPath);

		var panes = new SamplePaneSet();
		var bookmarks = new BookmarkWorkspaceStore(files.State);
		var editApplier = new SampleEditApplier(documents, StatusBar);

		EditApplier = editApplier;

		_projectDiagnostics = new SampleProjectDiagnostics(
			rootFolderPath: files.RootFolderPath,
			captureEditorTexts: panes.CaptureEditorTexts,
			dispatcher,
			logger
		);

		Servers = new SampleServerSet(
			files,
			logger,
			dispatcher,
			documents,
			panes,
			projectDiagnostics: _projectDiagnostics,
			StatusBar,
			editApplier,
			OutputLog
		);

		Tabs = new SampleTabs(
			panes,
			rootFolderPath: files.RootFolderPath,
			settings,
			logger,
			bookmarkStore: bookmarks,
			documents,
			dispatcher,
			StatusBar,
			Panels,
			projectDiagnostics: _projectDiagnostics,
			Servers,
			editApplier
		);

		Queries = new SampleQueries(Tabs, documents);

		var edits = new SampleEdits(Tabs, documents, StatusBar, Queries);

		Persister = new SampleDocumentPersister(Tabs, documents, StatusBar, settingsPath: files.SettingsPath);
		Format = new SampleDocumentFormat(Tabs, documents, StatusBar, operations: Persister);
		DragHub = new DragHub();

		// A refused undo in a document names the explorer when a step there lies in the way.
		UndoHistory explorerHistory = documents.Undo.UndoTracker.CreateHistory(SampleExplorer.HistoryKey);
		explorerHistory.DisplayName = "Explorer";

		var explorerHooks = new SampleExplorerHooks(dispatcher, Tabs, documents, bookmarks, StatusBar);

		Explorer = new SampleExplorer(
			rootFolderPath: files.RootFolderPath,
			visibility: files.Visibility,
			fileSystem: new DocumentWritableFileTreeFileSystem(documents.Coordinator),
			participants: [new DocumentFileOperationParticipant(documents.Coordinator, explorerHooks.Hooks)],
			trash: new SampleExplorerTrash(documents),
			history: explorerHistory,
			hub: DragHub,
			dispatcher,
			reportFault: exception => StatusBar.Report($"Failed: {exception.Message}")
		);

		Assets = new SampleAssetBins(DragHub, StatusBar.Report, reportFault: exception => StatusBar.Report($"Failed: {exception.Message}"));
		DragLists = new SampleDragListSet();
		Entries = new SampleEntries(rootFolderPath: files.RootFolderPath, Explorer, Tabs, StatusBar);
		FindAndReplace = new SampleFindAndReplace(files, documents, Tabs, Panels, StatusBar, edits, Queries);
		TabsPersister = new SampleTabsPersister(files, Tabs, StatusBar);
		Drafts = new SampleDrafts(draftsFolderPath: files.DraftsFolderPath, documents, Tabs, StatusBar, dispatcher);
		Autosave = new SampleAutosave(documents, Tabs, settings, StatusBar, dispatcher);
		Navigation = new SampleNavigation(Tabs, documents, Panels, StatusBar, Queries);
		OutputLinks = new SampleOutputLinks(rootFolderPath: files.RootFolderPath, Tabs, StatusBar);
		Reviews = new SampleReviews(Tabs, documents, StatusBar);
		Chat = new SampleChat(Tabs, Reviews, StatusBar);
		EditorContext = new SampleEditorContext(Tabs, documents, Servers, Reviews, rootFolderPath: files.RootFolderPath, dispatcher);
		AgentBridge = new SampleAgentBridge(logger, StatusBar);
		Tasks = new SampleTasks(files, Tabs, Panels, OutputLog, StatusBar, dispatcher);

		Commands = new SampleCommands(
			files,
			logger,
			dispatcher,
			StatusBar,
			OutputLog,
			Tabs,
			operations: Persister,
			edits,
			find: FindAndReplace,
			Navigation,
			Servers,
			Entries,
			AgentBridge,
			Queries,
			Reviews,
			EditorContext,
			Chat,
			documents,
			Tasks,
			Explorer
		);

		Tabs.CommandRunner = Commands.RunCommand;

		Servers.WorkspaceDiagnosticsChanged += (_, _) =>
			Panels.ShowWorkspaceProblems(
				Servers.WorkspaceDiagnostics,
				readText: Tabs.Panes.ReadText,
				isShown: path => Tabs.Panes.Showing(path).Any()
			);

		documents.DocumentChanged += (_, _) => StatusBar.NotifyFormatChanged();
		documents.StatusChanged += (_, e) => StatusBar.Report(e.Message);

		// The gesture of an editor and the menu of the explorer start a run that no command reports, so the tracker tells what became of it.
		documents.Undo.UndoTracker.RunCompleted += (_, e) => StatusBar.Report(DescribeUndoRun(e));

		documents.FilesChanged += (_, _) =>
		{
			Explorer.Refresh();
			_projectDiagnostics.HandleProjectChanged();
		};
	}

	internal SampleFiles Files { get; }

	/// <summary>
	/// The dispatcher of the UI thread, which the windows hand to what updates them from another thread.
	/// </summary>
	internal UiDispatcher Dispatcher { get; }

	/// <summary>
	/// Tracks each command run as an operation, which the taskbar button of a window shows as progress.
	/// </summary>
	internal OperationTracker Operations => Commands.Operations;

	/// <summary>The status message and the signals that the items of the status bar may have changed.</summary>
	internal SampleStatusBar StatusBar { get; }

	/// <summary>The editor tabs and the Markdown previews, with the theme and the settings they show.</summary>
	internal SampleTabs Tabs { get; }

	/// <summary>The rows of the outline, problems, references and search results lists.</summary>
	internal SamplePanels Panels { get; }

	/// <summary>
	/// Holds the drag that starts in one list of the window for the others, so a drop can cross from the explorer
	/// to the asset bins.
	/// </summary>
	internal DragHub DragHub { get; }

	/// <summary>
	/// The undo history of each document that a tab shows, in the tracker that the explorer and the commands share.
	/// </summary>
	internal DocumentHistoryTracker Undo => _documents.Undo;

	/// <summary>The file tree of the sample folder, with the operations that change it.</summary>
	internal SampleExplorer Explorer { get; }

	/// <summary>The two lists that exchange items of different types by drag and drop.</summary>
	internal SampleAssetBins Assets { get; }

	/// <summary>The plain lists that reorder and exchange items through the drag and drop behavior.</summary>
	internal SampleDragListSet DragLists { get; }

	/// <summary>
	/// Creates, renames and deletes the files and folders of <see cref="Explorer"/> for the commands and the dialogs.
	/// </summary>
	internal SampleEntries Entries { get; }

	/// <summary>Remembers the open tabs in the state of the folder and opens them again at the next start.</summary>
	internal SampleTabsPersister TabsPersister { get; }

	/// <summary>Keeps the unsaved text of the open documents, and offers it back at the next start.</summary>
	internal SampleDrafts Drafts { get; }

	/// <summary>Saves the files with unsaved changes as the settings say.</summary>
	internal SampleAutosave Autosave { get; }

	/// <summary>Saves, reverts and closes the documents of the tabs.</summary>
	internal SampleDocumentPersister Persister { get; }

	/// <summary>The encoding, the line terminators and the indentation of the active document.</summary>
	internal SampleDocumentFormat Format { get; }

	/// <summary>Finds and replaces text with the options of the find bar.</summary>
	internal SampleFindAndReplace FindAndReplace { get; }

	/// <summary>
	/// Applies the edits of a language server and asks the user before an edit that a change annotation marks
	/// as needing confirmation.
	/// </summary>
	internal SampleEditApplier EditApplier { get; }

	/// <summary>Goes to definitions, references and problems, and renames symbols.</summary>
	internal SampleNavigation Navigation { get; }

	/// <summary>
	/// Reads what a caller with no screen cannot see: the text, the selection, the diagnostics and the rows
	/// of the lists.
	/// </summary>
	internal SampleQueries Queries { get; }

	/// <summary>The language servers that answer the documents, and the documents mirrored to them.</summary>
	internal SampleServerSet Servers { get; }

	/// <summary>
	/// Reviews a proposed change to documents hunk by hunk, whether an agent proposed it or the user picked a file.
	/// </summary>
	internal SampleReviews Reviews { get; }

	/// <summary>Reads what the user sees in the editor and moves around the open documents, for an agent.</summary>
	internal SampleEditorContext EditorContext { get; }

	/// <summary>Streams a scripted answer into the chat transcript, which the chat panel shows.</summary>
	internal SampleChat Chat { get; }

	/// <summary>Serves the commands of the window to an agent.</summary>
	internal SampleAgentBridge AgentBridge { get; }

	/// <summary>The tasks of the Run menu, which run the fake compiler and list the problems in its output.</summary>
	internal SampleTasks Tasks { get; }

	/// <summary>The log of the command runs and the output of the run command.</summary>
	internal SampleOutputLog OutputLog { get; }

	/// <summary>Opens the file that a link in the text of <see cref="OutputLog"/> names.</summary>
	internal SampleOutputLinks OutputLinks { get; }

	/// <summary>
	/// The logger that the workbench passes to the libraries: the warnings and errors it receives
	/// reach <see cref="OutputLog"/>.
	/// </summary>
	internal ILogger Logger { get; }

	/// <summary>The commands of the window, with the runner, the key bindings and the palette that run them.</summary>
	internal SampleCommands Commands { get; }

	/// <summary>
	/// Opens the folder in the document store, starts the language servers the options name and opens the script
	/// and the settings.
	/// </summary>
	/// <param name="files">The files the editors show.</param>
	/// <param name="options">The language servers to start, or <see langword="null"/> for none.</param>
	/// <param name="logger">
	/// Receives every entry the libraries log, or <see langword="null"/> to pass them nowhere; the warnings and errors
	/// reach the Output tab either way.
	/// </param>
	/// <remarks>
	/// Call it on the UI thread.
	/// </remarks>
	internal static async Task<SampleWorkbench> CreateAsync(SampleFiles files, SampleServerOptions? options = null, ILogger? logger = null)
	{
		options ??= SampleServerOptions.Default;
		logger ??= NullLogger.Instance;

		// The code pages of the encoding menus need the provider, which the libraries never register.
		SampleEncodings.RegisterCodePages();

		// A folder of the user's own may have no settings file, and then the defaults apply.
		SampleSettings settings =
			(File.Exists(files.SettingsPath) ? SampleSettings.FromJson(await File.ReadAllTextAsync(files.SettingsPath)) : null)
			?? SampleSettings.Default;

		var dispatcher = UiDispatcher.FromCurrent();

		// What the libraries log reaches the user in the Output tab, and the logger of the host still receives it. The document store takes the
		// logger too, so what its file watchers log reaches the tab as well.
		var statusBar = new SampleStatusBar();
		var outputLog = new SampleOutputLog(statusBar);

		logger = new SampleOutputLogger(logger, outputLog, dispatcher);

		var documents = new SampleDocuments(
			trashFolderPath: TrashFolderPathOf(files),
			dispatcher,
			runOnUiThread: action => dispatcher.Post(action),
			ignoredFolderPath: files.State.StateFolderPath,
			logger: logger
		);

		SampleWorkbench workbench;

		try
		{
			workbench = new SampleWorkbench(files, statusBar, outputLog, logger, documents, dispatcher, settings);
		}
		catch
		{
			// The documents are already built, and no workbench exists to dispose them.
			await documents.DisposeAsync();
			throw;
		}

		try
		{
			await workbench.Servers.StartAsync(options);
			await documents.Reloader.WatchFolderAsync(files.RootFolderPath);

			// A folder that remembers its tabs gets them back. Any other folder opens the script and the settings when it has them, and the
			// script is the active one.
			if (!await workbench.TabsPersister.RestoreAsync())
			{
				if (File.Exists(files.LuaPath))
					await workbench.Tabs.OpenAsync(files.LuaPath);

				if (File.Exists(files.SettingsPath))
					await workbench.Tabs.OpenAsync(files.SettingsPath, activate: workbench.Tabs.ActivePane is null);
			}

			await workbench.Drafts.RestoreAsync();

			workbench.TabsPersister.Start();

			// The project check has no analysis until the folder is reported once.
			workbench._projectDiagnostics.HandleProjectChanged();

			if (options.StartAgentBridge)
				workbench.AgentBridge.Start(workbench.Commands.Runner);

			return workbench;
		}
		catch
		{
			// What the failed construction already started would otherwise outlive the exception.
			await workbench.DisposeAsync();
			throw;
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		// The tabs are remembered before anything closes, and the write is awaited last.
		Task tabsRemembered = TabsPersister.StopAsync();

		// A close happens after the user decided what became of the unsaved text, so its drafts are not offered back at the next start.
		Autosave.Dispose();
		await Drafts.ClearAsync();

		// The callbacks of the views and the documents stop first, so none of them reaches a tab while the workbench shuts down.
		Tabs.Stop();

		// The project check and the palette stop on the UI thread, which this call runs on until its first await.
		_projectDiagnostics.Dispose();
		EditorContext.Dispose();
		Reviews.Dispose();
		Chat.Dispose();
		Commands.Dispose();

		// A running watch task ends with its tool, so no process outlives the window.
		await Tasks.DisposeAsync();

		// The bridge stops before the documents, so no command of an agent reaches a closed store.
		await AgentBridge.DisposeAsync();

		// The document store stops first, so no reload can touch an editor that is already disposed.
		await _documents.DisposeAsync();

		Assets.Dispose();
		Explorer.Dispose();

		Tabs.Dispose();

		await Servers.DisposeAsync();
		await tabsRemembered;
	}

	private static string DescribeUndoRun(RunCompletedEventArgs run)
	{
		string verb = run.IsRedo ? "Redo" : "Undo";
		UndoResult result = run.Result;

		return result.Outcome switch
		{
			UndoOutcome.Applied => $"{verb}: {result.Description}",
			UndoOutcome.Refused => $"Cannot {verb.ToLowerInvariant()} {result.Description}: {result.Message}",
			_ => $"{verb}: {result.Message ?? "nothing to do"}",
		};
	}

	private static string TrashFolderPathOf(SampleFiles files) =>
		Path.Combine(Path.GetDirectoryName(files.RootFolderPath) ?? files.RootFolderPath, $"{Path.GetFileName(files.RootFolderPath)}.Trash");
}
