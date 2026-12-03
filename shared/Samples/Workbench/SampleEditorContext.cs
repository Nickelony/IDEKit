using System.IO;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.Commands;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Lets an agent read what the user sees in the editor, move around the open documents and propose a change to them.
/// </summary>
/// <remarks>
/// The service follows the open tabs: each document is the pane that shows it, or the active pane when a split shows the document twice.
/// The diagnostics are those that the language session of the pane shows, or that the running language servers hold for a file no tab shows.
/// The editor commands refuse a path outside the open folder, and running an editor command by id reaches only a fixed list of editing
/// commands, because its run is outside the approval of the bridge.
/// A tab's version is the version of the text its producer computed the diagnostics for when the producer states one, and otherwise the
/// store's version when the controller last delivered them.
/// </remarks>
internal sealed class SampleEditorContext : IDisposable
{
	// The user approves "Run editor command" once, and the run of the id it names starts inside that run, outside the approval of the bridge.

	// The ids are therefore a fixed list of commands that reshape the text of a document or move its selection, each as one undo step, so
	// what the approval allows is something the user can undo. No command of the list closes, saves, reverts, deletes or replaces across files.
	private static readonly HashSet<string> s_runnableByAgents =
	[
		SampleCommandIds.Format,
		SampleCommandIds.FormatSelection,
		SampleCommandIds.ToggleComment,
		SampleCommandIds.ToggleBlockComment,
		SampleCommandIds.TrimWhitespace,
		SampleCommandIds.ExpandSelection,
		SampleCommandIds.ShrinkSelection,
		SampleCommandIds.DuplicateLinesUp,
		SampleCommandIds.DuplicateLinesDown,
		SampleCommandIds.MoveLinesUp,
		SampleCommandIds.MoveLinesDown,
		SampleCommandIds.JoinLines,
		SampleCommandIds.InsertLineBelow,
		SampleCommandIds.InsertLineAbove,
		SampleCommandIds.ToggleCase,
		SampleCommandIds.SortLinesAscending,
		SampleCommandIds.SortLinesDescending,
		SampleCommandIds.ReverseLines,
		SampleCommandIds.RemoveDuplicateLines,
		SampleCommandIds.TrimLineWhitespace,
		SampleCommandIds.ConvertToTitleCase,
		SampleCommandIds.ConvertToCamelCase,
		SampleCommandIds.ConvertToSnakeCase,
		SampleCommandIds.ConvertToKebabCase,
		SampleCommandIds.TransposeCharacters,
		SampleCommandIds.TransposeWords,
		SampleCommandIds.GoToMatchingBracket,
		SampleCommandIds.ConvertIndentationToSpaces,
		SampleCommandIds.ConvertIndentationToTabs,
		SampleCommandIds.ReindentSpaces,
	];

	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly SampleServerSet _servers;
	private readonly SampleReviews _reviews;
	private readonly string _rootFolderPath;
	private readonly ContextDiagnosticsSource _diagnostics = new(SampleDocuments.IdentityPolicy);
	private readonly Dictionary<SamplePane, EditorContextDocument> _contextDocuments = [];
	private readonly Dictionary<DocumentUri, (DiagnosticsController Controller, EventHandler Stamp)> _attached = new(SampleDocuments.UriComparer);
	private readonly Dictionary<DocumentUri, long> _stamps = new(SampleDocuments.UriComparer);

