using System.Diagnostics.CodeAnalysis;
using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Documents.Views.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using Nickelony.CodeKit.Documents.Views.Avalonia;
#else
using Nickelony.CodeKit.Documents.Views.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Keeps the document store of the sample: it opens, saves, reloads, edits, moves and deletes the files
/// through a <see cref="DocumentViewCoordinator"/> over a <see cref="DocumentStore"/>.
/// </summary>
/// <remarks>
/// The coordinator keeps every view of a document in step with the store, so a reload,
/// a language-server edit or the edit of another view reaches an editor through its <see cref="IDocumentView"/>.
/// <see cref="Reloader"/> watches the folder and calls back into this type for each reload and conflict, and a deletion
/// moves the file into the trash folder of <see cref="TrashDocumentFileSystem"/>.
/// </remarks>
internal sealed class SampleDocuments : IAsyncDisposable
{
	private const string UntitledPrefix = "untitled:";

	// One options value serves the store, the file system and the coordinator, so the path comparison cannot drift between them.

	private readonly DocumentStore _store;
	private readonly TrashDocumentFileSystem _trash;
	private readonly DocumentViewCoordinator _coordinator;
	private readonly WorkspaceEditApplier _applier;
	private readonly Action<Action> _runOnUiThread;

	/// <param name="trashFolderPath">The folder that receives the deleted files and folders.</param>
	/// <param name="dispatcher">
	/// Runs the actions that touch an editor on the UI thread, where the coordinator reaches its views.
	/// </param>
	/// <param name="runOnUiThread">
	/// Runs an action on the UI thread, where the callers of the events touch the editors.
	/// </param>
	/// <param name="watcherFactory">
	/// Creates the file watcher of <see cref="Reloader"/>, or <see langword="null"/> for the default watcher.
	/// </param>
	/// <param name="ignoredFolderPath">
	/// The normalized folder whose changes <see cref="Reloader"/> leaves out, or <see langword="null"/> for none.
	/// </param>
	/// <param name="logger">
	/// Receives what the watchers of <see cref="Reloader"/> log, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleDocuments(
		string trashFolderPath,
		IUiDispatcher dispatcher,
		Action<Action> runOnUiThread,
		FileWatcherFactory? watcherFactory = null,
		string? ignoredFolderPath = null,
		ILogger? logger = null
	)
	{
		_trash = new TrashDocumentFileSystem(new LocalDocumentFileSystem(), trashFolderPath);
		_store = new DocumentStore(_trash, Options);
		_coordinator = new DocumentViewCoordinator(_store, dispatcher);
		_coordinator.AttachedDocumentChanged += (_, _) => DocumentChanged?.Invoke(this, EventArgs.Empty);

		Undo = new DocumentHistoryTracker(_coordinator);

		// An edit that names a missing file is an issue, so a save never brings the file into existence.
		_applier = new WorkspaceEditApplier(
			_coordinator,

			new WorkspaceEditApplierOptions
			{
				OpenOptions = SampleEncodings.OpenOptions with { CreateIfMissing = false },
				SaveUnattachedDocuments = true,
				CloseSavedOpenedDocuments = true,
				ConfirmAnnotatedEditAsync = (groups, cancellationToken) => ConfirmAnnotatedEditAsync(groups, cancellationToken),
				Histories = Undo,
			}
		);

		_runOnUiThread = runOnUiThread;

		// A conflict means the editor holds unsaved text that the changed file contradicts: the sample writes the editor text over the file.
		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			coordinator: _coordinator,
			dispatcher,
			decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(DocumentConflictResolutionMode.ResolveWithLogical),

			reportHooks: new DocumentViewReloadReportHooks
			{
				ReportReloadFailureAsync = (result, _) => ReportAsync($"Reload failed: {result.Outcome}"),
				ReportReloadedAsync = ReportReloadedAsync,
				ReportResolutionAsync = ReportResolutionAsync,
				ReportPassFaultAsync = (exception, _) => ReportAsync($"Reload failed: {exception.Message}"),
			}
		);

		Reloader = new SampleFileReloader(documents: _store, hooks, ReportAsync, watcherFactory, ignoredFolderPath, logger);
		Reloader.FilesChanged += (_, _) => _runOnUiThread(() => FilesChanged?.Invoke(this, EventArgs.Empty));
	}

	/// <summary>
	/// Keeps the undo history of each document that a view shows, in a tracker that the other contexts
	/// of the workbench share.
	/// </summary>
	internal DocumentHistoryTracker Undo { get; }

	/// <summary>Watches the files and reloads the documents whose files change on disk.</summary>
	internal SampleFileReloader Reloader { get; }

	/// <summary>
	/// The coordinator of the store and its views, which the file operations of the explorer follow
	/// the documents through.
	/// </summary>
	internal IDocumentViewCoordinator Coordinator => _coordinator;

	/// <summary>
	/// The policy that decides which spellings of a document URI name one document, which every component
	/// of the sample shares.
	/// </summary>
	internal static DocumentIdentityPolicy IdentityPolicy { get; } = new();

	/// <summary>The options that the store and the reloader share.</summary>
	internal static DocumentStoreOptions Options { get; } = new() { IdentityPolicy = IdentityPolicy };

	/// <summary>
	/// The case rule of the local paths, for the members that compare paths, such as the file list
	/// and the workspace state.
	/// </summary>
	internal static LocalPathComparisonPolicy PathComparison => IdentityPolicy.DefaultPathComparison;

	/// <summary>The comparison that decides whether two paths name one document.</summary>
	internal static StringComparer PathComparer => PathComparison.Comparer;

	/// <summary>The comparison that decides whether two document URIs name one document.</summary>
	internal static DocumentUriComparer UriComparer => IdentityPolicy.Comparer;

	/// <summary>
	/// Names a document by its URI: the document of a file by its path, an untitled document by the text of its URI.
	/// </summary>
	internal static DocumentUri UriOf(string documentId)
	{
		return IsUntitled(documentId) && DocumentUri.TryParse(documentId, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? untitled)
			? untitled
			: DocumentUri.FromLocalPath(documentId);
	}

	/// <summary>The local path of a store document, or the text of its URI for a document without a file.</summary>
	internal static string PathOf(DocumentUri documentUri) => documentUri.LocalPath ?? documentUri.ToString();

	/// <summary>
	/// The path of a file or the text of an untitled URI, which identifies the document in the store, or <see langword="null"/> for any
	/// other scheme.
	/// </summary>
	/// <remarks>A URI of any other scheme names nothing the sample owns, and its text is never a path.</remarks>
	internal static string? DocumentIdOf(DocumentUri documentUri)
	{
		if (documentUri.LocalPath is { } path)
			return path;

		string text = documentUri.ToString();

		return IsUntitled(text) ? text : null;
	}

	/// <summary>
	/// Whether the identity of a document is the URI of an untitled document and not the path of a file.
	/// </summary>
	internal static bool IsUntitled(string documentId) => documentId.StartsWith(UntitledPrefix, StringComparison.Ordinal);

	/// <summary>The name a tab shows for a document: the file name, or the name of an untitled document.</summary>
	internal static string DisplayNameOf(string documentId) =>
		IsUntitled(documentId) ? Uri.UnescapeDataString(documentId[UntitledPrefix.Length..]) : Path.GetFileName(documentId);

	/// <summary>
	/// Raised on the UI thread after the text, the identity or the views of a document changed, for example when a view
	/// published its text.
	/// </summary>
	internal event EventHandler? DocumentChanged;

	/// <summary>
	/// Raised on the UI thread with the path and the text of a file whose change on disk replaced the editor text.
	/// </summary>
	internal event EventHandler<DiskTextAppliedEventArgs>? DiskTextApplied;

	/// <summary>
	/// Raised on the UI thread, inside the reload pass, after a write of another program replaced the text
	/// of an open document, with the text it held before.
	/// </summary>
	internal event EventHandler<OutsideWriteAppliedEventArgs>? OutsideWriteApplied;

	/// <summary>
	/// Raised on the UI thread with a one-line message about a change on disk that the sample handled.
	/// </summary>
	internal event EventHandler<StatusChangedEventArgs>? StatusChanged;

	/// <summary>Raised on the UI thread after files changed, appeared or disappeared in the watched folder.</summary>
	internal event EventHandler? FilesChanged;

	/// <summary>
	/// Opens a file in the store and returns its text; a missing file opens as a new,
	/// empty document that a save creates.
	/// </summary>
	/// <param name="path">The file to open.</param>
	/// <param name="encoding">
	/// The one encoding to read the file with, or <see langword="null"/> to try
	/// the candidates of <see cref="SampleEncodings"/>; a file that the store tracks already keeps the encoding
	/// it was read with.
	/// </param>
	/// <exception cref="IOException">
	/// The store could not open the file; the message starts with the outcome and the failure code,
	/// then names the path.
	/// </exception>
	internal async Task<string> OpenAsync(string path, TextEncoding? encoding = null)
	{
		DocumentOpenOptions options = encoding is { } only
			? SampleEncodings.OpenOptions with
			{
				NoBomEncodings = [only],
			}
			: SampleEncodings.OpenOptions;

		DocumentViewCoordinatorOpenResult result = await _coordinator.OpenAsync(path, options);

		if (result.Snapshot is { } snapshot)
			return snapshot.Content;

		string? code = (result.Failure ?? result.StoreResult?.Failure)?.Code;

		// The outcome and the code come first, because a long path would push them out of the status line.
		throw new IOException($"{result.Outcome}{(code is null ? string.Empty : $" ({code})")}: the store could not open {path}.");
	}

	/// <summary>
	/// Starts a review of proposed texts for open documents, which accepts a hunk through the coordinator
	/// so every view follows.
	/// </summary>
	/// <param name="proposals">The document id and the whole proposed text of each document to review.</param>
	/// <returns>
	/// The review, or the state that stopped it: a document the store does not track, one that no view shows, or one
	/// whose view holds edits it cannot publish.
	/// </returns>
	/// <exception cref="ArgumentException">The list is empty, or a document appears twice.</exception>
	internal Task<ChangeReviewStartResult> StartReviewAsync(IEnumerable<(string Path, string Text)> proposals) =>
		ChangeReviewSession.StartAsync(_coordinator, proposals.Select(proposal => new ChangeProposal(UriOf(proposal.Path), proposal.Text)));

	/// <summary>
	/// Starts a review of a change that an open document holds already, which rejecting a hunk takes
	/// back through the coordinator.
	/// </summary>
	/// <param name="documentUri">The document that holds the change.</param>
	/// <param name="beforeText">The text the document held before the change.</param>
	/// <returns>
	/// The review, or the state that stopped it: a document the store does not track, one that no view shows, or one
	/// whose view holds edits it cannot publish.
	/// </returns>
	internal Task<ChangeReviewStartResult> StartAppliedReviewAsync(DocumentUri documentUri, string beforeText) =>
		ChangeReviewSession.StartAppliedAsync(_coordinator, [new AppliedChange(documentUri, beforeText)]);

	/// <summary>Creates an untitled document in the store and returns its identity, the text of its URI.</summary>
	/// <exception cref="IOException">The store could not create the document.</exception>
	internal string CreateUntitled()
	{
		DocumentOpenResult created = _store.CreateUntitled(string.Empty, SampleEncodings.OpenOptions);

		return created.Snapshot is { } snapshot
			? snapshot.DocumentUri.ToString()
			: throw new IOException($"{created.Outcome}: the store could not create an untitled document.");
	}

	/// <summary>
	/// Attaches a view of an editor to a document, so the coordinator keeps the two in step; one document takes
	/// any number of views.
	/// </summary>
	/// <param name="documentId">
	/// The path of the file, which the store opens when it does not track it yet, or the URI of an untitled document.
	/// </param>
	/// <param name="view">The view to attach.</param>
	/// <remarks>
	/// Call it on the UI thread.
	/// </remarks>
	internal async Task AttachAsync(string documentId, IDocumentView view)
	{
		DocumentViewCoordinatorOpenResult result = IsUntitled(documentId)
			? await _coordinator.AttachViewAsync(UriOf(documentId), view)
			: await _coordinator.OpenWithViewAsync(documentId, view, SampleEncodings.OpenOptions);

		if (!result.Succeeded)
			throw new IOException($"The view of {documentId} could not be attached: {result.Outcome}.");
	}

	/// <summary>
	/// Records the changes of an attached editor in the undo history of its document, and routes the undo gestures
	/// of the editor to it.
	/// </summary>
	/// <param name="view">The view, which is attached to its document already.</param>
	/// <returns>The recorder, which the caller disposes before it detaches the view.</returns>
	internal EditorUndoRecorder RecordUndo(EditorDocumentView view) => new(view, Undo);

	/// <summary>
	/// Detaches a view, which leaves the document in the store, so a tab opened again shows the same text.
	/// </summary>
	internal void Detach(IDocumentView view)
	{
		_coordinator.DetachView(view);

		// The views of the sample complete their close inside the call, so the result is read at once and a fault of the close propagates.
		ValueTask close = view.CloseAsync();

		if (!close.IsCompleted)
			throw new InvalidOperationException($"The view {view.ViewId} did not close inside the call.");

		close.GetAwaiter().GetResult();
	}

	/// <summary>
	/// Whether the coordinator still tracks a view; a delete of a document closes and detaches its views.
	/// </summary>
	internal bool IsViewAttached(IDocumentView view) => _coordinator.IsViewAttached(view);

	/// <summary>
	/// Mirrors each document that a view shows to a language server, once however many views show it.
	/// </summary>
	/// <param name="server">The language server that receives the documents.</param>
	/// <param name="includes">Decides by URI whether the server takes a document.</param>
	/// <remarks>
	/// Call it on the UI thread, and dispose the result before the server.
	/// </remarks>
	internal DocumentSynchronizer SynchronizeServer(IDocumentSynchronizationTarget server, Func<DocumentUri, bool> includes) =>
		new(_coordinator, server, includes);

	/// <summary>
	/// Counts the documents that at least one view shows and that a predicate takes, such as the documents
	/// a server mirrors.
	/// </summary>
	/// <param name="includes">Decides by URI whether a document counts.</param>
	/// <remarks>
	/// The count reads the list a host reads after it subscribes to the change event, so it includes a document
	/// whose open the event has not raised yet.
	/// </remarks>
	internal int CountViewedDocuments(Func<DocumentUri, bool> includes) =>
		_coordinator.AttachedDocuments.Count(snapshot => includes(snapshot.DocumentUri));

	/// <summary>Whether the store has unsaved changes of a file.</summary>
	internal bool IsDirty(string path) => _store.TryGetSnapshot(UriOf(path), out DocumentSnapshot? snapshot) && snapshot.IsDirty;

	/// <summary>The version the store holds of a file, when it tracks the file.</summary>
	internal bool TryGetVersion(string path, out long version)
	{
		if (_store.TryGetSnapshot(UriOf(path), out DocumentSnapshot? snapshot))
		{
			version = snapshot.Version;
			return true;
		}

		version = 0;
		return false;
	}

	/// <summary>
	/// The version the store holds of a file, or <see langword="null"/> when it does not track the file.
	/// </summary>
	internal long? GetVersion(string path) => TryGetVersion(path, out long version) ? version : null;

	/// <summary>
	/// Has every view of a file publish the text it holds back, so the store holds the text the user sees.
	/// </summary>
	internal async Task<bool> PublishAsync(string path) =>
		(await _coordinator.PublishPendingEditsAsync(UriOf(path))).ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Synchronized;

	/// <summary>
	/// Makes the editor text the logical content of the file and writes it, and returns the text it wrote,
	/// or <see langword="null"/> when the write failed.
	/// </summary>
	/// <remarks>
	/// Call it on the UI thread. The written text can differ from what an editor showed before the call,
	/// because the views merge another view's change when they publish.
	/// </remarks>
	internal async Task<string?> SaveTextAsync(string path)
	{
		DocumentSaveResult? saved = await SaveAsync(path);
		return saved is { Outcome: DocumentSaveOutcome.Saved, Snapshot: { } written } ? written.Content : null;
	}

	/// <summary>
	/// Makes the editor text the logical content of the file and writes it, in another encoding when the format
	/// names one.
	/// </summary>
	/// <param name="path">The file to write.</param>
	/// <param name="format">
	/// The encoding and the byte-order mark to write with, or <see langword="null"/> to keep those of the document.
	/// </param>
	/// <returns>
	/// The save result, or <see langword="null"/> when a view held back its text, the document is not tracked
	/// or the store refused the format.
	/// </returns>
	/// <remarks>
	/// Call it on the UI thread. A format reaches the document through a replacement, so a write that fails,
	/// for example because the text holds a character the encoding cannot represent, leaves the document
	/// with the format it had, and the file as it was.
	/// </remarks>
	internal async Task<DocumentSaveResult?> SaveAsync(string path, TextFileFormat? format = null)
	{
		DocumentViewCoordinatorPublicationResult published = await _coordinator.PublishPendingEditsAsync(UriOf(path));

		if (published.Snapshot is not { } current)
			return null;

		TextFileFormat previous = current.FileFormat;

		if (format is { } chosen)
		{
			var target = previous with { Encoding = chosen.Encoding, HasBom = chosen.HasBom };

			DocumentMutationResult? replaced = await ReplaceAsync(new DocumentReplaceRequest(current.Identity, current.Content, target));

			if (replaced is not { Applied: true, Snapshot: { } changed })
				return null;

			current = changed;
		}

		// The reload of the file watcher or another save can hold the document at this moment, so the save waits for it. Another save of the
		// same version leaves the text as it is and the file with a new stamp.
		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await DocumentOperationRetry.WhileInProgressAsync(
			token =>
			{
				DocumentSnapshot known = _store.TryGetSnapshot(UriOf(path), out DocumentSnapshot? latest) && latest.Identity == current.Identity ? latest : current;
				return _coordinator.SaveAsync(new DocumentSaveRequest(current.Identity, known.OnDiskStamp), token);
			},

			result => result.StoreResult is { Outcome: DocumentSaveOutcome.OperationInProgress }
		);

		if (
			format is not null
			&& saved.StoreResult?.Outcome != DocumentSaveOutcome.Saved
			&& (saved.StoreResult?.Snapshot ?? saved.BlockedSnapshot) is { } kept
		)
		{
			_ = await ReplaceAsync(new DocumentReplaceRequest(kept.Identity, kept.Content, previous));
		}

		return saved.StoreResult;
	}

	/// <summary>
	/// Writes a document to a new file after the views published the text they hold, and the document,
	/// with every view of it, takes that file.
	/// </summary>
	/// <param name="documentId">The path or the untitled URI of the document to save.</param>
	/// <param name="newPath">The file to write, which must not exist.</param>
	/// <returns>
	/// The save-as result, or <see langword="null"/> when a view held back its text or the document is not tracked.
	/// </returns>
	/// <remarks>
	/// Call it on the UI thread. An untitled document keeps its <see cref="DocumentKey"/>, so every view
	/// of it follows the file, and the new file raises <see cref="FilesChanged"/>.
	/// </remarks>
	internal async Task<DocumentSaveAsResult?> SaveAsAsync(string documentId, string newPath)
	{
		DocumentViewCoordinatorPublicationResult published = await _coordinator.PublishPendingEditsAsync(UriOf(documentId));

		if (published.Snapshot is not { } current)
			return null;

		DocumentSaveAsResult saved = await SaveAsAsync(current.OnDiskStamp);

		// A file that changed on disk before the watcher reloaded it is a conflict for the stamp of the request, although the save-as only reads the
		// text of the document and leaves that file alone. The stamp the store observed is the file as it is now, so one retry writes the text.
		if (saved is { Outcome: DocumentSaveAsOutcome.ExternalFileConflict, ObservedOnDiskStamp: { } observed })
			saved = await SaveAsAsync(observed);

		// The new file is in the folder before the watcher reports it, so the explorer can show and select it at once.
		if (saved.Outcome == DocumentSaveAsOutcome.SavedAs)
			FilesChanged?.Invoke(this, EventArgs.Empty);

		return saved;

		async Task<DocumentSaveAsResult> SaveAsAsync(FileStamp expected)
		{
			DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> result = await DocumentOperationRetry.WhileInProgressAsync(
				token => _coordinator.SaveAsAsync(new DocumentSaveAsRequest(current.Identity, expected, newPath), token),
				result => result.StoreResult.Outcome == DocumentSaveAsOutcome.OperationInProgress
			);

			return result.StoreResult;
		}
	}

	/// <summary>
	/// Reads a file again with an encoding, in every view of it, after the views published the text they hold.
	/// </summary>
	/// <returns>
	/// The reload result, or <see langword="null"/> when a view held back its text or the document is not tracked.
	/// </returns>
	/// <remarks>
	/// Call it on the UI thread. The store reports <see cref="DocumentReloadOutcome.UnsavedChanges"/> for a document
	/// with unsaved changes, which the caller settles by saving or reverting before it asks again.
	/// </remarks>
	internal async Task<DocumentReloadResult?> ReopenAsync(string path, TextEncoding encoding)
	{
		DocumentViewCoordinatorPublicationResult published = await _coordinator.PublishPendingEditsAsync(UriOf(path));

		if (published.Snapshot is not { } current)
			return null;

		// A document without unsaved changes has its text in the file, so the reload takes whatever version another reload brought.
		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reloaded = await DocumentOperationRetry.WhileInProgressAsync(
			token => _coordinator.ReloadAsync(new DocumentReloadRequest(FindLatest(current).Identity, encoding), token),
			result => result.StoreResult is { Outcome: DocumentReloadOutcome.OperationInProgress or DocumentReloadOutcome.StaleVersion }
		);

		return reloaded.StoreResult;
	}

	/// <summary>
	/// Reads the format of a tracked document: its encoding, byte-order mark and line terminator style.
	/// </summary>
	/// <returns>Whether the store tracks the file.</returns>
	internal bool TryGetFormat(string path, out TextFileFormat format)
	{
		bool tracked = _store.TryGetSnapshot(UriOf(path), out DocumentSnapshot? snapshot);
		format = tracked ? snapshot!.FileFormat : default;

		return tracked;
	}

	/// <summary>Replaces the unsaved text of a file with the text on disk, in every view of it.</summary>
	internal async Task<bool> RevertAsync(string path)
	{
		if (!_store.TryGetSnapshot(UriOf(path), out DocumentSnapshot? current))
			return false;

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await DocumentOperationRetry.WhileInProgressAsync(
			token => _coordinator.DiscardAsync(new DocumentDiscardRequest(current.Identity), token),
			result => result.StoreResult.Outcome == DocumentMutationOutcome.OperationInProgress
		);

		return discarded.StoreResult.Applied;
	}

	/// <summary>
	/// The question that an edit with a change annotation that needs confirmation asks the user; the window replaces
	/// it with a dialog, and it accepts until then.
	/// </summary>
	internal Func<IReadOnlyList<ChangeAnnotationGroup>, CancellationToken, Task<bool>> ConfirmAnnotatedEditAsync { get; set; } =
		static (_, _) => Task.FromResult(true);

	/// <summary>
	/// Applies the edits of a language server to the documents they name and keeps every view in step.
	/// </summary>
	/// <param name="edit">The edits of the language server.</param>
	/// <returns>The number of documents the edit changed.</returns>
	/// <exception cref="SampleEditDeclinedException">The user declined the confirmation that the edit asks for.</exception>
	/// <exception cref="InvalidOperationException">
	/// The edit cannot be applied as asked, or the store refused a replacement.
	/// </exception>
	/// <remarks>
	/// The applier opens a document that no view shows and saves each one the edit changed, so the edit does not leave
	/// a change nobody can see, and it closes the ones it opened and saved, so the store does not keep their text.
	/// A document that the coordinator reports a view of keeps its edited text unsaved. An edit with a plan issue,
	/// such as an invalid range or a view that did not publish its text, changes nothing; a replacement that fails
	/// keeps the documents replaced before it. The file operations of an edit run in order, and the first
	/// one that fails ends the edit and keeps the steps before it.
	/// </remarks>
	internal async Task<int> ApplyEditAsync(WorkspaceEdit edit)
	{
		WorkspaceEditApplyResult applied = await _applier.ApplyAsync(edit);

		if (applied.Outcome == WorkspaceEditApplyOutcome.NotConfirmed)
			throw new SampleEditDeclinedException();

		if (!applied.Succeeded)
			throw new InvalidOperationException(DescribeFailure(applied));

		return applied.Replacement?.ChangedDocumentUris.Count ?? 0;
	}

	// One outcome of the apply names each way it ends, a cancellation included, so the sample reads no detail member to find which.
	private string DescribeFailure(WorkspaceEditApplyResult applied)
	{
		switch (applied.Outcome)
		{
			case WorkspaceEditApplyOutcome.ResourceOperationFailed:
				return $"A file operation of the edit failed and ended it: {applied.Failure?.Message}";

			case WorkspaceEditApplyOutcome.PlanRefused:
				WorkspaceEditPlanIssue issue = applied.Plan.Issues[0];
				return $"The edit cannot be applied: {issue.Kind} in {Path.GetFileName(PathOf(issue.DocumentUri))}.";

			case WorkspaceEditApplyOutcome.PartiallyApplied:
				return $"The edit was applied to {applied.Replacement?.ChangedDocumentUris.Count ?? 0} document(s) only: {applied.Failure?.Message}";

			default:
				return $"The edit did not apply: {applied.Outcome}.";
		}
	}

	/// <summary>
	/// Stops tracking a document; one that a view shows or that has unsaved changes stays tracked,
	/// and so does one that is not tracked.
	/// </summary>
	/// <remarks>
	/// An untitled document whose last tab closed is dropped from the store, so its name is free for the next one.
	/// </remarks>
	internal async Task CloseAsync(string documentId)
	{
		if (!_store.TryGetSnapshot(UriOf(documentId), out DocumentSnapshot? current))
			return;

		// The store closes no document with unsaved changes, so the close takes whatever version a reload brought.
		_ = await DocumentOperationRetry.WhileInProgressAsync(
			token => _coordinator.CloseAsync(new DocumentCloseRequest(FindLatest(current).Identity), token),
			result => result.StoreResult is { Outcome: DocumentCloseOutcome.OperationInProgress or DocumentCloseOutcome.StaleVersion }
		);
	}

	/// <summary>Takes the place in the trash of the file or folder that a delete moved from a path.</summary>
	/// <param name="path">The path the item was deleted from.</param>
	/// <param name="trashedPath">
	/// The path of the item in the trash when the call returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="false"/> when no delete of the path is on record, or its place was taken already.
	/// </returns>
	internal bool TryTakeTrashedPath(string path, [NotNullWhen(true)] out string? trashedPath) => _trash.TryTakeTrashedPath(path, out trashedPath);

	/// <summary>
	/// Moves a file into the trash; a view with unpublished edits blocks it, and the coordinator closes the views
	/// of a deleted file.
	/// </summary>
	internal async Task<string> DeleteFileAsync(string path)
	{
		await OpenAsync(path);

		if (!_store.TryGetSnapshot(UriOf(path), out DocumentSnapshot? current))
			return "DocumentNotFound";

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await DocumentOperationRetry.WhileInProgressAsync(
			token => _coordinator.DeleteAsync(new DocumentDeleteRequest(current.Identity, current.OnDiskStamp), token),
			result => result.StoreResult is { Outcome: DocumentDeleteOutcome.OperationInProgress }
		);

		return deleted.StoreResult?.Outcome.ToString() ?? $"Blocked by {Describe(deleted.ViewSynchronization)}";
	}

	/// <summary>Moves a folder into the trash; a view with unpublished edits inside it blocks it.</summary>
	internal async Task<string> DeleteFolderAsync(string path)
	{
		DocumentFolderDeleteRequest request = new(path)
		{
			ExpectedDocuments = [.. _store.GetSnapshotsUnderFolder(path).Select(document => document.Identity)],
		};

		DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult> deleted = await DocumentOperationRetry.WhileInProgressAsync(
			token => _coordinator.DeleteFolderAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentFolderDeleteOutcome.OperationInProgress }
		);

		return deleted.StoreResult?.Outcome.ToString() ?? $"Blocked by {Describe(deleted.ViewSynchronization)}";
	}

	public async ValueTask DisposeAsync()
	{
		// The reloads stop first, so no pass reaches a coordinator that is already disposed.
		await Reloader.DisposeAsync();

		Undo.Dispose();

		await _coordinator.DisposeAsync();
		await _store.DisposeAsync();
	}

	private DocumentSnapshot FindLatest(DocumentSnapshot document) =>
		_store.GetSnapshots().FirstOrDefault(latest => latest.DocumentKey == document.DocumentKey) ?? document;

	private async Task<DocumentMutationResult?> ReplaceAsync(DocumentReplaceRequest request)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await DocumentOperationRetry.WhileInProgressAsync(
			token => _coordinator.ReplaceAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentMutationOutcome.OperationInProgress }
		);

		return replaced.StoreResult;
	}

	private static string Describe(DocumentViewSynchronizationResult synchronization) =>
		string.Join(", ", synchronization.Issues.Select(issue => issue.ViewId));

	// The callback runs on the UI thread inside the reload pass, so it only tells the review and the editors and returns. The editors learn
	// the disk text through a post, so a handler that calls back into the workbench does not run inside the pass.
	private Task ReportReloadedAsync(DocumentSnapshot before, DocumentSnapshot after, CancellationToken cancellationToken)
	{
		OutsideWriteApplied?.Invoke(this, new OutsideWriteAppliedEventArgs(after.DocumentUri, before.Content));

		string path = PathOf(after.DocumentUri);
		string text = after.Content;

		_runOnUiThread(() => DiskTextApplied?.Invoke(this, new DiskTextAppliedEventArgs(path, text)));

		return Task.CompletedTask;
	}

	// The sample tells the user when the editor text replaced the file. An unresolved answer reaches the failure report as the conflict.
	private Task ReportResolutionAsync(DocumentConflictResolutionResult resolution, CancellationToken cancellationToken)
	{
		if (resolution.Outcome != DocumentConflictResolutionOutcome.ResolvedWithLogical)
			return Task.CompletedTask;

		string name = Path.GetFileName(PathOf(resolution.RequestedIdentity.DocumentUri));

		return ReportAsync($"{name} changed on disk while it had unsaved edits; the editor text replaced the file.");
	}

	private Task ReportAsync(string message)
	{
		_runOnUiThread(() => StatusChanged?.Invoke(this, new StatusChangedEventArgs(message)));
		return Task.CompletedTask;
	}
}
