using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Lsp.Provider;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Lsp.Roslyn;

namespace Nickelony.Samples;

// The language servers that the workbench starts and stops, the documents it mirrors to them, and the hooks they call back through.
internal sealed partial class SampleWorkbench
{
	/// <summary>The language servers that run now, which the workspace symbol mode searches.</summary>
	/// <remarks>
	/// The in-process providers of the sample language list no workspace symbol, so a language that none of them serves is not searched.
	/// </remarks>
	internal IReadOnlyList<IWorkspaceSymbolProvider> WorkspaceSymbolProviders =>
		[.. new[] { _luaServer, _cSharpServer, _visualBasicServer }.OfType<IWorkspaceSymbolProvider>()];

	/// <summary>Which features answer the Lua files, as the status line shows it.</summary>
	internal string LuaFeaturesDescription => _luaServer is null ? "Lua: in-process providers" : "Lua: language server";

	/// <summary>Which of the C# and Visual Basic files a Roslyn server answers, as the status line shows it.</summary>
	internal string RoslynDescription =>
		(_cSharpServer, _visualBasicServer) switch
		{
			(null, _) => "C# and VB: highlighting only",
			(_, null) => "C#: Roslyn, VB: highlighting only",
			_ => "C# and VB: Roslyn",
		};

	/// <summary>Answers the Lua files from a language server, or from the in-process providers again.</summary>
	/// <param name="serverPath">
	/// The path of a <c>lua-language-server</c> executable or of a LuaLS archive, or <see langword="null"/> for the in-process providers.
	/// </param>
	internal async Task UseLuaServerAsync(string? serverPath)
	{
		ILanguageServerFeatureProvider? server = serverPath is null
			? null
			: await StartLuaServerAsync(Files, serverPath, logger: _logger, hooks: CreateServerHooks("Lua"), report: ReportFromAnyThread);

		ILanguageServerFeatureProvider? previous = _luaServer;

		_luaServer = server;
		await ReplaceFeaturesAsync(SampleDocumentKind.Lua, previous);

		Report(
			server is null
				? "The in-process providers answer the Lua files"
				: "The Lua language server answers the Lua files; it starts with its first document or request"
		);
	}

	/// <summary>Answers the C# and Visual Basic files from the Roslyn language server, or leaves them with highlighting only again.</summary>
	/// <param name="serverPath">The path of the Roslyn language server executable, or <see langword="null"/> to stop it.</param>
	internal async Task UseRoslynServerAsync(string? serverPath)
	{
		ILanguageServerFeatureProvider? previousCSharp = _cSharpServer;
		ILanguageServerFeatureProvider? previousVisualBasic = _visualBasicServer;

		_cSharpServer = null;
		_visualBasicServer = null;

		if (serverPath is not null)
			StartRoslyn(serverPath);

		await ReplaceFeaturesAsync(SampleDocumentKind.CSharp, previousCSharp);
		await ReplaceFeaturesAsync(SampleDocumentKind.VisualBasic, previousVisualBasic);

		Report(
			serverPath is null ? "The C# and Visual Basic files have highlighting only"
			: _visualBasicServer is null
				? "Roslyn answers the C# files; this build of the server carries no Visual Basic, so the VB files keep highlighting only"
			: "Roslyn answers the C# and Visual Basic files; a server starts with its first document or request"
		);
	}

	private static async Task<ILanguageServerFeatureProvider> StartLuaServerAsync(
		SampleFiles files,
		string serverPath,
		ILogger logger,
		LanguageServerFeatureProviderHooks hooks,
		Action<string> report
	)
	{
		// Extracting an archive reads megabytes, so it runs off the UI thread.
		string executable = await Task.Run(() => LuaServerArchive.Resolve(serverPath, LuaServerArchive.DefaultExtractionRoot));
		return SampleLanguageServers.CreateLua(files, executablePath: executable, logger, hooks, reportFailure: report);
	}

	private static bool IsAtOrUnder(string path, string root)
	{
		return SampleDocuments.PathComparer.Equals(path, root)
			|| path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
	}

	private void StartRoslyn(string serverPath)
	{
		_cSharpServer = SampleLanguageServers.CreateRoslyn(
			Files,
			executablePath: serverPath,
			language: RoslynLanguage.CSharp,
			logger: _logger,
			hooks: CreateServerHooks("C#"),
			reportFailure: ReportFromAnyThread
		);

		// The build of the server that Visual Studio Code installs carries C# only, and a Visual Basic server over it would answer nothing.
		if (SampleServerOptions.ServesVisualBasic(serverPath))
		{
			_visualBasicServer = SampleLanguageServers.CreateRoslyn(
				Files,
				executablePath: serverPath,
				language: RoslynLanguage.VisualBasic,
				logger: _logger,
				hooks: CreateServerHooks("Visual Basic"),
				reportFailure: ReportFromAnyThread
			);
		}
	}

