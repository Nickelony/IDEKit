using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Documents.Views.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Lsp.Provider;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Lsp.Roslyn;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// The language servers that the sample runs, the documents it mirrors to them, and the hooks they call back through.
/// </summary>
/// <remarks>
/// A server starts with its first document or request. A language that no server serves is answered by the in-process
/// providers of the sample, or has the providers of the library that need no server.
/// </remarks>
internal sealed class SampleServerSet : IAsyncDisposable
{
	private readonly SampleFiles _files;
	private readonly ILogger _logger;
	private readonly IUiDispatcher _dispatcher;
	private readonly SampleDocuments _documents;
	private readonly SamplePaneSet _panes;
	private readonly SampleProjectDiagnostics _projectDiagnostics;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleEditApplier _editApplier;
	private readonly SampleOutputLog _outputLog;
	private readonly Dictionary<SampleDocumentKind, DocumentSynchronizer> _serverMirrors = [];
	private readonly SampleServerVersions _serverVersions = new();

	private ILanguageServerFeatureProvider? _luaServer;
	private ILanguageServerFeatureProvider? _cSharpServer;
	private ILanguageServerFeatureProvider? _visualBasicServer;

	private ServerTraceMode _serverTrace;

	/// <param name="files">The files of the sample, whose folder a server edit must stay in.</param>
	/// <param name="logger">Receives the contained failures of the servers.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread, where a server's edit and report land.</param>
	/// <param name="documents">The store that the servers mirror documents from.</param>
	/// <param name="panes">The open panes, whose language a server replaces.</param>
	/// <param name="projectDiagnostics">The source that answers the Markdown and text files.</param>
	/// <param name="statusBar">Receives what the servers report.</param>
	/// <param name="editApplier">Applies the workspace edits that a server asks for.</param>
	/// <param name="outputLog">Receives the trace messages of the servers.</param>
	internal SampleServerSet(
		SampleFiles files,
		ILogger logger,
		IUiDispatcher dispatcher,
		SampleDocuments documents,
		SamplePaneSet panes,
		SampleProjectDiagnostics projectDiagnostics,
		SampleStatusBar statusBar,
		SampleEditApplier editApplier,
		SampleOutputLog outputLog
	)
	{
		_files = files;
		_logger = logger;
		_dispatcher = dispatcher;
		_documents = documents;
		_panes = panes;
		_projectDiagnostics = projectDiagnostics;
		_statusBar = statusBar;
		_editApplier = editApplier;
		_outputLog = outputLog;
	}

	/// <summary>Raised after a language server started or stopped, so the status line follows.</summary>
	internal event EventHandler? Changed;

	/// <summary>
	/// Raised on the UI thread after a language server changed its diagnostics for a file that no tab shows.
	/// </summary>
	internal event EventHandler? WorkspaceDiagnosticsChanged;

	/// <summary>
	/// The diagnostics that the running language servers hold for files that no tab shows, by the path of each file.
	/// </summary>
	internal IReadOnlyList<(string Path, IReadOnlyList<WorkspaceDiagnostic> Diagnostics)> WorkspaceDiagnostics
	{
		get
		{
			List<(string Path, IReadOnlyList<WorkspaceDiagnostic> Diagnostics)> files = [];

			foreach (
				ILanguageServerFeatureProvider source in new[]
				{
					_luaServer,
					_cSharpServer,
					_visualBasicServer,
				}.OfType<ILanguageServerFeatureProvider>()
			)
			{
				foreach ((DocumentUri documentUri, IReadOnlyList<WorkspaceDiagnostic> diagnostics) in source.GetWorkspaceDiagnostics())
				{
					if (documentUri.LocalPath is { } path)
						files.Add((path, diagnostics));
				}
			}

			return files;
		}
	}

	/// <summary>The language servers that run now, which the workspace symbol mode searches.</summary>
	/// <remarks>
	/// The in-process providers of the sample language list no workspace symbol, so a language that none of them serves
	/// is not searched.
	/// </remarks>
	internal IReadOnlyList<IWorkspaceSymbolProvider> WorkspaceSymbolProviders =>
		[.. new[] { _luaServer, _cSharpServer, _visualBasicServer }.OfType<IWorkspaceSymbolProvider>().Distinct()];

	/// <summary>Whether a Lua language server answers the Lua files, so the in-process providers do not.</summary>
	internal bool UsesLuaServer => _luaServer is not null;

	/// <summary>Whether a Roslyn language server answers the C# files or the Visual Basic files.</summary>
	internal bool UsesRoslynServer => _cSharpServer is not null || _visualBasicServer is not null;

	/// <summary>Which features answer the Lua files, as the status line shows it.</summary>
	internal string LuaFeaturesDescription => _luaServer is null ? "Lua: in-process providers" : "Lua: language server";

