using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Drafts;

/// <summary>Keeps the draft of every document with unsaved changes current, so a crash loses no typing.</summary>
/// <remarks>
/// <para>
/// A change of an attached document arms a timer
/// for that document, and a quiet period of <see cref="DocumentDraftSynchronizerOptions.WriteDelay"/> writes its draft,
/// so a burst of typing writes once. A save, a close that leaves the document clean or untracked, and a change
/// that returns the document to its saved text delete the draft at once. The synchronizer writes what the store holds
/// after the views published their pending edits, and it never touches the document or its file.
/// </para>
/// <para>
/// Create it on the thread of the dispatcher and keep it for the life of the coordinator.
/// <see cref="Dispose"/> stops recording and deletes nothing, so the drafts of a normal exit stay for the next start;
/// a host that wants them gone deletes them through the store.
/// </para>
/// </remarks>
public sealed class DocumentDraftSynchronizer : IDisposable
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentDraftStore _drafts;
	private readonly IUiDispatcher _dispatcher;
	private readonly TimeSpan _writeDelay;
	private readonly object _syncRoot = new();
	private readonly Dictionary<DocumentUri, IDisposable> _pending;
	private readonly SemaphoreSlim _serial = new(1, 1);
	private readonly CancellationTokenSource _lifetime = new();

	private bool _isDisposed;

	/// <param name="coordinator">The coordinator whose attached documents the synchronizer follows.</param>
	/// <param name="drafts">The store that holds the drafts.</param>
	/// <param name="dispatcher">The dispatcher whose thread runs the timers.</param>
	/// <param name="options">
	/// The delay choice, or <see langword="null"/> for <see cref="DocumentDraftSynchronizerOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/>, <paramref name="drafts"/> or <paramref name="dispatcher"/>
	/// is <see langword="null"/>.
	/// </exception>
	public DocumentDraftSynchronizer(
		IDocumentViewCoordinator coordinator,
		DocumentDraftStore drafts,
		IUiDispatcher dispatcher,
		DocumentDraftSynchronizerOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(drafts);
		ArgumentNullException.ThrowIfNull(dispatcher);

		_coordinator = coordinator;
		_drafts = drafts;
		_dispatcher = dispatcher;
		_writeDelay = (options ?? DocumentDraftSynchronizerOptions.Default).WriteDelay;
		_pending = new Dictionary<DocumentUri, IDisposable>(coordinator.Documents.Options.DocumentIdentity.Comparer);

		coordinator.AttachedDocumentChanged += HandleAttachedDocumentChanged;

		// The event first and the list second: a document that opens in between is seen twice and never missed.
		foreach (DocumentSnapshot snapshot in coordinator.AttachedDocuments.Where(static snapshot => snapshot.IsDirty))
			Arm(snapshot.DocumentUri, _writeDelay);
	}

	/// <summary>Raised on a thread of the pool after a draft could not be written or deleted.</summary>
	public event EventHandler<DraftFailedEventArgs>? DraftFailed;

	/// <summary>Brings every draft in line with its document now, without waiting for the quiet period.</summary>
	/// <param name="cancellationToken">A token that can cancel the flush.</param>
	/// <returns>
	/// A task that completes when each document with a pending write
	/// has had its draft written or deleted, and each other attached document with unsaved changes, including the edits
	/// its views hold back, has had its draft written.
	/// </returns>
	/// <remarks>
	/// A host calls it when the window loses the focus and before it closes, so the drafts are as new
	/// as the text. A clean document that has no pending write keeps the draft it has, because the draft may belong
	/// to an earlier run.
	/// </remarks>
	public async Task FlushAsync(CancellationToken cancellationToken = default)
	{
		DocumentUri[] pending;

		lock (_syncRoot)
		{
			pending = [.. _pending.Keys];

			foreach (IDisposable timer in _pending.Values)
				timer.Dispose();

			_pending.Clear();
		}

		var seen = new HashSet<DocumentUri>(pending, _coordinator.Documents.Options.DocumentIdentity.Comparer);

		foreach (DocumentUri documentUri in pending)
			await SyncAsync(documentUri, deletesCleanDocument: true, cancellationToken).ConfigureAwait(false);

		foreach (DocumentSnapshot snapshot in _coordinator.AttachedDocuments)
		{
			if (seen.Add(snapshot.DocumentUri))
				await SyncAsync(snapshot.DocumentUri, deletesCleanDocument: false, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			foreach (IDisposable timer in _pending.Values)
				timer.Dispose();

			_pending.Clear();
		}

		_coordinator.AttachedDocumentChanged -= HandleAttachedDocumentChanged;
		_lifetime.Cancel();
	}

	private void HandleAttachedDocumentChanged(object? sender, AttachedDocumentChangedEventArgs e)
	{
		if (e.OldDocumentUri is { } oldDocumentUri)
			Arm(oldDocumentUri, TimeSpan.Zero);

		DocumentSnapshot snapshot = e.Snapshot;

		// A document that opens clean has no text to keep, and a draft from an earlier run stays until the host restores or deletes it.
		if (e.Kind == AttachedDocumentChangeKind.Opened && !snapshot.IsDirty)
			return;

		bool waits = e.Kind is AttachedDocumentChangeKind.Opened or AttachedDocumentChangeKind.ContentChanged or AttachedDocumentChangeKind.Renamed;

		Arm(snapshot.DocumentUri, waits && snapshot.IsDirty ? _writeDelay : TimeSpan.Zero);
	}

	private void Arm(DocumentUri documentUri, TimeSpan delay)
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			if (_pending.Remove(documentUri, out IDisposable? earlier))
				earlier.Dispose();

			_pending[documentUri] = _dispatcher.Schedule(delay, () => Fire(documentUri));
		}
	}

	private void Fire(DocumentUri documentUri)
	{
		lock (_syncRoot)
		{
			if (_isDisposed || !_pending.Remove(documentUri))
				return;
		}

		_ = SyncAsync(documentUri, deletesCleanDocument: true, _lifetime.Token);
	}

	// Writes the draft of a document that is tracked with unsaved changes and, when asked, deletes the draft of any other. The decision reads the document
	// when the operation runs, after the views published, so a stale event never writes a draft over newer text.
	private async Task SyncAsync(DocumentUri documentUri, bool deletesCleanDocument, CancellationToken cancellationToken)
	{
		try
		{
			await _serial.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		try
		{
			DocumentDraftResult result;

			DocumentSnapshot? snapshot = await ReadDirtySnapshotAsync(documentUri, cancellationToken).ConfigureAwait(false);

			if (snapshot is not null)
				result = await _drafts.WriteAsync(snapshot, cancellationToken).ConfigureAwait(false);
			else if (cancellationToken.IsCancellationRequested || !deletesCleanDocument)
				return;
			else
				result = await _drafts.DeleteAsync(documentUri, cancellationToken).ConfigureAwait(false);

			if (result.Failure is { } failure)
				Report(documentUri, failure);
		}
		catch (ObjectDisposedException)
		{
			// The coordinator or the store stopped first. A stopped store holds no document to judge, so the drafts stay for the next start.
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			Report(documentUri, new DocumentOperationFailure(DocumentOperationFailureCodes.WriteFailed, exception.Message, exception));
		}
		finally
		{
			_ = _serial.Release();
		}
	}

	private void Report(DocumentUri documentUri, DocumentOperationFailure failure)
	{
		EventHandler<DraftFailedEventArgs>? handler = DraftFailed;

		if (handler is null)
			return;

		_ = CallbackContainment.TryRun(
			() => handler(this, new DraftFailedEventArgs(documentUri, failure)),
			// The subscriber is the only receiver of the failure, so a fault of its own has nowhere left to go.
			static _ => { }
		);
	}

	private async Task<DocumentSnapshot?> ReadDirtySnapshotAsync(DocumentUri documentUri, CancellationToken cancellationToken)
	{
		if (!_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? tracked))
			return null;

		if (_coordinator.GetAttachedViews(documentUri).Count > 0)
		{
			DocumentViewCoordinatorPublicationResult published = await _coordinator
				.PublishPendingEditsAsync(documentUri, cancellationToken)
				.ConfigureAwait(false);

			// A view that cannot publish leaves the store with older text, which still beats no draft.
			tracked = published.Snapshot ?? tracked;
		}

		return tracked.IsDirty ? tracked : null;
	}
}
