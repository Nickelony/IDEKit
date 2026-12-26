using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Coordinates view attachment, publication, and synchronization with the document store.</summary>
/// <remarks>
/// The coordinator tracks its registered views by document URI and records
/// a failed view synchronization as unsynchronized, retaining the failure detail until a successful refresh or identity
/// acknowledgment clears it. It never reads or invokes a view member while holding its own state lock, and a throwing
/// view accessor is isolated: reads used for bookkeeping degrade to a safe default, and the operation reports the view
/// as unsynchronized where it can report a result.
/// </remarks>
public sealed class DocumentViewCoordinator : IDocumentViewCoordinator
{
	private readonly IDocumentStore _store;
	private readonly ViewTracker _views;
	private readonly ViewAttacher _attacher;
	private readonly ReopenTracker _reopens = new();
	private readonly ContainedEventForwarder _events;
	private readonly AttachedDocumentChangeForwarder _attachedChanges;
	private readonly CoordinatorOperationRunner _operations;
	private readonly CoordinatorTeardown _teardown;
	private readonly DestroyOperationRunner _destroy;
	private readonly RecoverOperationRunner _recover;
	private readonly FollowOperationRunner _follow;
	private readonly PublicationRunner _publication;

	/// <param name="store">The document store that owns document content and disk operations.</param>
	/// <param name="dispatcher">
	/// The dispatcher that runs the coordinator's own steps and the members of the views that carry no dispatcher
	/// of their own, such as the dispatcher of the UI thread that owns the views.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="store"/> or <paramref name="dispatcher"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The coordinator runs every action that touches its state or a view
	/// member through <see cref="IUiDispatcher.InvokeAsync"/>, except the event subscription and the members of a view
	/// that implements <see cref="IDocumentDispatcherView"/> with another dispatcher, which run on that dispatcher,
	/// and it never blocks while it waits.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A view call that has not completed when its action returns is awaited, and the step continues in a new
	/// dispatched action.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A view fault is reported through the operation result where the operation reports one. Otherwise it is recorded
	/// as unsynchronized view state.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A fault raised by the dispatcher itself surfaces as a failure of the operation. The open path reports
	/// it as <see cref="DocumentViewCoordinatorOpenOutcome.OpenFailed"/>.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#dispatcher">document views guide</see>
	/// states what the dispatcher must do. The coordinator gives no ordering guarantee between concurrent operations,
	/// and a second coordinator over the same store tracks only its own views.
	/// </para>
	/// </remarks>
	public DocumentViewCoordinator(IDocumentStore store, IUiDispatcher dispatcher)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(dispatcher);

		_store = store;

		// The one lock that orders the stop gate and the view tracker.
		object stateLock = new();
		StopGate<Task> stopGate = new(stateLock, owner: this);

		// A dispatcher that queues the action to a thread of its own may not flow the execution context, so
		// the action carries the mark that tells a stop requested from inside it from one outside. A view that
		// runs on a dispatcher of its own gets its calls through the same mark.
		Task DispatchViewActionAsync(Action action) => dispatcher.InvokeAsync(stopGate.Carry(action));

		// The view calls observe this token, and the stop cancels it before it waits for the operations that are active.
		var lifetime = new CancellationTokenSource();

		var dispatch = new ViewDispatcher(
			invokeOnCoordinatorAsync: DispatchViewActionAsync,
			coordinatorDispatcher: dispatcher,
			carry: stopGate.Carry,
			lifetimeToken: lifetime.Token
		);

		_views = new ViewTracker(
			syncRoot: stateLock,
			stopGate,
			options: _store.Options,
			onApplyRequested: HandleApplyRequested,
			onViewEdited: HandleViewEdited
		);

		var deleteLeases = new DeleteLeaseCoordinator(_views, dispatch);
		var synchronizer = new ViewSynchronizer(_views, dispatch, _store);

		_attacher = new ViewAttacher(views: _views, dispatch, documents: _store, synchronizer);

		_events = new ContainedEventForwarder(sender: this, post: action => dispatcher.Post(action));

		_attachedChanges = new AttachedDocumentChangeForwarder(
			syncRoot: stateLock,
			views: _views,
			dispatch,
			events: _events,
			readHandlers: change => change.IsQuietSave ? QuietSaveHandlers : AttachedDocumentChanged
		);

		_operations = new CoordinatorOperationRunner(syncRoot: stateLock, stopGate, attachedChanges: _attachedChanges);
		_teardown = new CoordinatorTeardown(syncRoot: stateLock, lifetime, stopGate, views: _views, dispatch, attachedChanges: _attachedChanges);

		_destroy = new DestroyOperationRunner(
			store: _store,
			views: _views,
			synchronizer,
			deleteLeases,
			attacher: _attacher,
			dispatch,
			operations: _operations
		);

		_recover = new RecoverOperationRunner(store: _store, views: _views, synchronizer, operations: _operations);

		_follow = new FollowOperationRunner(
			store: _store,
			views: _views,
			synchronizer,
			deleteLeases,
			operations: _operations,
			reportMove: ReportMove
		);