	/// <summary>Which of the C# and Visual Basic files a Roslyn server answers, as the status line shows it.</summary>
	internal string RoslynDescription =>
		(_cSharpServer, _visualBasicServer) switch
		{
			(null, _) => "C# and VB: local providers",
			(_, null) => "C#: Roslyn, VB: local providers",
			_ => "C# and VB: Roslyn",
		};

	/// <summary>Starts the servers that the options name and mirrors the open documents to them.</summary>
	internal async Task StartAsync(SampleServerOptions options)
	{
		_serverTrace = options.ServerTrace;

		if (options.LuaServerPath is { } luaServerPath)
		{
			_luaServer = await StartLuaServerAsync(
				files: _files,
				serverPath: luaServerPath,
				logger: _logger,
				hooks: CreateServerHooks("Lua"),
				trace: _serverTrace,
				report: ReportFromAnyThread
			);

			WatchWorkspaceDiagnostics(_luaServer);
		}

		if (options.RoslynServerPath is { } roslynServerPath)
			StartRoslyn(roslynServerPath);

		MirrorServer(SampleDocumentKind.Lua);
		MirrorServer(SampleDocumentKind.CSharp);
		MirrorServer(SampleDocumentKind.VisualBasic);
	}

	/// <summary>Answers the Lua files from a language server, or from the in-process providers again.</summary>
	/// <param name="serverPath">
	/// The path of a <c>lua-language-server</c> executable or of a LuaLS archive,
	/// or <see langword="null"/> for the in-process providers.
	/// </param>
	internal async Task UseLuaServerAsync(string? serverPath)
	{
		ILanguageServerFeatureProvider? server = serverPath is null
			? null
			: await StartLuaServerAsync(
				files: _files,
				serverPath,
				logger: _logger,
				hooks: CreateServerHooks("Lua"),
				trace: _serverTrace,
				report: ReportFromAnyThread
			);

		ILanguageServerFeatureProvider? previous = _luaServer;

		_luaServer = server;
		WatchWorkspaceDiagnostics(server);
		await ReplaceFeaturesAsync(SampleDocumentKind.Lua, previous);

		_statusBar.Report(
			server is null
				? "The in-process providers answer the Lua files"
				: "The Lua language server answers the Lua files; it starts with its first document or request"
		);
	}

	/// <summary>
	/// Answers the C# and Visual Basic files from the Roslyn language server, or leaves them with the providers
	/// that need no server again.
	/// </summary>
	/// <param name="serverPath">
	/// The path of the Roslyn language server executable, or <see langword="null"/> to stop it.
	/// </param>
	internal async Task UseRoslynServerAsync(string? serverPath)
	{
		ILanguageServerFeatureProvider? previousCSharp = _cSharpServer;
		ILanguageServerFeatureProvider? previousVisualBasic = _visualBasicServer;

		_cSharpServer = null;
		_visualBasicServer = null;

		if (serverPath is not null)
			StartRoslyn(serverPath);

		await ReplaceFeaturesAsync(SampleDocumentKind.CSharp, previous: null);
		await ReplaceFeaturesAsync(SampleDocumentKind.VisualBasic, previous: null);

		// One provider can have answered both kinds, and the mirrors of both have closed their documents by now.
		foreach (
			ILanguageServerFeatureProvider previous in new[] { previousCSharp, previousVisualBasic }
				.OfType<ILanguageServerFeatureProvider>()
				.Distinct()
		)
		{
			await previous.DisposeAsync();
		}

		_statusBar.Report(
			serverPath is null ? "The C# and Visual Basic files have the providers that need no server"
			: _visualBasicServer is null
				? "Roslyn answers the C# files; this build of the server carries no Visual Basic, so the VB files keep the providers that need no server"
			: "Roslyn answers the C# and Visual Basic files; a server starts with its first document or request"
		);
	}

	/// <summary>Returns the language features that answer the document at a path.</summary>
	internal SampleLanguageFeatures FeaturesFor(string path)
	{
		if (SampleDocuments.PathComparer.Equals(path, _files.SettingsPath))
			return SampleLanguageFeatures.CreateSettings(() => OpenTextsOf(SampleDocumentKind.Json));

		if (SampleProjectDiagnostics.Covers(path))
		{
			SampleLanguageFeatures own =
				SampleFiles.KindOf(path) == SampleDocumentKind.Markdown ? SampleLanguageFeatures.CreateMarkdown() : SampleLanguageFeatures.None;

			return own with
			{
				DiagnosticsSource = _projectDiagnostics.Source,
			};
		}

		SampleDocumentKind kind = SampleFiles.KindOf(path);

		// A language is answered by its server when one runs and by the providers that need none otherwise, never by both, so no answer comes twice.
		return kind switch
		{
			SampleDocumentKind.Lua => _luaServer is { } lua
				? SampleLanguageFeatures.FromServer(lua, _serverVersions)
				: SampleLanguageFeatures.CreateLua(CaptureOpenLuaDocuments),

			SampleDocumentKind.CSharp when _cSharpServer is { } cSharp => SampleLanguageFeatures.FromServer(
				cSharp,
				_serverVersions,
				RoslynOnTypeFormattingOf(cSharp)
			),

			SampleDocumentKind.VisualBasic when _visualBasicServer is { } visualBasic => SampleLanguageFeatures.FromServer(
				visualBasic,
				_serverVersions,
				RoslynOnTypeFormattingOf(visualBasic)
			),

			SampleDocumentKind.CSharp or SampleDocumentKind.VisualBasic or SampleDocumentKind.Json => SampleLanguageFeatures.CreateLocal(
				kind,
				() => OpenTextsOf(kind)
			),

			_ => SampleLanguageFeatures.None,
		};
	}