	/// <param name="tabs">Holds the panes the context follows and the commands show.</param>
	/// <param name="documents">
	/// Numbers the text of the documents, which the version of a diagnostics answer names.
	/// </param>
	/// <param name="servers">
	/// Holds the diagnostics of the files that no tab shows and the providers of the workspace symbols.
	/// </param>
	/// <param name="reviews">Shows a proposed change to the user.</param>
	/// <param name="rootFolderPath">The open folder, which bounds the paths of the commands.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread.</param>
	internal SampleEditorContext(
		SampleTabs tabs,
		SampleDocuments documents,
		SampleServerSet servers,
		SampleReviews reviews,
		string rootFolderPath,
		IUiDispatcher dispatcher
	)
	{
		_tabs = tabs;
		_documents = documents;
		_servers = servers;
		_reviews = reviews;
		_rootFolderPath = LocalPath.Normalize(rootFolderPath);

		// The commands leave out a document outside the open folder, so the context service has no second rule for it.
		Service = new EditorContextService(dispatcher, _diagnostics);

		_tabs.TabsChanged += (_, _) => Synchronize();
		_tabs.ActivePaneChanged += (_, _) => Synchronize();

		Synchronize();
	}

	/// <summary>Reads the context of the open documents and announces when it changed.</summary>
	internal EditorContextService Service { get; }

	/// <summary>
	/// The runner that runs the editor command of an id, which the command set sets once the runner exists.
	/// </summary>
	internal CommandRunner? Runner { get; set; }

	/// <summary>The ids that <c>editor.runCommand</c> runs, which the approval of that one command covers.</summary>
	internal static IReadOnlyCollection<string> RunnableByAgents => s_runnableByAgents;

	internal IReadOnlyList<CommandDescriptor> CreateCommands()
	{
		var hooks = new EditorCommandHooks
		{
			OpenDocumentAsync = OpenDocumentAsync,
			RunCommandAsync = RunEditorCommandAsync,
			ReadTextAsync = ReadTextAsync,
			GetDocumentVersionAsync = GetDocumentVersionAsync,
			GetDiagnosticsAsync = ReadDiagnosticsAsync,
			GetWorkspaceDiagnosticsAsync = ReadWorkspaceDiagnosticsAsync,
			GetDocumentSymbolProvider = GetDocumentSymbolProvider,
			GetWorkspaceSymbolProviders = () => _servers.WorkspaceSymbolProviders,
			ReviewChangeAsync = _reviews.ReviewChangeAsync,
		};

		return EditorCommandFactory.CreateCommands(
			context: Service,
			hooks,
			identityPolicy: SampleDocuments.IdentityPolicy,
			options: new EditorCommandOptions { WorkspaceRootFolderPaths = [_rootFolderPath] }
		);
	}

	public void Dispose()
	{
		foreach (DocumentUri uri in _attached.Keys.ToList())
			Release(uri);

		Service.Dispose();
		_diagnostics.Dispose();

		foreach (EditorContextDocument document in _contextDocuments.Values)
			document.Dispose();

		_contextDocuments.Clear();
	}

