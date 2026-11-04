using System.IO;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Subprocess;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Lsp.Provider.Abstractions;
#if AVALONIAEDIT
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>Owns the open documents of the sample, the theme they share, the language servers and the commands that act on them.</summary>
/// <remarks>
/// A window shows <see cref="Explorer"/>, the tabs of <see cref="Panes"/> and <see cref="Previews"/>, the menus of <see cref="Commands"/>
/// and the lists of <see cref="Panels"/>, and opens the child window that <see cref="DialogRequested"/> names; it holds no feature code of its own.
/// </remarks>
internal sealed partial class SampleWorkbench : IAsyncDisposable
{
	private readonly ILogger _logger;
	private readonly SampleDocuments _documents;
	private readonly UiDispatcher _dispatcher = UiDispatcher.FromCurrent();

	private readonly SampleProcessRunner _processRunner = new(
		new ProcessRunner(new ProcessRunnerOptions { MaxCapturedCharactersPerStream = 20_000 })
	);

	private readonly SampleProjectDiagnostics _projectDiagnostics;
	private readonly List<SamplePane> _panes = [];
	private readonly List<MarkdownPreviewView> _previews = [];
	private readonly Dictionary<SampleDocumentKind, DocumentSynchronizer> _serverMirrors = [];
	private readonly StringBuilder _output = new();

	private ILanguageServerFeatureProvider? _luaServer;
	private ILanguageServerFeatureProvider? _cSharpServer;
	private ILanguageServerFeatureProvider? _visualBasicServer;

	private SampleSettings _settings;
	private SamplePane? _activePane;

	// The pane that the last navigation reached, which the command that follows a definition reads to tell where the caret is.
	private SamplePane? _navigatedPane;

	private int _viewCount;

	private bool _isDisposed;
	private bool _isRunning;

	private SampleWorkbench(SampleFiles files, ILogger logger, SampleDocuments documents, SampleSettings settings)
	{
		Files = files;
		_logger = logger;
		_documents = documents;
		_settings = settings;
		Theme = SampleThemes.Catalog.GetTheme(settings.Theme);
		Explorer = new SampleExplorer(files.Root);
		Panels = new SamplePanels(files.Root, ReadText);
		_projectDiagnostics = new SampleProjectDiagnostics(root: files.Root, CaptureEditorTexts, dispatcher: _dispatcher, logger);
		CommandDescriptor openFile = CreateOpenFileCommand();
		Commands = CreateCommands(openFile);

		// One catalog and one runner serve the keys, the menus, the palette and the dialogs. The runner starts every handler on the UI thread and
		// raises Ran there, so the output panel is written from the thread it belongs to.
		Catalog = new CommandCatalog(
			[.. Commands.Select(command => command.Descriptor), openFile, CreateRenameToCommand(), .. CreateTargetedCommands(), .. CreateQueryCommands()]
		);

		Runner = new CommandRunner(Catalog, new CommandRunnerOptions { Dispatcher = _dispatcher });
		Runner.Ran += (_, e) => HandleCommandRan(e);

		KeyBindings = CreateKeyBindings(files);
		ThrowForUnknownCommands();

		// No window listens yet, so the notice waits in Status.
		if (KeyBindings.RejectionNotice is { } rejection)
			Status = rejection;

		QuickPick = new SampleQuickPick(this, _dispatcher, logger);

		_documents.DocumentChanged += (_, _) => FormatChanged?.Invoke(this, EventArgs.Empty);
		_documents.DiskTextApplied += (_, e) => ApplyDiskText(e.Path, e.Text);
		_documents.EditorTextWritten += (_, e) => MarkWritten(e.Path, e.Text);
		_documents.StatusChanged += (_, e) => Report(e.Message);

		_documents.FilesChanged += (_, _) =>
		{
			Explorer.Refresh();
			_projectDiagnostics.HandleProjectChanged();
		};
	}

	/// <summary>Raised with a one-line message after a command ran or failed.</summary>
	internal event EventHandler<StatusChangedEventArgs>? StatusChanged;

	/// <summary>Raised with the text a run of the settings command produced.</summary>
	internal event EventHandler<OutputChangedEventArgs>? OutputChanged;

	/// <summary>
	/// Raised after <see cref="ActivePane"/> changed, for example when a navigation opened another document, so the window shows that pane.
	/// </summary>
	internal event EventHandler? ActivePaneChanged;

	/// <summary>Raised after a tab opened, closed or took the place of another, so the window updates its tabs.</summary>
	internal event EventHandler? TabsChanged;

	/// <summary>Raised after <see cref="Theme"/> changed, so the window chrome can follow the editors.</summary>
	internal event EventHandler? ThemeChanged;

	/// <summary>Raised after a language server started or stopped, so the status line follows.</summary>
	internal event EventHandler? LanguageServersChanged;

	/// <summary>Raised after the indentation of the active pane changed, so the status bar follows.</summary>
	internal event EventHandler? IndentationChanged;

	/// <summary>Raised after the encoding or the line terminators of the active pane may have changed, so the status bar follows.</summary>
	internal event EventHandler? FormatChanged;