	// The Roslyn server lists no on-type formatting and writes the documentation skeleton after the third slash through its own request,
	// which the adapter sends for the characters the server lists.
	private static RoslynOnTypeFormattingProvider? RoslynOnTypeFormattingOf(ILanguageServerFeatureProvider server) =>
		server is LanguageServerFeatureProvider provider ? new RoslynOnTypeFormattingProvider(provider) : null;

	/// <summary>
	/// Applies an edit that a language server asked for, on the UI thread, and says whether the documents took it.
	/// </summary>
	/// <remarks>
	/// A server asks on a connection thread, for example while it runs the command of a quick fix, and the documents
	/// belong to the UI thread. An edit can name any file the user can write, so the sample refuses one that names
	/// a file outside its folder.
	/// </remarks>
	internal Task<bool> ApplyServerEditAsync(WorkspaceEdit edit)
	{
		var applied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		_dispatcher.Post(() => _ = ApplyServerEditOnUiThreadAsync(edit, applied));

		return applied.Task;
	}

	/// <summary>Opens a file in a tab; the command layer sets it once it exists.</summary>
	internal Func<string, Task>? OpenFileAsync { get; set; }

	/// <summary>
	/// Opens the document that a language server asked to show, on the UI thread, and says whether it did.
	/// </summary>
	/// <remarks>
	/// The sample opens a file of its own folder in a tab and refuses a web address and any file outside the folder.
	/// The tab does not select the range the server names.
	/// </remarks>
	internal Task<bool> ShowServerDocumentAsync(ShowDocumentRequest request)
	{
		if (request.IsExternal || request.DocumentUri?.LocalPath is not { } path || !IsAtOrUnder(path, _files.RootFolderPath))
			return Task.FromResult(false);

		var shown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		_dispatcher.Post(() => _ = OpenServerDocumentOnUiThreadAsync(path, shown));

		return shown.Task;
	}

	/// <summary>Stops the mirrors, then the servers.</summary>
	public async ValueTask DisposeAsync()
	{
		foreach (DocumentSynchronizer mirror in _serverMirrors.Values)
			mirror.Dispose();

		foreach (
			ILanguageServerFeatureProvider server in new[] { _luaServer, _cSharpServer, _visualBasicServer }
				.OfType<ILanguageServerFeatureProvider>()
				.Distinct()
		)
		{
			await server.DisposeAsync();
		}
	}

	private static async Task<ILanguageServerFeatureProvider> StartLuaServerAsync(
		SampleFiles files,
		string serverPath,
		ILogger logger,
		LanguageServerFeatureProviderHooks hooks,
		ServerTraceMode trace,
		Action<string> report
	)
	{
		// Extracting an archive reads megabytes, so it runs off the UI thread.
		string executable = await Task.Run(() => LuaServerArchive.Resolve(serverPath, LuaServerArchive.DefaultExtractionFolderPath));
		return SampleLanguageServers.CreateLua(files, executablePath: executable, logger, hooks, trace, reportFailure: report);
	}

