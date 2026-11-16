using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Attaches a view to a document the store opened, so the coordinator tracks the view from then on.</summary>
/// <remarks>
/// <para>
/// The registration check, the check that the store still tracks the opened document instance,
/// the view's open and the registration itself run in one dispatched action. A dispatcher that serializes
/// its actions therefore cannot interleave a concurrent open of the same view instance, or a release
/// of the document, between them. A document the store stopped tracking refuses the attach before the view opens.
/// </para>
/// <para>
/// A view whose open completes later keeps the attach closed in three ways.
/// The attach holds a claim on the view instance, so a second attach of the instance waits for it instead of opening
/// the view again. The registration action checks again that the store still tracks the document,
/// and closes the view that opened on a document that is gone. A change that reached the store while the view opened,
/// which found no registration to refresh, is applied to the view by a refresh once it registered. A token canceled
/// meanwhile ends the wait at once: the attach closes a view it was opening before it ends its claim, and an attach
/// that waits for the claim stops waiting and leaves the view alone.
/// </para>
/// <para>
/// The apply subscription follows the registration outside the coordinator's lock. A detach that wins the race
/// between the two is detected by identity and undone through the registration's own forwarder, so it never strips
/// the handler of a later re-attach.
/// </para>
/// </remarks>
internal sealed class ViewAttacher
{
	// The detail reported when a view cannot supply a usable id, shared by attachment validation and
	// the attach path.
	private const string ViewIdUnreportedMessage = "The view did not report a view id.";

	// The detail reported when the store stopped tracking the opened document instance before the registration.
	private const string DocumentUntrackedMessage = "The store stopped tracking the document before the view attached.";

	private readonly ViewTracker _views;
	private readonly ViewDispatcher _dispatch;
	private readonly IDocumentReader _documents;
	private readonly ViewSynchronizer _synchronizer;

	/// <param name="views">The tracker of the attached views.</param>
	/// <param name="dispatch">The delegate that runs actions where view access is legal.</param>
	/// <param name="documents">The document store that resolves the snapshot of a registered view's document.</param>
	/// <param name="synchronizer">The synchronizer that refreshes a view that fell behind while it opened.</param>
	internal ViewAttacher(ViewTracker views, ViewDispatcher dispatch, IDocumentReader documents, ViewSynchronizer synchronizer)
	{
		_views = views;
		_dispatch = dispatch;
		_documents = documents;
		_synchronizer = synchronizer;
	}