	private async Task ReplaceFeaturesAsync(SampleDocumentKind kind, ILanguageServerFeatureProvider? previous)
	{
		foreach (SamplePane pane in _panes.Where(pane => pane.Session.Kind == kind))
			pane.Session.ReplaceLanguage(FeaturesFor(pane.FilePath));

		// The mirror of the old server closes its documents, so the old server has nothing left to answer.
		MirrorServer(kind);

		if (previous is not null)
			await previous.DisposeAsync();

		LanguageServersChanged?.Invoke(this, EventArgs.Empty);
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

		bool IsKind(string path) => SampleFiles.KindOf(path) == kind;

		_serverMirrors.Add(kind, _documents.SynchronizeServer(server, IsKind));
		Report($"The {kind} server received {_documents.CountViewedDocuments(IsKind)} open document(s)");
	}

	private SampleLanguageFeatures FeaturesFor(string path)
	{
		if (SampleDocuments.PathComparer.Equals(path, Files.SettingsPath))
			return SampleLanguageFeatures.CreateSettings();

		if (SampleProjectDiagnostics.Covers(path))
		{
			SampleLanguageFeatures own = SampleFiles.KindOf(path) == SampleDocumentKind.Markdown ? SampleLanguageFeatures.CreateMarkdown() : SampleLanguageFeatures.None;

			return own with { DiagnosticsSource = _projectDiagnostics.Source };
		}

		return SampleFiles.KindOf(path) switch
		{
			SampleDocumentKind.Lua => _luaServer is { } lua ? SampleLanguageFeatures.FromServer(lua) : SampleLanguageFeatures.CreateLua(CaptureOpenLuaDocuments),
			SampleDocumentKind.CSharp when _cSharpServer is { } cSharp => SampleLanguageFeatures.FromServer(cSharp),
			SampleDocumentKind.VisualBasic when _visualBasicServer is { } visualBasic => SampleLanguageFeatures.FromServer(visualBasic),
			_ => SampleLanguageFeatures.None,
		};
	}

	// A rename reaches every Lua tab, and a split shows one document twice. A request runs on the UI thread, where an editor allows its text.
	private IReadOnlyList<(string DocumentId, string Text)> CaptureOpenLuaDocuments() =>
		[
			.. _panes
				.Where(pane => pane.Session.Kind == SampleDocumentKind.Lua)
				.DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer)
				.Select(pane => (DocumentId: pane.FilePath, Text: pane.Editor.Text)),
		];

	private void ReportFromAnyThread(string message) => _dispatcher.Post(() => Report(message));

	private LanguageServerFeatureProviderHooks CreateServerHooks(string serverName) =>
		SampleLanguageServers.CreateHooks(serverName, ReportFromAnyThread, ApplyServerEditAsync);

	/// <summary>Applies an edit that a language server asked for, on the UI thread, and says whether the documents took it.</summary>
	/// <remarks>
	/// A server asks on a connection thread, for example while it runs the command of a quick fix, and the documents belong to the UI thread.
	/// An edit can name any file the user can write, so the sample refuses one that names a file outside its folder.
	/// </remarks>
	internal Task<bool> ApplyServerEditAsync(WorkspaceEdit edit)
	{
		var applied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		_dispatcher.Post(() => _ = ApplyServerEditOnUiThreadAsync(edit, applied));

		return applied.Task;
	}

	private async Task ApplyServerEditOnUiThreadAsync(WorkspaceEdit edit, TaskCompletionSource<bool> applied)
	{
		try
		{
			if (edit.DocumentEdits.Any(documentEdit => !IsAtOrUnder(documentEdit.DocumentId, Files.Root)))
				throw new InvalidOperationException("it names a file outside the sample folder");

			await ApplyEditAsync(edit);
			applied.SetResult(true);
		}
		catch (InvalidOperationException exception)
		{
			// The edit named a file outside the folder or a document the store could not change as asked, so the server hears that nothing was applied.
			Report($"The edit of the language server was not applied: {exception.Message}");
			applied.SetResult(false);
		}
		catch (Exception exception)
		{
			applied.SetException(exception);
		}
	}
}