	private async Task<CodeEditor?> OpenDocumentAsync(DocumentUri uri, CancellationToken cancellationToken)
	{
		// The text of a URI that is neither a file nor an untitled document is no path, so it is never handed to the file system.
		if (SampleDocuments.DocumentIdOf(uri) is not { } path)
			return null;

		// A path that names no file would open as a new empty document, which an agent that mistyped a name does not mean.
		if (!SampleDocuments.IsUntitled(path) && !File.Exists(path))
			return null;

		try
		{
			SamplePane pane = await _tabs.OpenAsync(path);

			// The pane may have become visible only now, so its layout runs before a position scrolls it.
			pane.Editor.UpdateLayout();

			return pane.CodeEditor;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	private async Task<bool> RunEditorCommandAsync(string id, CancellationToken cancellationToken)
	{
		CommandRunner runner = Runner ?? throw new CommandUnavailableException("The commands are not ready yet.");

		if (
			!s_runnableByAgents.Contains(id)
			|| !runner.Catalog.TryGetDescriptor(id, out CommandDescriptor? descriptor)
			|| descriptor.Kind != CommandKind.Action
		)
		{
			return false;
		}

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest(id), cancellationToken);

		if (result.Outcome != CommandRunOutcome.Completed)
			throw new CommandUnavailableException(result.Message ?? $"{id} did not complete.");

		return true;
	}

	// One pane stands for each open document, so a split that shows a document twice lists it once.
	private void Synchronize()
	{
		List<SamplePane> chosen = [];

		foreach (SamplePane pane in _tabs.Panes)
		{
			int index = chosen.FindIndex(other => SampleDocuments.PathComparer.Equals(other.FilePath, pane.FilePath));

			if (index < 0)
				chosen.Add(pane);
			else if (pane == _tabs.ActivePane)
				chosen[index] = pane;
		}

		foreach (SamplePane gone in _contextDocuments.Keys.Where(pane => !chosen.Contains(pane)).ToList())
		{
			_contextDocuments[gone].Dispose();
			_contextDocuments.Remove(gone);
		}

		List<IEditorContextDocument> documents = [];
		HashSet<DocumentUri> open = new(SampleDocuments.UriComparer);

		foreach (SamplePane pane in chosen)
		{
			DocumentUri uri = SampleDocuments.UriOf(pane.FilePath);

			// A rename gives the pane another URI, and a document keeps the URI it was built with.
			if (
				_contextDocuments.TryGetValue(pane, out EditorContextDocument? existing)
				&& !SampleDocuments.UriComparer.Equals(existing.DocumentUri, uri)
			)
			{
				existing.Dispose();
				_contextDocuments.Remove(pane);
			}

			if (!_contextDocuments.TryGetValue(pane, out EditorContextDocument? document))
			{
				SamplePane captured = pane;

				document = new EditorContextDocument(
					editor: pane.CodeEditor,
					documentUri: uri,
					isActive: () => captured == _tabs.ActivePane,
					languageId: pane.Session.Kind.ToString().ToLowerInvariant(),
					isDirty: () => captured.View.IsDirty
				);

				_contextDocuments[pane] = document;
				pane.Session.LanguageReplaced += (_, _) => Synchronize();
			}

			documents.Add(document);
			open.Add(uri);

			// A language session replaced by a server swap has another controller for the same document.
			DiagnosticsController? controller = pane.Session.Language.Diagnostics;

			if (controller is null)
				continue;

			if (!_attached.TryGetValue(uri, out (DiagnosticsController Controller, EventHandler Stamp) attached) || attached.Controller != controller)
			{
				Release(uri);
				Attach(uri, controller);
			}
		}

		foreach (DocumentUri gone in _attached.Keys.Where(uri => !open.Contains(uri)).ToList())
			Release(gone);

		Service.SetDocuments(documents);
	}

	private void Attach(DocumentUri uri, DiagnosticsController controller)
	{
		EventHandler stamp = (_, _) => _ = StampAsync(uri, controller);

		_diagnostics.Attach(uri, controller);

		controller.Changed += stamp;
		_attached[uri] = (controller, stamp);
	}

	private void Release(DocumentUri uri)
	{
		if (!_attached.Remove(uri, out (DiagnosticsController Controller, EventHandler Stamp) attached))
			return;

		attached.Controller.Changed -= attached.Stamp;
		_diagnostics.Detach(uri);
		_stamps.Remove(uri);
	}

	// A set that a language server pushed names the version of the text it computed the set for, which can be older than the text of the editor
	// while the provider has not mirrored the latest edit, so the stamp is that version.

	// A set that the pull of a local provider produced describes the text of the editor at that moment, and the store numbers the text it holds,
	// so the pending edits are published and the version is read after them.

	// An edit that follows is numbered above the stamp until the controller delivers again.
	private async Task StampAsync(DocumentUri uri, DiagnosticsController controller)
	{
		if (controller.CurrentVersion is { } computedFor)
		{
			_stamps[uri] = computedFor;
			return;
		}

		string path = SampleDocuments.PathOf(uri);

		await _documents.PublishAsync(path);

		if (_attached.ContainsKey(uri) && _documents.GetVersion(path) is { } version)
			_stamps[uri] = version;
	}

	// The text of an open document is the text of its editor, published to the store first, so a change proposed against it is diffed against the
	// text that the store holds. A file that no tab shows is read from disk.
	private async Task<string?> ReadTextAsync(DocumentUri uri, CancellationToken cancellationToken)
	{
		if (SampleDocuments.DocumentIdOf(uri) is not { } path)
			return null;

		if (_tabs.Panes.Find(path) is not null)
			await _documents.PublishAsync(path);

		return _tabs.Panes.ReadText(path);
	}

	// The version of an open document is the one of the store after the pending edits of its editors are published, which is the number that
	// document.read and edit.replaceText answer with.
	private async Task<long?> GetDocumentVersionAsync(DocumentUri uri, CancellationToken cancellationToken)
	{
		if (SampleDocuments.DocumentIdOf(uri) is not { } path || _tabs.Panes.Find(path) is null)
			return null;

		await _documents.PublishAsync(path);

		return _documents.GetVersion(path);
	}

	private Task<DocumentDiagnostics?> ReadDiagnosticsAsync(DocumentUri uri, CancellationToken cancellationToken)
	{
		if (SampleDocuments.DocumentIdOf(uri) is not { } path)
			return Task.FromResult<DocumentDiagnostics?>(null);

		if (_tabs.Panes.Find(path) is { } pane)
			return Task.FromResult<DocumentDiagnostics?>(DescribeOpen(pane));

		// A file that does not exist has no diagnostics to read, and an empty answer would call it clean.
		if (!File.Exists(path))
			return Task.FromResult<DocumentDiagnostics?>(null);

		WorkspaceDiagnostic[] held =
		[
			.. _servers.WorkspaceDiagnostics.Where(file => SampleDocuments.PathComparer.Equals(file.Path, path)).SelectMany(file => file.Diagnostics),
		];

		return Task.FromResult<DocumentDiagnostics?>(DescribeClosed(uri, held));
	}

	private Task<IReadOnlyList<DocumentDiagnostics>> ReadWorkspaceDiagnosticsAsync(CancellationToken cancellationToken)
	{
		List<DocumentDiagnostics> all = [];

		foreach (SamplePane pane in _tabs.Panes.DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer))
			all.Add(DescribeOpen(pane));

		foreach ((string path, IReadOnlyList<WorkspaceDiagnostic> diagnostics) in _servers.WorkspaceDiagnostics)
			all.Add(DescribeClosed(SampleDocuments.UriOf(path), diagnostics));

		return Task.FromResult<IReadOnlyList<DocumentDiagnostics>>(all);
	}