		_publication = new PublicationRunner(store: _store, views: _views, synchronizer, dispatch, operations: _operations);
	}

	/// <inheritdoc/>
	public event EventHandler<AttachedDocumentChangedEventArgs>? AttachedDocumentChanged;

	/// <inheritdoc/>
	public event EventHandler<PathMovedEventArgs>? PathMoved;

	/// <summary>
	/// The handlers of the saves that <see cref="AttachedDocumentChanged"/> does not report, which hear of them in the
	/// order of that event.
	/// </summary>
	internal EventHandler<AttachedDocumentChangedEventArgs>? QuietSaveHandlers { get; set; }

	/// <inheritdoc cref="AttachedDocumentTracker.ChangeQueued"/>
	internal Action<AttachedDocumentChangedEventArgs>? ChangeQueued
	{
		get => _views.ChangeQueued;
		set => _views.ChangeQueued = value;
	}

	/// <inheritdoc/>
	public IDocumentReader Documents => _store;

	/// <inheritdoc/>
	public IReadOnlyList<DocumentSnapshot> AttachedDocuments => _views.GetAttachedDocuments();

	/// <inheritdoc/>
	public IReadOnlyList<IDocumentView> GetAttachedViews(DocumentUri? documentUri)
	{
		// The views are registered by the identity policy of the store, so another spelling of the URI reaches them too.
		return documentUri is null ? [] : _views.GetPeers(documentUri, sourceView: null);
	}

	/// <inheritdoc/>
	public bool IsViewAttached(IDocumentView view)
	{
		ArgumentNullException.ThrowIfNull(view);
		return _views.Contains(view);
	}

	/// <inheritdoc/>
	public async Task<DocumentViewCoordinatorOpenResult> OpenAsync(
		string? filePath,
		DocumentOpenOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		DocumentOpenResult openResult = await _operations
			.RunAsync(async () =>
			{
				DocumentOpenResult opened = await _store.OpenAsync(filePath, options, cancellationToken).ConfigureAwait(false);

				// A call that is loading this document for a view must not close it now, because this caller holds it.
				if (opened is { Outcome: DocumentOpenOutcome.AlreadyOpen, Snapshot: { } snapshot })
					_reopens.NoteReopened(snapshot.DocumentKey);

				return opened;
			})
			.ConfigureAwait(false);

		return DocumentViewOutcomeConversion.ToOpenResult(openResult);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorOpenResult> OpenWithViewAsync(
		string? filePath,
		IDocumentView view,
		DocumentOpenOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		// Validated before dispatch so a null view throws synchronously instead of surfacing as a faulted task,
		// matching the coordinator's other argument validation.
		ArgumentNullException.ThrowIfNull(view);

		return _operations.RunAsync(() =>
			OpenAndCloseUnattachedAsync(view, () => _store.OpenAsync(filePath, options, cancellationToken), cancellationToken)
		);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorOpenResult> CreateUntitledWithViewAsync(
		string initialText,
		IDocumentView view,
		DocumentOpenOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		// Validated before dispatch, as OpenWithViewAsync does, so a missing argument throws synchronously.
		ArgumentNullException.ThrowIfNull(initialText);
		ArgumentNullException.ThrowIfNull(view);

		return _operations.RunAsync(() =>
			OpenAndCloseUnattachedAsync(
				view,

				() =>
				{
					cancellationToken.ThrowIfCancellationRequested();
					return Task.FromResult(_store.CreateUntitled(initialText, options));
				},

				cancellationToken
			)
		);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorOpenResult> AttachViewAsync(
		DocumentUri documentUri,
		IDocumentView view,
		CancellationToken cancellationToken = default
	)
	{
		// Validated before dispatch, as OpenWithViewAsync does, so a missing argument throws synchronously.
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(view);

		return _operations.RunAsync(() =>
			_attacher.OpenWithViewAsync(
				view,

				() =>
				{
					cancellationToken.ThrowIfCancellationRequested();

					return Task.FromResult(
						_store.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot)
							? new DocumentOpenResult(DocumentOpenOutcome.AlreadyOpen, snapshot)
							: new DocumentOpenResult(DocumentOpenOutcome.NotFound, null)
					);
				},

				cancellationToken
			)
		);
	}

	/// <inheritdoc/>
	public void DetachView(IDocumentView view)
	{
		ArgumentNullException.ThrowIfNull(view);

		_attacher.Detach(view);

		// The member is synchronous, so it does not wait for the close of a document whose last view this was.
		_ = RaiseChangesOfDetachAsync();
	}

	// The registration is gone whatever the raise does, so a dispatcher that rejects the raise leaves the changes queued for the next operation
	// instead of faulting the detach or leaving an unobserved task fault.
	private async Task RaiseChangesOfDetachAsync()
	{
		try
		{
			await _attachedChanges.RaisePendingAsync().ConfigureAwait(false);
		}
		catch
		{
			// The next operation raises the queued changes again.
		}
	}

	// Opens a document and attaches the view to it. The document that this call opened stays tracked only when a view shows it, or when a
	// caller without a view opened it meanwhile, because no one else holds it to close it.
	private async Task<DocumentViewCoordinatorOpenResult> OpenAndCloseUnattachedAsync(
		IDocumentView view,
		Func<Task<DocumentOpenResult>> openAsync,
		CancellationToken cancellationToken
	)
	{
		DocumentSnapshot? opened = null;
		DocumentViewCoordinatorOpenResult result;

		// The tracker watches until the close has decided, because a caller without a view can open the document until then.
		int position = _reopens.Watch();

		try
		{
			try
			{
				result = await _attacher
					.OpenWithViewAsync(
						view,

						async () =>
						{
							DocumentOpenResult openResult = await openAsync().ConfigureAwait(false);

							if (openResult.Outcome == DocumentOpenOutcome.Opened)
								opened = openResult.Snapshot;

							return openResult;
						},

						cancellationToken
					)
					.ConfigureAwait(false);
			}
			catch
			{
				if (opened is not null)
					await CloseUnattachedAsync(opened, position).ConfigureAwait(false);

				throw;
			}

			if (result.Outcome != DocumentViewCoordinatorOpenOutcome.Opened && opened is not null)
				await CloseUnattachedAsync(opened, position).ConfigureAwait(false);

			return result;
		}
		finally
		{
			_reopens.Unwatch();
		}
	}

	// Closes a document this call loaded when no view shows it and no caller without a view opened it since.
	private Task CloseUnattachedAsync(DocumentSnapshot loaded, int position) =>
		_destroy.CloseUnattachedAsync(loaded, isHeldElsewhere: () => _reopens.HasReopened(loaded.DocumentKey, position));

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>> DiscardAsync(
		DocumentDiscardRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _follow.DiscardAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> ReplaceAsync(
		DocumentReplaceRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _destroy.ReplaceAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> RenameAsync(
		DocumentRenameRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.DestinationPath);

		return _follow.RenameAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>> SaveAsAsync(
		DocumentSaveAsRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.DestinationPath);

		return _follow.SaveAsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> DeleteAsync(
		DocumentDeleteRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _destroy.DeleteAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>> RenameFolderAsync(
		DocumentFolderRenameRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.SourceFolderPath);
		ArgumentNullException.ThrowIfNull(request.DestinationFolderPath);

		return _follow.RenameFolderAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public void ReportMove(string oldPath, string newPath, bool isFolder)
	{
		ArgumentException.ThrowIfNullOrEmpty(oldPath);
		ArgumentException.ThrowIfNullOrEmpty(newPath);

		_events.Raise(PathMoved, new PathMovedEventArgs(oldPath, newPath, isFolder));
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>> DeleteFolderAsync(
		DocumentFolderDeleteRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.FolderPath);

		return _destroy.DeleteFolderAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorDocumentResult<DocumentCloseResult>> CloseAsync(
		DocumentCloseRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _destroy.CloseAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorDocumentResult<DocumentSaveResult>> SaveAsync(
		DocumentSaveRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _recover.SaveAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorPublicationResult> PublishPendingEditsAsync(
		DocumentUri documentUri,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return _publication.PublishPendingEditsAsync(documentUri, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorDocumentResult<DocumentReloadResult>> ReloadAsync(
		DocumentReloadRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _recover.ReloadAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult>> ResolveExternalConflictAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _recover.ResolveExternalConflictAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task StopAsync() => _teardown.StopAsync();

	/// <summary>Stops the coordinator and closes all registered views.</summary>
	/// <returns>A task that completes when the coordinator has stopped.</returns>
	/// <remarks>
	/// Disposal delegates to <see cref="StopAsync"/>: new operations are rejected, active operations are awaited,
	/// and registered views are closed through the dispatcher. The store the coordinator was constructed
	/// with is not disposed; its lifetime belongs to the host. Calling this member more than once observes
	/// the same stop completion, and calling it from inside an active operation throws as <see cref="StopAsync"/> does.
	/// </remarks>
	public ValueTask DisposeAsync() => new(StopAsync());

	// A view that holds its edits back tells the collaborators of the coordinator through the change event, because the store has not seen the edits.
	private void HandleViewEdited(object? sender, EventArgs eventArgs)
	{
		// Without a subscriber a notice would only wait in the queue, so a coordinator that nobody follows spends nothing on a keystroke.
		if (AttachedDocumentChanged is null || sender is not IDocumentView view)
			return;

		_views.NoteEdited(view);

		// The raise belongs to the thread of the view, so it does not wait for the handlers.
		_ = RaiseEditedAsync();
	}

	private async Task RaiseEditedAsync()
	{
		try
		{
			await _attachedChanges.RaisePendingAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// A dispatcher that refuses the raise is stopping, and a keystroke has no result to carry the fault.
		}
	}

	// The tracker needs the handler of every registered view before the publication runner exists, because the runner needs the tracker.
	private void HandleApplyRequested(object? sender, ApplyRequestedEventArgs eventArgs) => _publication.HandleApplyRequested(sender, eventArgs);
}