	// Finds the open result that rejects the view before the document is loaded, or null when the view may
	// attach, with the failure to report when the view could not report its id or state. The view-id read and
	// the state probe run through the dispatcher; duplicate detection uses the view ids captured at
	// registration, so no view member is read while the coordinator's lock is held. That lock is never held
	// across an await, so taking it inside dispatched code is safe. State-based unavailability (an existing
	// document, pending edits, or a conflict) carries no failure, since the host can inspect the view itself.
	internal async Task<DocumentViewCoordinatorOpenResult?> FindRejectionAsync(IDocumentView view)
	{
		DocumentViewCoordinatorOpenOutcome? rejection = null;
		DocumentOperationFailure? failure = null;

		await ViewSection
			.RunAsync(
				_dispatch,

				section =>
				{
					string viewId;

					try
					{
						viewId = view.ViewId;
					}
					catch (Exception exception)
					{
						rejection = DocumentViewCoordinatorOpenOutcome.ViewUnavailable;
						failure = new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, exception.Message, exception);

						return;
					}

					if (string.IsNullOrWhiteSpace(viewId))
					{
						rejection = DocumentViewCoordinatorOpenOutcome.ViewUnavailable;
						failure = new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, ViewIdUnreportedMessage);

						return;
					}

					ViewTracker.Claim claim = _views.FindClaim(view, viewId);

					if (claim == ViewTracker.Claim.ViewRegistered)
					{
						rejection = DocumentViewCoordinatorOpenOutcome.AlreadyOpen;
						return;
					}

					if (claim == ViewTracker.Claim.ViewIdInUse)
					{
						rejection = DocumentViewCoordinatorOpenOutcome.ViewInUse;
						return;
					}

					section.Call(
						view,
						start: () => ProbeOpenStateAsync(view),

						completed: probe =>
						{
							if (probe.Failure is { } probeFailure)
							{
								rejection = DocumentViewCoordinatorOpenOutcome.ViewUnavailable;
								failure = probeFailure;
							}
							else if (probe.HoldsState)
							{
								rejection = DocumentViewCoordinatorOpenOutcome.ViewUnavailable;
							}
						},

						unavailable: unavailable => new OpenStateProbe(HoldsState: true, unavailable)
					);
				}
			)
			.ConfigureAwait(false);

		return rejection switch
		{
			null => null,
			DocumentViewCoordinatorOpenOutcome.AlreadyOpen => new(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, GetRegisteredViewSnapshot(view)),
			DocumentViewCoordinatorOpenOutcome.ViewInUse => new(DocumentViewCoordinatorOpenOutcome.ViewInUse, null),
			_ => new(DocumentViewCoordinatorOpenOutcome.ViewUnavailable, null, failure),
		};
	}

	// Opens the document through the store and attaches the view to it. A stop that starts during the open or the attach is reported as
	// disposal, and the store's invalid-open-options contract is kept instead of degrading the error into a result; any other failure
	// becomes an OpenFailed or Canceled result.
	internal async Task<DocumentViewCoordinatorOpenResult> OpenWithViewAsync(
		IDocumentView view,
		Func<Task<DocumentOpenResult>> openAsync,
		CancellationToken cancellationToken = default
	)
	{
		DocumentOpenResult openResult;

		try
		{
			DocumentViewCoordinatorOpenResult? rejection = await FindRejectionAsync(view).ConfigureAwait(false);

			if (rejection is not null)
				return rejection;

			openResult = await openAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (RethrowsOpenFailure(exception, preserveArgumentError: true))
		{
			throw;
		}
		catch (Exception exception)
		{
			return MapOpenFailure(exception);
		}

		try
		{
			return await AttachAsync(view, openResult, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (RethrowsOpenFailure(exception, preserveArgumentError: false))
		{
			throw;
		}
		catch (Exception exception)
		{
			return MapOpenFailure(exception);
		}
	}

	/// <summary>
	/// Determines whether an open failure propagates to the caller instead of being mapped to a result:
	/// a disposal always propagates, and the phase that runs the store open also keeps the store's invalid-open-options
	/// argument-error contract.
	/// </summary>
	private static bool RethrowsOpenFailure(Exception exception, bool preserveArgumentError) =>
		exception is ObjectDisposedException || (preserveArgumentError && exception is ArgumentException);

	/// <summary>
	/// Maps an open failure that does not propagate to a result:
	/// cancellation is reported as <see cref="DocumentViewCoordinatorOpenOutcome.Canceled"/>, and any other failure
	/// becomes an <see cref="DocumentViewCoordinatorOpenOutcome.OpenFailed"/> result.
	/// </summary>
	private static DocumentViewCoordinatorOpenResult MapOpenFailure(Exception exception)
	{
		return exception is OperationCanceledException
			? new DocumentViewCoordinatorOpenResult(DocumentViewCoordinatorOpenOutcome.Canceled, null)
			: new DocumentViewCoordinatorOpenResult(
				DocumentViewCoordinatorOpenOutcome.OpenFailed,
				null,
				new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, exception.Message, exception)
			);
	}

	internal async Task<DocumentViewCoordinatorOpenResult> AttachAsync(
		IDocumentView view,
		DocumentOpenResult openResult,
		CancellationToken cancellationToken = default
	)
	{
		if (openResult.Outcome is not DocumentOpenOutcome.Opened and not DocumentOpenOutcome.AlreadyOpen)
		{
			return new DocumentViewCoordinatorOpenResult(
				Outcome: DocumentViewOutcomeConversion.ToOpenOutcome(openResult.Outcome),
				Snapshot: null,
				Failure: openResult.Failure,
				StoreResult: openResult
			);
		}

		DocumentSnapshot snapshot = openResult.Snapshot ?? throw new InvalidOperationException("A successful document open must include a snapshot.");

		bool registered = false;

		try
		{
			// The registration check, the attach, and the registration itself run in one dispatched
			// action: a dispatcher that serializes its actions (the documented obligation for views that
			// are not thread-safe) cannot interleave a concurrent open of the same instance between
			// them, so the second open resolves through the already-registered paths.
			ViewAttachResult registration = await RegisterAttachedViewAsync(view, snapshot, cancellationToken).ConfigureAwait(false);

			if (registration.IsCanceled)
			{
				// The caller stopped waiting before the view registered. The view was closed, or never opened by this call.
				return new DocumentViewCoordinatorOpenResult(
					Outcome: DocumentViewCoordinatorOpenOutcome.Canceled,
					Snapshot: null,
					StoreResult: openResult
				);
			}

			DocumentViewOpenResult? attachResult = registration.OpenResult;
			string? viewId = registration.ViewId;

			bool alreadyRegistered = registration.AlreadyRegistered;
			bool closeDuplicateAttachment = registration.CloseDuplicateAttachment;

			registered = registration.Registered;

			if (registration.DocumentUntracked)
			{
				// The view holds no subscription, so there is nothing to detach; a view that opened on a document the store dropped meanwhile is closed.
				if (registration.ViewOpened)
					await CloseAfterFailedOpenAsync(view).ConfigureAwait(false);

				return new DocumentViewCoordinatorOpenResult(
					Outcome: DocumentViewCoordinatorOpenOutcome.OpenFailed,
					Snapshot: null,
					Failure: new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, DocumentUntrackedMessage),
					StoreResult: openResult
				);
			}

			if (alreadyRegistered)
			{
				if (closeDuplicateAttachment)
				{
					await CloseAfterFailedOpenAsync(view).ConfigureAwait(false);
					return new DocumentViewCoordinatorOpenResult(DocumentViewCoordinatorOpenOutcome.ViewInUse, snapshot, StoreResult: openResult);
				}

				// The view is already registered: the result reports the snapshot of the document the
				// view is attached to (or null when that document is not tracked), matching the
				// short-circuit in FindRejectionAsync. A concurrent open can register the instance
				// while the store open runs, so this branch is reached even with a serializing delegate.
				// Only a delegate that does not serialize its actions can register it after this call's
				// view.Open already ran.
				return new DocumentViewCoordinatorOpenResult(
					DocumentViewCoordinatorOpenOutcome.AlreadyOpen,
					GetRegisteredViewSnapshot(view),
					StoreResult: openResult
				);
			}

			DocumentViewOpenResult result = attachResult ?? throw new InvalidOperationException("The view did not return an attach result.");

			if (result.Outcome == DocumentViewOpenOutcome.AlreadyOpen)
			{
				// The view reports that it is already attached. When a concurrent attach registered the same
				// instance concurrently - possible when the dispatcher does not serialize its actions -
				// the open is a no-op reported as AlreadyOpen; otherwise, the view is attached elsewhere
				// and stays untouched.
				if (_views.Contains(view))
				{
					return new DocumentViewCoordinatorOpenResult(
						DocumentViewCoordinatorOpenOutcome.AlreadyOpen,
						GetRegisteredViewSnapshot(view),
						StoreResult: openResult
					);
				}

				return new DocumentViewCoordinatorOpenResult(
					Outcome: DocumentViewCoordinatorOpenOutcome.ViewInUse,
					snapshot,
					Failure: result.Failure,
					StoreResult: openResult
				);
			}

			if (result.Outcome != DocumentViewOpenOutcome.Opened)
			{
				await CloseAfterFailedOpenAsync(view).ConfigureAwait(false);

				return new DocumentViewCoordinatorOpenResult(
					Outcome: DocumentViewCoordinatorOpenOutcome.ViewRejected,
					snapshot,

					Failure: result.Failure
						?? new DocumentOperationFailure(
							DocumentViewOperationFailureCodes.OpenFailed,
							"The view did not accept the document attachment."
						),

					StoreResult: openResult
				);
			}

			if (string.IsNullOrWhiteSpace(viewId))
			{
				// A view without a usable id cannot be indexed for duplicate detection or reported in
				// results.
				await CloseAfterFailedOpenAsync(view).ConfigureAwait(false);

				return new DocumentViewCoordinatorOpenResult(
					Outcome: DocumentViewCoordinatorOpenOutcome.ViewRejected,
					snapshot,
					Failure: new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, ViewIdUnreportedMessage),
					StoreResult: openResult
				);
			}

			// The dispatched action that opened the view with a usable id also registered it.
			if (registration.Entry is not { } attachRegistration || registration.Snapshot is not { } attached)
				throw new InvalidOperationException("The view opened without being registered.");

			// The subscription and the registration must end in the same state; a concurrent
			// DetachView can win the race, in which case the attach reports AlreadyOpen.
			DocumentViewCoordinatorOpenResult? superseded = await SubscribeAttachedViewAsync(view, attachRegistration, openResult)
				.ConfigureAwait(false);

			if (superseded is not null)
				return superseded;

			// An operation whose store call runs outside the dispatcher, such as a reload, can reach the store between the read of the
			// registration action and the registration. It found the document without a view, so the tracker learns the current snapshot now,
			// outside its lock, and the operation raises the content change after the open.
			if (_documents.TryGetSnapshot(snapshot.DocumentUri, out DocumentSnapshot? current) && current.DocumentKey == snapshot.DocumentKey)
				_views.ObserveSnapshot(current);

			return new DocumentViewCoordinatorOpenResult(DocumentViewCoordinatorOpenOutcome.Opened, attached, StoreResult: openResult);
		}
		catch
		{
			if (!registered)
				await CloseAfterFailedOpenAsync(view).ConfigureAwait(false);

			throw;
		}
	}

	// Performs the dispatched registration step for a successfully opened document: under one dispatched action it checks for an
	// existing registration, checks that the store still tracks the opened document instance, invokes the view's open, and, when the view
	// accepted the document with a usable id, registers the attachment. A view whose open completes later registers in the action that
	// resumes after it, which checks the store again. Returns the state the attach path branches on afterwards.
	private async Task<ViewAttachResult> RegisterAttachedViewAsync(IDocumentView view, DocumentSnapshot snapshot, CancellationToken cancellationToken)
	{
		while (true)
		{
			// A dispatcher that never runs the action leaves the default, which the attach path reports as a view without an attach result.
			ViewAttachResult result = default;
			Task? attachInFlight = null;
			bool claimed = false;

			try
			{
				await ViewSection
					.RunAsync(
						_dispatch,

						section =>
						{
							switch (_views.ClaimAttach(view, out attachInFlight))
							{
								case ViewTracker.AttachClaimKind.ViewRegistered:
									result = ViewAttachResult.NotAdmitted();
									return;

								case ViewTracker.AttachClaimKind.AttachInFlight:
									return;
							}

							claimed = true;

							// A release, a delete or a move that ran after the store open removed the instance, and a release is a dispatched action
							// too, so it either ran before this check or finds the registration below and is blocked. The view is not opened for a
							// document that is gone.
							if (FindNewestSnapshot(snapshot) is not { } attached)
							{
								result = ViewAttachResult.Untracked(viewOpened: false);
								return;
							}

							section.Call(
								view,
								start: token => view.OpenAsync(attached, token),
								completed: openResult => result = RegisterOpenedView(section, view, opened: attached, openResult),
								unavailable: unavailable => new DocumentViewOpenResult(DocumentViewOpenOutcome.Unavailable, unavailable)
							);
						},

						cancellationToken
					)
					.ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (claimed && cancellationToken.IsCancellationRequested)
			{
				// The view's open had not completed when the caller stopped waiting, so the registration never ran. The view is closed before the
				// claim ends, which keeps a waiting attach from opening the view while this call still closes it.
				await CloseAfterFailedOpenAsync(view).ConfigureAwait(false);
				return ViewAttachResult.Canceled();
			}
			finally
			{
				if (claimed)
					_views.EndAttach(view);
			}

			if (attachInFlight is null)
				return result;

			try
			{
				// The attach in flight registered the view or failed, and the next pass finds out which.
				await attachInFlight.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// This call never opened the view, and the attach in flight still owns it, so nothing is closed.
				return ViewAttachResult.Canceled();
			}
		}
	}

	// Registers a view whose open returned. A view that opened inside the action registers on the snapshot it opened with. One that opened later
	// registers after a second look at the store, because the document can be gone, and a change that reached the store meanwhile found no
	// registration to refresh, so the view is refreshed now that it is registered and every later change reaches it. Runs inside a dispatched
	// action.
	private ViewAttachResult RegisterOpenedView(ViewSection section, IDocumentView view, DocumentSnapshot opened, DocumentViewOpenResult openResult)
	{
		DocumentSnapshot current = opened;

		if (section.IsResumed)
		{
			if (FindNewestSnapshot(opened) is not { } newest)
				return ViewAttachResult.Untracked(viewOpened: true);

			current = newest;
		}

		string? viewId = view.ViewId;

		if (openResult.Outcome != DocumentViewOpenOutcome.Opened || string.IsNullOrWhiteSpace(viewId))
			return ViewAttachResult.Unregistered(openResult, viewId);

		// A concurrent second open of the same instance must not close the registration the first call
		// created; only a different instance duplicating an existing ViewId is detached as a failed attach.
		ViewTracker.RegisterResult registration = _views.Register(view, viewId, opened);

		if (registration.Entry is not { } entry)
			return ViewAttachResult.Duplicate(openResult, viewId, registration.CloseDuplicateAttachment);

		if (current.Version != opened.Version || current.PersistedVersion != opened.PersistedVersion)
			_synchronizer.RefreshPeerViews(section, views: [view], snapshot: current, failedViewIssues: null);

		return ViewAttachResult.Created(openResult, viewId, entry, snapshot: current);
	}

	// A replacement that reached the store after the open returned its snapshot found the document without this view to refresh, so the view
	// opens on the snapshot the store holds when the registration action runs. A dispatched replacement runs its store call and its refresh
	// in one action, so none can fall between this read and the registration. Returns null when the store does not track the opened
	// document instance at its id: a release, a delete, a move or a reopen at the path ran after the open. Runs inside a dispatched action.
	private DocumentSnapshot? FindNewestSnapshot(DocumentSnapshot opened)
	{
		if (!_documents.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current) || current.DocumentKey != opened.DocumentKey)
			return null;

		return current.Version != opened.Version || current.PersistedVersion != opened.PersistedVersion ? current : opened;
	}

	// Subscribes a registered view to its apply requests through the registration's own forwarder
	// and re-checks that the live registration is still the one this attach created. Returns the
	// already-open result when a concurrent detach won the race, or null when the subscription is
	// live.
	private async Task<DocumentViewCoordinatorOpenResult?> SubscribeAttachedViewAsync(
		IDocumentView view,
		ViewEntry registration,
		DocumentOpenResult openResult
	)
	{
		// The event subscription is the one view member the attacher touches directly, and the accessor
		// belongs to the view: subscribing outside the coordinator's lock keeps a blocking or marshaling accessor from
		// stalling every other coordinator operation. The add runs on the thread that resumes this method, which is
		// not necessarily the dispatch thread or the caller's thread for an asynchronous delegate, so event
		// accessors must be usable from any thread. A raise between the registration above and the subscription
		// is dropped; the same raise would have been ignored while the view was detached, so the contract holds.
		try
		{
			view.ApplyRequested += registration.Forwarder.Handler;
		}
		catch
		{
			// A view without a working event channel cannot be coordinated: detach this registration
			// and report the attach as failed instead of tracking a view that never publishes. The
			// detach is leased by identity so it cannot remove a registration a concurrent re-attach
			// created after this one was replaced.
			_views.RemoveIfCurrent(view, registration);

			await CloseAfterFailedOpenAsync(view).ConfigureAwait(false);
			throw;
		}

		// The subscription and the registration must end in the same state. A concurrent
		// DetachView can remove this registration after the dispatched action above and run
		// its own removal before this add lands, and a concurrent re-attach can then register the same
		// view again. The re-check therefore confirms that the live registration is the one this attach
		// created rather than that some registration exists, and the undo removes the add through this
		// registration's own forwarder, so it can never strip the re-attach's handler.
		if (!_views.IsCurrent(view, registration))
		{
			try
			{
				view.ApplyRequested -= registration.Forwarder.Handler;
			}
			catch (Exception)
			{
				// The registration is already gone, so a throwing accessor must not fault the open; the subscription, when the add
				// took effect, is abandoned with the detached view, and the attacher has no logger to report it.
			}

			// The concurrent detach won: the document was opened, but the view is not
			// attached, so the result reports the same shape as an already-registered view - the
			// (null) registered snapshot and the store result.
			return new DocumentViewCoordinatorOpenResult(
				DocumentViewCoordinatorOpenOutcome.AlreadyOpen,
				GetRegisteredViewSnapshot(view),
				StoreResult: openResult
			);
		}

		return null;
	}

	// The state the attach path branches on after the dispatched registration step: the view's own open
	// result, its id, and what the registration did.
	private readonly struct ViewAttachResult
	{
		private ViewAttachResult(
			DocumentViewOpenResult? openResult,
			string? viewId,
			bool alreadyRegistered,
			bool closeDuplicateAttachment,
			ViewEntry? entry,
			DocumentSnapshot? snapshot,
			bool documentUntracked = false,
			bool viewOpened = false,
			bool isCanceled = false
		)
		{
			IsCanceled = isCanceled;
			OpenResult = openResult;
			ViewId = viewId;
			AlreadyRegistered = alreadyRegistered;
			CloseDuplicateAttachment = closeDuplicateAttachment;
			Entry = entry;
			Snapshot = snapshot;
			DocumentUntracked = documentUntracked;
			ViewOpened = viewOpened;
		}

		// The result of the view's own open, which is null exactly when the attach was not admitted or the document was untracked.
		internal DocumentViewOpenResult? OpenResult { get; }

		internal string? ViewId { get; }

		internal bool AlreadyRegistered { get; }

		internal bool CloseDuplicateAttachment { get; }

		// The store did not track the opened document instance at the registration.
		internal bool DocumentUntracked { get; }

		// The view opened before the registration found the document untracked, so the attach closes it.
		internal bool ViewOpened { get; }

		// The entry this attach created, which is null unless the view was registered.
		internal ViewEntry? Entry { get; }

		// The snapshot the view opened with, which is null unless the view was registered.
		internal DocumentSnapshot? Snapshot { get; }

		internal bool Registered => Entry is not null;

		// The caller canceled its token while the attach waited for the view; the attach has already closed the view, or never opened it.
		internal bool IsCanceled { get; }

		internal static ViewAttachResult Canceled()
		{
			return new(
				openResult: null,
				viewId: null,
				alreadyRegistered: false,
				closeDuplicateAttachment: false,
				entry: null,
				snapshot: null,
				isCanceled: true
			);
		}

		// The view was already registered, so its open never ran.
		internal static ViewAttachResult NotAdmitted() =>
			new(openResult: null, viewId: null, alreadyRegistered: true, closeDuplicateAttachment: false, entry: null, snapshot: null);

		// The store stopped tracking the opened document instance before the registration. The view was not opened unless its open completed later.
		internal static ViewAttachResult Untracked(bool viewOpened)
		{
			return new(
				openResult: null,
				viewId: null,
				alreadyRegistered: false,
				closeDuplicateAttachment: false,
				entry: null,
				snapshot: null,
				documentUntracked: true,
				viewOpened
			);
		}

		// The view opened but the attach stops before registration, because the view rejected the document or reported no usable id.
		internal static ViewAttachResult Unregistered(DocumentViewOpenResult openResult, string? viewId) =>
			new(openResult, viewId, alreadyRegistered: false, closeDuplicateAttachment: false, entry: null, snapshot: null);

		// The view opened, and the same instance or the same id was registered meanwhile.
		internal static ViewAttachResult Duplicate(DocumentViewOpenResult openResult, string viewId, bool closeDuplicateAttachment) =>
			new(openResult, viewId, alreadyRegistered: true, closeDuplicateAttachment, entry: null, snapshot: null);

		internal static ViewAttachResult Created(DocumentViewOpenResult openResult, string viewId, ViewEntry entry, DocumentSnapshot snapshot) =>
			new(openResult, viewId, alreadyRegistered: false, closeDuplicateAttachment: false, entry, snapshot);
	}

	/// <summary>Removes a view's registration and unsubscribes from its apply requests.</summary>
	/// <param name="view">The view instance.</param>
	/// <remarks>
	/// The registration is removed before the unsubscription, so later raises are ignored; a throwing event accessor
	/// must not fault the caller, matching the stop and delete teardown paths.
	/// </remarks>
	internal void Detach(IDocumentView view)
	{
		ViewEntry? registration = _views.Remove(view);

		if (registration is null)
			return;

		try
		{
			view.ApplyRequested -= registration.Forwarder.Handler;
		}
		catch (Exception)
		{
			// The registration is already removed, so later raises are ignored, and Detach has no result or logger to carry the fault.
		}
	}

	/// <summary>
	/// Closes and detaches a view whose document was removed, reporting a failed close
	/// in <paramref name="failedViewIssues"/>.
	/// </summary>
	/// <param name="section">
	/// The section whose dispatched action runs the call, and which continues after a close that completes later.
	/// </param>
	/// <param name="view">The view to close.</param>
	/// <param name="failedViewIssues">
	/// Receives an issue that carries the thrown exception when the view's close throws.
	/// </param>
	/// <remarks>
	/// Runs inside a dispatched action. A view whose close fails is still detached. The detach happens first
	/// so a view that raises <see cref="IDocumentView.ApplyRequested"/> from <see cref="IDocumentView.CloseAsync"/>
	/// cannot re-enter a replacement through a handler that is about to be removed. The close is unconditional:
	/// <see cref="Detach"/> does not close the view, so a captured view that was only detached
	/// is still closed here, and a view the host already closed is closed again, which Close documents as safe.
	/// </remarks>
	internal void CloseDeletedView(ViewSection section, IDocumentView view, List<DocumentViewSynchronizationIssue> failedViewIssues)
	{
		Detach(view);

		section.Call(
			view,
			start: () => CloseAsync(view, section.Lifetime),

			completed: failure =>
			{
				if (failure is not null)
					failedViewIssues.Add(DocumentViewSynchronizationIssue.FailedView(ViewIdReader.Read(view), failure));
			},

			unavailable: unavailable => unavailable
		);
	}

	/// <summary>
	/// Closes and detaches a view that was attached to a removed document when an operation captured it.
	/// </summary>
	/// <param name="section">
	/// The section whose dispatched action runs the call, and which continues after a close that completes later.
	/// </param>
	/// <param name="view">The captured view.</param>
	/// <param name="deletedDocumentKey">The key of the removed document instance.</param>
	/// <param name="failedViewIssues">Receives an issue when the view's close throws.</param>
	/// <remarks>
	/// Runs inside a dispatched action. A view that the host
	/// detached since is still closed, because it showed the removed document. A view that is registered
	/// to another document by now, as after a host moved it, is left alone, because the removal does not concern
	/// its document.
	/// </remarks>
	internal void CloseCapturedView(
		ViewSection section,
		IDocumentView view,
		DocumentKey deletedDocumentKey,
		List<DocumentViewSynchronizationIssue> failedViewIssues
	)
	{
		if (_views.GetDocumentKey(view) is { } registeredKey && registeredKey != deletedDocumentKey)
			return;

		CloseDeletedView(section, view, failedViewIssues);
	}

	/// <summary>
	/// Closes the views that attached while a store operation was in flight and are still attached
	/// to the removed instance.
	/// </summary>
	/// <param name="section">
	/// The section whose dispatched action runs the calls, and which continues after a close that completes later.
	/// </param>
	/// <param name="documentUri">The id of the removed document.</param>
	/// <param name="deletedDocumentKey">The key of the removed document instance.</param>
	/// <param name="failedViewIssues">Receives an issue for each view whose close throws.</param>
	/// <remarks>
	/// A view attached to a document reopened at the same path carries a new document key and is left alone.
	/// </remarks>
	internal void CloseLateAttachedViews(
		ViewSection section,
		DocumentUri documentUri,
		DocumentKey deletedDocumentKey,
		List<DocumentViewSynchronizationIssue> failedViewIssues
	)
	{
		foreach (IDocumentView view in _views.GetPeers(documentUri, sourceView: null))
		{
			section.Call(
				view,
				start: () => ValueTask.FromResult(TargetsDeletedInstance(view, deletedDocumentKey)),

				completed: targetsDeletedInstance =>
				{
					if (targetsDeletedInstance)
						CloseDeletedView(section, view, failedViewIssues);
				},

				unavailable: _ => true
			);
		}
	}

	// A view that reports no document key, or throws while reporting one, is treated as attached to the removed instance; a view
	// attached to a document reopened at the same path reports the new key and is left alone.
	private static bool TargetsDeletedInstance(IDocumentView view, DocumentKey deletedDocumentKey)
	{
		try
		{
			return view.DocumentKey is not { } documentKey || documentKey == deletedDocumentKey;
		}
		catch (Exception)
		{
			return true;
		}
	}

	// A view that holds a document, pending edits or a conflict is not free to open another document; a view whose state cannot be read is not either.
	private static ValueTask<OpenStateProbe> ProbeOpenStateAsync(IDocumentView view)
	{
		try
		{
			return ValueTask.FromResult(new OpenStateProbe(view.DocumentKey is not null || view.HasPendingEdits || view.HasConflict, Failure: null));
		}
		catch (Exception exception)
		{
			return ValueTask.FromResult(
				new OpenStateProbe(
					HoldsState: true,
					new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, exception.Message, exception)
				)
			);
		}
	}

	private readonly record struct OpenStateProbe(bool HoldsState, DocumentOperationFailure? Failure);

	// Closes the view, answering the failure of a close that threw, synchronously or through its task.
	private static async ValueTask<DocumentOperationFailure?> CloseAsync(IDocumentView view, CancellationToken cancellationToken)
	{
		try
		{
			await view.CloseAsync(cancellationToken).ConfigureAwait(false);
			return null;
		}
		catch (Exception exception)
		{
			return new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewCloseFailed, exception.Message, exception);
		}
	}

	private async Task CloseAfterFailedOpenAsync(IDocumentView view)
	{
		try
		{
			await ViewSection
				.RunAsync(
					_dispatch,
					section => section.Call(view, start: () => view.CloseAsync(section.Lifetime), completed: () => { }, unavailable: _ => { })
				)
				.ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The caller reports the failure that made the open fail, as a rejected result or as the rethrown exception, and a fault
			// from closing the view must not replace it; the attacher has no logger to carry it.
		}
	}

	// Resolves the current snapshot of the document a registered view is attached to, or null when
	// the view is not registered or its document is not tracked. The document URI is read from the
	// tracker; the snapshot is resolved through the document store.
	private DocumentSnapshot? GetRegisteredViewSnapshot(IDocumentView view)
	{
		DocumentUri? documentUri = _views.GetDocumentUri(view);

		if (documentUri is null)
			return null;

		return _documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot) ? snapshot : null;
	}
}