	/// <summary>Raised when a command needs a child window, which only the window can open.</summary>
	internal event EventHandler<DialogRequestedEventArgs>? DialogRequested;

	/// <summary>The message that the status line shows now: the last one <see cref="StatusChanged"/> carried, or the notice of a start-up problem.</summary>
	/// <remarks>
	/// A window that opens after the workbench started reads it once, because nothing raised <see cref="StatusChanged"/> for a notice from the start.
	/// </remarks>
	internal string Status { get; private set; } = string.Empty;

	/// <summary>The editor tabs, in the order they opened.</summary>
	internal IReadOnlyList<SamplePane> Panes => _panes;

	/// <summary>The Markdown previews, each a view of a document beside its editor.</summary>
	internal IReadOnlyList<MarkdownPreviewView> Previews => _previews;

	internal SampleFiles Files { get; }

	internal SampleExplorer Explorer { get; }

	internal SampleTheme Theme { get; private set; }

	/// <summary>
	/// The pane that has the focus, which the editing commands act on and the lists follow, or <see langword="null"/> when no tab is open.
	/// </summary>
	internal SamplePane? ActivePane
	{
		get => _activePane;
		set
		{
			if (value == _activePane)
				return;

			_activePane = value;
			Panels.Follow(value);
			ActivePaneChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>The rows of the outline, problems, references and search results lists.</summary>
	internal SamplePanels Panels { get; }

	/// <summary>
	/// Asks whether to save a tab with unsaved changes that closes; the window shows the question, and without one the changes are dropped.
	/// </summary>
	internal Func<SamplePane, Task<SampleSaveDecision>> DecideSaveAsync { get; set; } = _ => Task.FromResult(SampleSaveDecision.Discard);

	/// <summary>
	/// Asks whether to save the documents with unsaved changes when the window closes; the window shows the question, and without one the changes
	/// are dropped.
	/// </summary>
	/// <remarks>
	/// The question covers every such document at once, so a window with one document asks the question
	/// of a closing tab instead, through <see cref="DecideSaveAsync"/>.
	/// </remarks>
	internal Func<IReadOnlyList<SamplePane>, Task<SampleSaveDecision>> DecideSaveAllAsync { get; set; } =
		_ => Task.FromResult(SampleSaveDecision.Discard);

	/// <summary>Opens the folder in the document store, starts the language servers the options name and opens the script and the settings.</summary>
	/// <param name="files">The files the editors show.</param>
	/// <param name="options">The language servers to start, or <see langword="null"/> for none.</param>
	/// <param name="logger">Receives the contained failures of the editor controllers, or <see langword="null"/> to log nothing.</param>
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
		var documents = new SampleDocuments(TrashRootOf(files), dispatcher, action => dispatcher.Post(action));
		SampleWorkbench workbench;

		try
		{
			workbench = new SampleWorkbench(files, logger, documents, settings);
		}
		catch
		{
			// The documents are already built, and no workbench exists to dispose them.
			await documents.DisposeAsync();
			throw;
		}

		try
		{
			if (options.LuaServerPath is { } luaServerPath)
			{
				workbench._luaServer = await StartLuaServerAsync(
					files,
					serverPath: luaServerPath,
					logger,
					hooks: workbench.CreateServerHooks("Lua"),
					report: workbench.ReportFromAnyThread
				);
			}

			if (options.RoslynServerPath is { } roslynServerPath)
				workbench.StartRoslyn(roslynServerPath);

			workbench.MirrorServer(SampleDocumentKind.Lua);
			workbench.MirrorServer(SampleDocumentKind.CSharp);
			workbench.MirrorServer(SampleDocumentKind.VisualBasic);

			await documents.Reloader.WatchFolderAsync(files.Root);

			// The script and the settings open in tabs when the folder has them, and the script is the active one.
			if (File.Exists(files.LuaPath))
				await workbench.OpenAsync(files.LuaPath);

			if (File.Exists(files.SettingsPath))
				await workbench.OpenAsync(files.SettingsPath, activate: workbench.ActivePane is null);

			// The project check has no analysis until the folder is reported once.
			workbench._projectDiagnostics.HandleProjectChanged();

			if (options.StartsAgentBridge)
				workbench.StartAgentBridge();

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

		// The project check and the palette stop on the UI thread, which this call runs on until its first await.
		_projectDiagnostics.Dispose();
		QuickPick.Dispose();

		// The bridge stops before the documents, so no command of an agent reaches a closed store.
		if (_agentBridge is { } bridge)
			await bridge.DisposeAsync();

		// The document store stops first, so no reload can touch an editor that is already disposed.
		await _documents.DisposeAsync();

		foreach (SamplePane pane in _panes)
		{
			pane.Session.Dispose();
			pane.View.Dispose();
		}

		foreach (DocumentSynchronizer mirror in _serverMirrors.Values)
			mirror.Dispose();

		foreach (ILanguageServerFeatureProvider? server in new[] { _luaServer, _cSharpServer, _visualBasicServer })
		{
			if (server is not null)
				await server.DisposeAsync();
		}
	}

	internal void Report(string message)
	{
		Status = message;
		StatusChanged?.Invoke(this, new StatusChangedEventArgs(message));
	}

}