	private DocumentDiagnostics DescribeOpen(SamplePane pane)
	{
		DocumentUri uri = SampleDocuments.UriOf(pane.FilePath);
		long? version = _stamps.TryGetValue(uri, out long stamp) ? stamp : null;

		return new DocumentDiagnostics(
			DocumentUri: uri,
			IsOpen: true,
			version,
			Diagnostics: _diagnostics.GetDiagnostics(uri, TextLineMap.Build(pane.Editor.Text))
		);
	}

	private static DocumentDiagnostics DescribeClosed(DocumentUri uri, IReadOnlyList<WorkspaceDiagnostic> held)
	{
		ContextDiagnostic[] diagnostics =
		[
			.. held.Select(diagnostic => new ContextDiagnostic(
				Severity: diagnostic.Severity,
				Message: diagnostic.Message,
				Code: diagnostic.Code,
				Source: diagnostic.Source,
				Range: diagnostic.Range
			)),
		];

		return new DocumentDiagnostics(DocumentUri: uri, IsOpen: false, Version: null, diagnostics);
	}

	// The provider of a tab is the one its language session uses, which is the language server once it answers the language. A file that no tab shows
	// has no session, so the outline of a file lists only after it is opened.
	private IDocumentSymbolProvider? GetDocumentSymbolProvider(DocumentUri uri) =>
		SampleDocuments.DocumentIdOf(uri) is { } path ? _tabs.Panes.Find(path)?.Session.Features.DocumentSymbols : null;
}