	private static bool IsAtOrUnder(string path, string rootFolderPath)
	{
		return SampleDocuments.PathComparer.Equals(path, rootFolderPath)
			|| path.StartsWith(rootFolderPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
	}

	private void StartRoslyn(string serverPath)
	{
		// The build of the server that Visual Studio Code installs carries C# only, so a Visual Basic file stays with highlighting. A build that
		// carries both answers both from one provider, which starts one process.
		bool servesVisualBasic = SampleServerOptions.ServesVisualBasic(serverPath);

		_cSharpServer = SampleLanguageServers.CreateRoslyn(
			files: _files,
			executablePath: serverPath,
			languages: servesVisualBasic ? [RoslynLanguage.CSharp, RoslynLanguage.VisualBasic] : [RoslynLanguage.CSharp],
			logger: _logger,
			hooks: CreateServerHooks("Roslyn"),
			trace: _serverTrace,
			reportFailure: ReportFromAnyThread
		);

		WatchWorkspaceDiagnostics(_cSharpServer);

		if (servesVisualBasic)
			_visualBasicServer = _cSharpServer;
	}

	// The event arrives on a connection thread, and the window reads the diagnostics on the UI thread.
	private void WatchWorkspaceDiagnostics(ILanguageServerFeatureProvider? server)
	{
		if (server is not null)
			server.WorkspaceDiagnosticsChanged += (_, _) => _dispatcher.Post(() => WorkspaceDiagnosticsChanged?.Invoke(this, EventArgs.Empty));
	}

	private async Task ReplaceFeaturesAsync(SampleDocumentKind kind, ILanguageServerFeatureProvider? previous)
	{
		foreach (SamplePane pane in _panes.Where(pane => pane.Session.Kind == kind))
			pane.Session.ReplaceLanguage(FeaturesFor(pane.FilePath));

		// The mirror of the old server closes its documents, so the old server has nothing left to answer.
		MirrorServer(kind);

		if (previous is not null)
			await previous.DisposeAsync();

		Changed?.Invoke(this, EventArgs.Empty);
	}

	// Mirrors the documents of a kind to the server that answers them now; the mirror of the server that answered them before closes them there.
	private void MirrorServer(SampleDocumentKind kind)
	{
		if (_serverMirrors.Remove(kind, out DocumentSynchronizer? previous))
			previous.Dispose();

		ILanguageServerFeatureProvider? server = kind switch
		{
			SampleDocumentKind.Lua => _luaServer,
			SampleDocumentKind.CSharp => _cSharpServer,
			SampleDocumentKind.VisualBasic => _visualBasicServer,
			_ => null,
		};

		if (server is null)
			return;

		bool IsKind(DocumentUri documentUri) => documentUri.LocalPath is { } path && SampleFiles.KindOf(path) == kind;

		_serverMirrors.Add(kind, _documents.SynchronizeServer(_serverVersions.Mirror(server), IsKind));
		_statusBar.Report($"The {kind} server received {_documents.CountViewedDocuments(IsKind)} open document(s)");
	}

	// A rename reaches every Lua tab, and a split shows one document twice. A request runs on the UI thread, where an editor allows its text.
	private IReadOnlyList<(string DocumentId, string Text)> CaptureOpenLuaDocuments()
	{
		return
		[
			.. _panes
				.Where(pane => pane.Session.Kind == SampleDocumentKind.Lua)
				.DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer)
				.Select(pane => (DocumentId: pane.FilePath, pane.Editor.Text)),
		];
	}

	// The words of the open documents of a language come from the texts of their tabs, and a request runs on the UI thread, where an editor allows its text.
	private IReadOnlyList<string> OpenTextsOf(SampleDocumentKind kind)
	{
		return
		[
			.. _panes
				.Where(pane => pane.Session.Kind == kind)
				.DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer)
				.Select(pane => pane.Editor.Text),
		];
	}

	private void ReportFromAnyThread(string message) => _dispatcher.Post(() => _statusBar.Report(message));

	private LanguageServerFeatureProviderHooks CreateServerHooks(string serverName)
	{
		return SampleLanguageServers.CreateHooks(
			serverName,
			report: ReportFromAnyThread,
			applyEditAsync: ApplyServerEditAsync,
			logTrace: line => _dispatcher.Post(() => _outputLog.Append(line, reveal: false)),
			showDocumentAsync: ShowServerDocumentAsync
		);
	}

	private async Task OpenServerDocumentOnUiThreadAsync(string path, TaskCompletionSource<bool> shown)
	{
		try
		{
			if (OpenFileAsync is not { } openFileAsync)
			{
				shown.SetResult(false);
				return;
			}

			await openFileAsync(path);
			shown.SetResult(true);
		}
		catch (Exception exception)
		{
			shown.SetException(exception);
		}
	}

	private async Task ApplyServerEditOnUiThreadAsync(WorkspaceEdit edit, TaskCompletionSource<bool> applied)
	{
		try
		{
			if (
				edit.DocumentEdits.Any(documentEdit =>
					documentEdit.DocumentUri.LocalPath is not { } editPath || !IsAtOrUnder(editPath, _files.RootFolderPath)
				)
			)
				throw new InvalidOperationException("it names a file outside the sample folder");

			await _editApplier.ApplyAsync(edit);
			applied.SetResult(true);
		}
		catch (InvalidOperationException exception)
		{
			// The edit named a file outside the folder or a document the store could not change as asked, so the server hears that nothing was applied.
			_statusBar.Report($"The edit of the language server was not applied: {exception.Message}");
			applied.SetResult(false);
		}
		catch (Exception exception)
		{
			applied.SetException(exception);
		}
	}
}
