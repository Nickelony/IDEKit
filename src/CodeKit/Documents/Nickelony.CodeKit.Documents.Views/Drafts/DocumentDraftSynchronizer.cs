using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Drafts;

/// <summary>
/// Keeps the draft of every document with unsaved changes current, so a crash loses at most the typing of the last
/// quiet period.
/// </summary>
/// <remarks>
/// <para>
/// A change of an attached document
/// arms a timer for that document, and a quiet period of <see cref="DocumentDraftSynchronizerOptions.WriteDelay"/>
/// writes its draft, so a burst of typing writes once. A save, or a change that returns the document to its saved text,
/// deletes the draft at once. A close or a rename of a clean document deletes only a draft that this synchronizer wrote
/// in this run, because an earlier run's draft may be the only copy of that typing.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The synchronizer writes what the store holds after the views published their pending edits, and it never touches
/// the document or its file.
/// </description>
/// </item>
/// <item>
/// <description>
/// Create it on the thread of the dispatcher and keep it for the life of the coordinator, because the set of drafts
/// it wrote lives in the instance. A second synchronizer would leave a draft of the first one behind, and the next
/// start would restore it.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Dispose"/> stops recording and deletes nothing, so the drafts of a normal exit stay for the next start.
/// A host that wants them gone deletes them through the store. It also drops the writes that still wait for their quiet
/// period, so a host that wants them calls <see cref="FlushAsync"/> first.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DocumentDraftSynchronizer : IDisposable
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentDraftStore _drafts;
	private readonly IUiDispatcher _dispatcher;
	private readonly TimeSpan _writeDelay;
	private readonly object _syncRoot = new();
	private readonly Dictionary<DocumentUri, PendingWriteEntry> _pending;
	private readonly HashSet<DocumentUri> _written;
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
		_pending = new Dictionary<DocumentUri, PendingWriteEntry>(coordinator.Documents.Options.IdentityPolicy.Comparer);
		_written = new HashSet<DocumentUri>(coordinator.Documents.Options.IdentityPolicy.Comparer);

		coordinator.AttachedDocumentChanged += HandleAttachedDocumentChanged;

		// The event first and the list second: a document that opens in between is seen twice and never missed.
		foreach (DocumentSnapshot snapshot in coordinator.AttachedDocuments.Where(static snapshot => snapshot.IsDirty))
			Arm(snapshot.DocumentUri, _writeDelay, deletion: DraftDeletionPolicy.Always);
	}

	/// <summary>
	/// Raised after a draft could not be written or deleted, on any thread, such as a thread of the pool
	/// or the dispatcher's thread.
	/// </summary>
	public event EventHandler<DraftFailedEventArgs>? DraftFailed;

	/// <summary>Brings every draft in line with its document now, without waiting for the quiet period.</summary>
	/// <param name="cancellationToken">A token that can cancel the flush.</param>
	/// <returns>
	/// A task that completes when each document with a pending write has had its draft written or deleted,
	/// and each other attached document with unsaved changes has had its draft written from the text
	/// the store holds after its views published. When a view blocks the publication, with a conflict, a failed publish
	/// or a failed synchronization, the draft holds the store's text from before the publication, without the edits
	/// any view of the document published or held back during it.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before every draft was written or deleted.
	/// </exception>
	/// <remarks>
	/// A host calls it when the window loses the focus and before it closes, so the drafts are as new
	/// as the text. A clean document that has no pending write keeps the draft it has, because the draft may belong
	/// to an earlier run. A canceled flush throws and leaves the drafts it did not write pending, each with its own
	/// quiet period, so the typing is not left waiting for the next edit.
	/// </remarks>
	public async Task FlushAsync(CancellationToken cancellationToken = default)
	{
		KeyValuePair<DocumentUri, PendingWriteEntry>[] pending;

		lock (_syncRoot)
		{
			pending = [.. _pending];

			foreach (PendingWriteEntry write in _pending.Values)
				write.Timer.Dispose();

			_pending.Clear();
		}

		var seen = new HashSet<DocumentUri>(pending.Select(static write => write.Key), _coordinator.Documents.Options.IdentityPolicy.Comparer);

		for (int index = 0; index < pending.Length; index++)
		{
			(DocumentUri documentUri, PendingWriteEntry write) = pending[index];

			if (await SyncAsync(documentUri, write.Deletion, cancellationToken).ConfigureAwait(false))
				continue;

			// The entries that were taken out and not synced go back, so the drafts they stand for are written when their timers fire.
			Requeue(pending.AsSpan(index));
			cancellationToken.ThrowIfCancellationRequested();
		}

		foreach (DocumentSnapshot snapshot in _coordinator.AttachedDocuments)
		{
			if (!seen.Add(snapshot.DocumentUri))
				continue;

			if (!await SyncAsync(snapshot.DocumentUri, DraftDeletionPolicy.Never, cancellationToken).ConfigureAwait(false))
				cancellationToken.ThrowIfCancellationRequested();
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The synchronizer deletes no draft. It drops the writes that still wait for their quiet period, so a host that
	/// wants them calls <see cref="FlushAsync"/> first.
	/// </remarks>
	public void Dispose()
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			foreach (PendingWriteEntry write in _pending.Values)
				write.Timer.Dispose();

			_pending.Clear();
		}

		_coordinator.AttachedDocumentChanged -= HandleAttachedDocumentChanged;
		_lifetime.Cancel();
	}

	private void HandleAttachedDocumentChanged(object? sender, AttachedDocumentChangedEventArgs e)
	{
		DocumentSnapshot snapshot = e.Snapshot;

		// A rename of a document with no unsaved changes takes no text away, so it deletes only a draft this run wrote, as a close does. A
		// rename of a dirty one moves the draft to the new URI, where the write below replaces it.
		if (e.OldDocumentUri is { } oldDocumentUri)
			Arm(oldDocumentUri, TimeSpan.Zero, snapshot.IsDirty ? DraftDeletionPolicy.Always : DraftDeletionPolicy.OnlyWritten);

		// A document that opens clean has no text to keep, and a draft from an earlier run stays until the host restores or deletes it.
		if (e.Kind == AttachedDocumentChangeKind.Opened && !snapshot.IsDirty)
			return;

		// An edit that a view holds back leaves the store clean until the views publish, which the write does first.
		bool waits =
			e.Kind == AttachedDocumentChangeKind.Edited
			|| (
				e.Kind is AttachedDocumentChangeKind.Opened or AttachedDocumentChangeKind.ContentChanged or AttachedDocumentChangeKind.Renamed
				&& snapshot.IsDirty
			);

		// A close, a rename of a clean document, or an edit that left the text as it was takes no text away from the document, so it deletes only
		// the draft this run wrote: any other draft is the only copy of the typing of an earlier run, which the host may still want to show
		// next to the file.
		bool takesNoTextAway =
			e.Kind is AttachedDocumentChangeKind.Closed or AttachedDocumentChangeKind.Edited
			|| (e.Kind == AttachedDocumentChangeKind.Renamed && !snapshot.IsDirty);

		Arm(
			snapshot.DocumentUri,
			waits ? _writeDelay : TimeSpan.Zero,
			takesNoTextAway ? DraftDeletionPolicy.OnlyWritten : DraftDeletionPolicy.Always
		);
	}

	private void Arm(DocumentUri documentUri, TimeSpan delay, DraftDeletionPolicy deletion)
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			if (_pending.Remove(documentUri, out PendingWriteEntry? earlier))
				earlier.Timer.Dispose();

			_pending[documentUri] = new PendingWriteEntry(_dispatcher.Schedule(delay, () => Fire(documentUri)), deletion, delay);
		}
	}

	// Puts the entries of a stopped flush back with their own delay and deletion policy. A document that changed while the flush ran armed
	// itself again, and that entry is the newer one, so it stays.
	private void Requeue(ReadOnlySpan<KeyValuePair<DocumentUri, PendingWriteEntry>> entries)
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			foreach ((DocumentUri documentUri, PendingWriteEntry write) in entries)
			{
				if (_pending.ContainsKey(documentUri))
					continue;

				_pending[documentUri] = new PendingWriteEntry(_dispatcher.Schedule(write.Delay, () => Fire(documentUri)), write.Deletion, write.Delay);
			}
		}
	}

	private void Fire(DocumentUri documentUri)
	{
		DraftDeletionPolicy deletion;

		lock (_syncRoot)
		{
			if (_isDisposed || !_pending.Remove(documentUri, out PendingWriteEntry? write))
				return;

			deletion = write.Deletion;
		}

		_ = SyncAsync(documentUri, deletion, _lifetime.Token);
	}

	// Writes the draft of a document that is tracked with unsaved changes and, as the deletion allows, deletes the draft of any other. The decision reads
	// the document when the operation runs, after the views published, so a stale event never writes a draft over newer text. Returns
	// false when the token ended the sync before it finished, so a flush of the caller can put the entry back and throw; the timer path
	// ignores it, because only the end of the synchronizer cancels that token.
	private async Task<bool> SyncAsync(DocumentUri documentUri, DraftDeletionPolicy deletion, CancellationToken cancellationToken)
	{
		try
		{
			await _serial.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return false;
		}

		try
		{
			DocumentDraftResult result;

			DocumentSnapshot? snapshot = await ReadDirtySnapshotAsync(documentUri, cancellationToken).ConfigureAwait(false);

			if (snapshot is not null)
			{
				result = await _drafts.WriteAsync(snapshot, cancellationToken).ConfigureAwait(false);

				if (result.Outcome == DocumentDraftOutcome.Written)
					RecordWritten(documentUri, isWritten: true);
			}
			else if (cancellationToken.IsCancellationRequested)
			{
				return false;
			}
			else if (!MayDelete(documentUri, deletion))
			{
				return true;
			}
			else
			{
				result = await _drafts.DeleteAsync(documentUri, cancellationToken).ConfigureAwait(false);

				if (result.Outcome == DocumentDraftOutcome.Deleted)
					RecordWritten(documentUri, isWritten: false);
			}

			if (result.Failure is { } failure)
				Report(documentUri, failure);

			return result.Outcome != DocumentDraftOutcome.Canceled;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (ObjectDisposedException)
		{
			// The coordinator or the store stopped first. A stopped store holds no document to judge, so the drafts stay for the next start.
			return true;
		}
		catch (Exception exception)
		{
			Report(documentUri, new DocumentOperationFailure(DocumentOperationFailureCodes.WriteFailed, exception.Message, exception));
			return true;
		}
		finally
		{
			_ = _serial.Release();
		}
	}

	private bool MayDelete(DocumentUri documentUri, DraftDeletionPolicy deletion)
	{
		if (deletion == DraftDeletionPolicy.OnlyWritten)
		{
			lock (_syncRoot)
				return _written.Contains(documentUri);
		}

		return deletion == DraftDeletionPolicy.Always;
	}

	private void RecordWritten(DocumentUri documentUri, bool isWritten)
	{
		lock (_syncRoot)
		{
			if (isWritten)
				_ = _written.Add(documentUri);
			else
				_ = _written.Remove(documentUri);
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

	// What a sync does to the draft of a document that is clean or no longer tracked.
	private enum DraftDeletionPolicy
	{
		// Leaves the draft, because the sync only looks at a document that no change announced.
		Never,

		// Deletes the draft, because the document returned to its saved text or was saved.
		Always,

		// Deletes the draft only when this synchronizer wrote it in this run.
		OnlyWritten,
	}

	private sealed record PendingWriteEntry(IDisposable Timer, DraftDeletionPolicy Deletion, TimeSpan Delay);
}
