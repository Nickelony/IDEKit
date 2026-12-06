using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Autosave;

/// <summary>
/// Saves the documents with unsaved changes without being asked, when the window loses the focus or after an idle
/// period; a host that closes calls <see cref="SaveAllAsync"/> first.
/// </summary>
/// <remarks>
/// <para>
/// A save has the views publish their pending edits and then saves each document
/// that has a file, as a user's save does, so a document whose file changed on disk since it was read is not written
/// and stays in <see cref="DocumentAutosaveResult.NotSaved"/> with the reason. A host closes only after
/// <see cref="SaveAllAsync"/> returns an empty list there. The autosaver never resolves a conflict, saves an untitled
/// document or asks a question.
/// </para>
/// <para>
/// Saves run one at a time. Create it on the thread of the dispatcher and keep it for the life of the coordinator;
/// a <see cref="Drafts.DocumentDraftSynchronizer"/> covers the typing that no save has reached yet.
/// </para>
/// </remarks>
public sealed class DocumentAutosaver : IDisposable
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly IUiDispatcher _dispatcher;
	private readonly bool _saveOnFocusLoss;
	private readonly DispatcherDebouncer? _idleDebouncer;
	private readonly SemaphoreSlim _serial = new(1, 1);
	private readonly CancellationTokenSource _lifetime = new();

	private bool _isDisposed;

	/// <param name="coordinator">The coordinator whose documents the autosaver saves.</param>
	/// <param name="dispatcher">
	/// The dispatcher whose thread runs the idle timer and raises <see cref="Autosaved"/>.
	/// </param>
	/// <param name="options">
	/// The policy, or <see langword="null"/> for <see cref="DocumentAutosaveOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="dispatcher"/> is <see langword="null"/>.
	/// </exception>
	public DocumentAutosaver(IDocumentViewCoordinator coordinator, IUiDispatcher dispatcher, DocumentAutosaveOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(dispatcher);

		options ??= DocumentAutosaveOptions.Default;

		_coordinator = coordinator;
		_dispatcher = dispatcher;
		_saveOnFocusLoss = options.SaveOnFocusLoss;

		if (options.IdleDelay is { } idleDelay)
		{
			_idleDebouncer = new DispatcherDebouncer(idleDelay, dispatcher);
			coordinator.AttachedDocumentChanged += HandleAttachedDocumentChanged;
		}
	}

	/// <summary>
	/// Raised on the dispatcher thread after a save that the autosaver started, on a loss of focus
	/// or after the idle period, wrote or left a document.
	/// </summary>
	/// <remarks>
	/// A save that finds no document with unsaved changes raises nothing. A call of <see cref="SaveAllAsync"/>
	/// raises nothing either, because its caller receives the result.
	/// </remarks>
	public event EventHandler<AutosavedEventArgs>? Autosaved;

	/// <summary>
	/// Tells the autosaver that the window lost the focus,
	/// which saves when <see cref="DocumentAutosaveOptions.SaveOnFocusLoss"/> is set.
	/// </summary>
	public void HandleFocusLost()
	{
		if (_saveOnFocusLoss)
			StartSave();
	}

	/// <summary>Saves every document with unsaved changes that has a file.</summary>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <returns>The documents that were written and the documents with unsaved changes that were not.</returns>
	/// <exception cref="OperationCanceledException">
	/// The token was canceled, before or during a publication or a save; documents saved before then stay saved.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator was stopped or disposed.</exception>
	/// <remarks>
	/// A host calls it before it closes. It waits for a save in progress first, so the result describes the documents
	/// as they stand when it returns. A document that closed while the save ran has nothing to save and is not listed.
	/// </remarks>
	public async Task<DocumentAutosaveResult> SaveAllAsync(CancellationToken cancellationToken = default)
	{
		await _serial.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			return await SaveDirtyDocumentsAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = _serial.Release();
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		if (_idleDebouncer is not null)
			_coordinator.AttachedDocumentChanged -= HandleAttachedDocumentChanged;

		_idleDebouncer?.Dispose();
		_lifetime.Cancel();
	}

	private void HandleAttachedDocumentChanged(object? sender, AttachedDocumentChangedEventArgs e)
	{
		// An edit that a view holds back leaves the store clean until the views publish, which the save does first.
		if (
			e.Kind == AttachedDocumentChangeKind.Edited
			|| (e.Kind is AttachedDocumentChangeKind.ContentChanged or AttachedDocumentChangeKind.Opened && e.Snapshot.IsDirty)
		)
		{
			_idleDebouncer?.Arm(StartSave);
		}
	}

	private void StartSave()
	{
		if (!_isDisposed)
			_ = SaveAndAnnounceAsync();
	}

	private async Task SaveAndAnnounceAsync()
	{
		try
		{
			DocumentAutosaveResult result = await SaveAllAsync(_lifetime.Token).ConfigureAwait(false);

			if (result.Saved.Count > 0 || result.NotSaved.Count > 0)
				_dispatcher.Post(() => Announce(result));
		}
		catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
		{
			// The autosaver or the coordinator stopped first, so there is nothing left to save or to announce.
		}
	}

	private void Announce(DocumentAutosaveResult result)
	{
		EventHandler<AutosavedEventArgs>? handler = Autosaved;

		if (_isDisposed || handler is null)
			return;

		_ = CallbackContainment.TryRun(
			() => handler(this, new AutosavedEventArgs(result)),
			// The subscriber is the only receiver of the result, so a fault of its own has nowhere left to go.
			static _ => { }
		);
	}

	private async Task<DocumentAutosaveResult> SaveDirtyDocumentsAsync(CancellationToken cancellationToken)
	{
		List<DocumentSnapshot> saved = [];
		List<DocumentAutosaveSkip> notSaved = [];

		foreach (DocumentSnapshot snapshot in _coordinator.Documents.GetSnapshots())
		{
			cancellationToken.ThrowIfCancellationRequested();

			DocumentSnapshot current = snapshot;

			// A view can hold edits that the store does not have yet, so a document with a view is judged after the views published.
			if (_coordinator.GetAttachedViews(snapshot.DocumentUri).Count > 0)
			{
				DocumentViewCoordinatorPublicationResult published = await _coordinator
					.PublishPendingEditsAsync(snapshot.DocumentUri, cancellationToken)
					.ConfigureAwait(false);

				// A publication that the caller canceled says nothing about the views, so the save ends instead of listing the document.
				if (published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Canceled)
					throw new OperationCanceledException(cancellationToken);

				if (published.Snapshot is not { } synchronized)
				{
					// A document that closed meanwhile has nothing to save; a tracked one that publishes no snapshot is held by a view.
					if (published.IsTracked)
						notSaved.Add(new DocumentAutosaveSkip(snapshot.DocumentUri, DocumentAutosaveSkipKind.HeldByView));

					continue;
				}

				current = synchronized;
			}

			if (!current.IsDirty)
				continue;

			if (!current.DocumentUri.IsFile)
			{
				notSaved.Add(new DocumentAutosaveSkip(current.DocumentUri, DocumentAutosaveSkipKind.Untitled));
				continue;
			}

			DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saveResult = await _coordinator
				.SaveAsync(new DocumentSaveRequest(current.Identity, current.OnDiskStamp), cancellationToken)
				.ConfigureAwait(false);

			switch (saveResult.StoreResult)
			{
				case { Outcome: DocumentSaveOutcome.Saved, Snapshot: { } written }:
					saved.Add(written);
					break;

				case null:
					// A view blocked the save before it reached the store.
					notSaved.Add(new DocumentAutosaveSkip(snapshot.DocumentUri, DocumentAutosaveSkipKind.HeldByView));
					break;

				case { Outcome: DocumentSaveOutcome.Canceled } when cancellationToken.IsCancellationRequested:
					throw new OperationCanceledException(cancellationToken);

				case { } failed:
					notSaved.Add(new DocumentAutosaveSkip(snapshot.DocumentUri, DocumentAutosaveSkipKind.SaveFailed, failed));
					break;
			}
		}

		return new DocumentAutosaveResult(saved, notSaved);
	}
}
