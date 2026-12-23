using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

internal sealed class FakeCoordinatorView(CoordinatorTestHost fixture, string viewId = "test-view") : IDocumentDeleteLeaseView
{
	private DocumentKey? _documentKey;
	private EventHandler<ApplyRequestedEventArgs>? _applyRequested;

	private int _documentKeyReads;
	private int _refreshCount;

	private TaskCompletionSource _nextRefresh = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private bool _hasPendingEdits;

	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested
	{
		add
		{
			if (ThrowOnSubscribe)
				throw new InvalidOperationException("The view cannot subscribe.");

			ApplySubscribeThreadId = Environment.CurrentManagedThreadId;

			// A test parks the add so it can detach the view between the coordinator's registration and
			// its subscription, exercising the attach/detach race.
			SubscribeEntered?.TrySetResult();
			SubscribeGate?.Task.GetAwaiter().GetResult();

			_applyRequested += value;
		}
		remove
		{
			if (ThrowOnUnsubscribe)
				throw new InvalidOperationException("The view cannot unsubscribe.");

			ApplyUnsubscribeThreadId = Environment.CurrentManagedThreadId;
			_applyRequested -= value;
		}
	}

	public string ViewId => ViewIdProvider?.Invoke() ?? viewId;

	/// <summary>A provider for the view id; the default is the id supplied to the constructor.</summary>
	public Func<string>? ViewIdProvider { get; set; }

	public DocumentUri? DocumentUri { get; private set; }

	/// <summary>
	/// The number of successful document-key reads after which the getter throws; a negative value (the default)
	/// never throws.
	/// </summary>
	public int ThrowAfterDocumentKeyReads { get; set; } = -1;

	public bool ThrowOnSubscribe { get; set; }

	public bool ThrowOnUnsubscribe { get; set; }

	/// <summary>
	/// A gate the subscription add waits on, so a test can detach the view between the coordinator's registration
	/// and its subscription.
	/// </summary>
	public TaskCompletionSource? SubscribeGate { get; set; }

	/// <summary>
	/// A source that completes when the subscription add is entered, before it blocks on <see cref="SubscribeGate"/>.
	/// </summary>
	public TaskCompletionSource? SubscribeEntered { get; set; }

	public int ApplySubscriberCount => _applyRequested?.GetInvocationList().Length ?? 0;

	/// <summary>
	/// Whether <see cref="OpenAsync"/> reports <see cref="DocumentViewOpenOutcome.AlreadyOpen"/> when the view
	/// already has a document, matching the interface contract.
	/// </summary>
	public bool ReportAlreadyOpenWhenAttached { get; set; }

	/// <summary>
	/// An action that runs at the end of <see cref="OpenAsync"/>, after the view adopted the snapshot,
	/// so tests can change the view's reported state inside the attach itself.
	/// </summary>
	public Action? OnAfterOpen { get; set; }

	/// <summary>
	/// An action that runs at the start of <see cref="RefreshAsync"/>, before the snapshot is adopted,
	/// so tests can re-enter the coordinator from inside a dispatched view member.
	/// </summary>
	public Action? OnRefresh { get; set; }

	public int? ApplySubscribeThreadId { get; private set; }

	public int? ApplyUnsubscribeThreadId { get; private set; }

	public int? LastOpenThreadId { get; private set; }

	public int? LastRefreshThreadId { get; private set; }

	public int? LastCloseThreadId { get; private set; }

	public DocumentKey? DocumentKey
	{
		get
		{
			if (ThrowAfterDocumentKeyReads >= 0 && _documentKeyReads++ >= ThrowAfterDocumentKeyReads)
				throw new InvalidOperationException("The view cannot report its document key.");

			return DocumentKeyOverride ?? _documentKey;
		}
		private set => _documentKey = value;
	}

	/// <summary>
	/// A document key the view reports instead of its adopted one, so tests can model a view rebound
	/// to another document instance at the same path between capture and sweep.
	/// </summary>
	public DocumentKey? DocumentKeyOverride { get; set; }

	public bool HasPendingEdits
	{
		get
		{
			OnStateProbe?.Invoke();
			return ThrowOnStateProbe ? throw new InvalidOperationException("The view cannot report its pending-edit state.") : _hasPendingEdits;
		}
		set => _hasPendingEdits = value;
	}

	public bool HasConflict { get; set; }

	public bool FailRefresh { get; set; }

	/// <summary>
	/// The refresh outcome returned when <see cref="FailRefresh"/> is not set; a non-refreshed outcome models a view
	/// that keeps its content without throwing.
	/// </summary>
	public DocumentViewRefreshOutcome RefreshOutcome { get; set; } = DocumentViewRefreshOutcome.Refreshed;

	public bool FailIdentityAck { get; set; }

	public bool BlockDeleteLease { get; set; }

	/// <summary>
	/// Whether the view throws while a delete lease is being acquired, so tests can pin that a throwing acquisition
	/// is reported with the lease failure code.
	/// </summary>
	public bool ThrowOnDeleteLeaseAcquisition { get; set; }

	public bool FailDeleteLeaseRelease { get; set; }

	public bool ThrowOnDeleteLeaseRelease { get; set; }

	/// <summary>
	/// The failure carried by a rejected or failed delete-lease result, so tests can pin that the coordinator surfaces
	/// the view-provided detail.
	/// </summary>
	public DocumentOperationFailure? DeleteLeaseFailure { get; set; }

	/// <summary>
	/// Runs when a delete lease is acquired, after the coordinator captured its view set
	/// but before the store delete starts; tests use it to attach competing views inside that window.
	/// </summary>
	public Action? OnDeleteLeaseAcquired { get; set; }

	public DocumentViewOpenOutcome OpenOutcome { get; set; } = DocumentViewOpenOutcome.Opened;

	public DocumentOperationFailure? OpenFailure { get; set; }

	public bool ThrowOnOpen { get; set; }

	/// <summary>
	/// Builds the exception the view throws while opening, after <see cref="ThrowOnOpen"/> is checked,
	/// so a test pins how each kind of exception, such as a cancellation the view chose on its own, maps to a result.
	/// </summary>
	public Func<Exception>? OpenFault { get; set; }

	public bool ThrowOnClose { get; set; }

	/// <summary>
	/// Whether the view throws while reporting its pending-edit state, so tests can pin how a throwing state probe
	/// blocks an operation.
	/// </summary>
	public bool ThrowOnStateProbe { get; set; }

	/// <summary>
	/// Runs when the pending-edit state is read, so a test lets another flow change the document in the middle of a
	/// look at the store and its views.
	/// </summary>
	public Action? OnStateProbe { get; set; }

	/// <summary>
	/// Whether the view throws while acknowledging an applied mutation, so tests can pin the synthesized
	/// acknowledgment failure.
	/// </summary>
	public bool ThrowOnAcknowledgeApply { get; set; }

	/// <summary>
	/// Whether the view throws while acknowledging an identity change, so tests can pin the synthesized
	/// identity-update failure.
	/// </summary>
	public bool ThrowOnIdentityAck { get; set; }

	public int CloseCount { get; private set; }

	public int OpenCount { get; private set; }

	/// <summary>
	/// Returns the number of completed refresh calls. The count is synchronization-safe because an acknowledgment
	/// can run on another thread.
	/// </summary>
	public int RefreshCount => Volatile.Read(ref _refreshCount);

	/// <summary>
	/// A task that completes when the view finishes its next refresh call, so a test awaits an acknowledgment that runs
	/// on another thread instead of polling the count. Read it before the action that causes the refresh.
	/// </summary>
	public Task NextRefresh => Volatile.Read(ref _nextRefresh).Task;

	public int DeleteLeaseReleaseCount { get; private set; }

	public bool ReceivedSnapshotInDispatch { get; private set; }

	public string Text { get; private set; } = string.Empty;

	public void SetText(string text) => Text = text;

	public ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default) =>
		new(OpenCore(snapshot));

	private DocumentViewOpenResult OpenCore(DocumentSnapshot snapshot)
	{
		if (ThrowOnOpen)
			throw new InvalidOperationException("The view cannot attach.");

		if (OpenFault is not null)
			throw OpenFault();

		OpenCount++;
		ReceivedSnapshotInDispatch = fixture.IsInsideDispatch;
		LastOpenThreadId = Environment.CurrentManagedThreadId;

		if (ReportAlreadyOpenWhenAttached && _documentKey is not null)
			return new DocumentViewOpenResult(DocumentViewOpenOutcome.AlreadyOpen, OpenFailure);

		AdoptSnapshot(snapshot);
		OnAfterOpen?.Invoke();

		return new DocumentViewOpenResult(OpenOutcome, OpenFailure);
	}

	public ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default) =>
		new(Refresh(snapshot));

	private DocumentViewRefreshResult Refresh(DocumentSnapshot snapshot)
	{
		if (FailRefresh)
			throw new InvalidOperationException("The view cannot refresh the document.");

		LastRefreshThreadId = Environment.CurrentManagedThreadId;
		OnRefresh?.Invoke();

		if (RefreshOutcome != DocumentViewRefreshOutcome.Refreshed)
		{
			// A view that cannot apply the snapshot reports a non-refreshed outcome without throwing;
			// it keeps its current content.
			PublishRefresh();

			return new DocumentViewRefreshResult(
				RefreshOutcome,
				new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewRefreshFailed, "The view kept its current content.")
			);
		}

		// The snapshot is adopted before the refresh is published, so a test that waits for it
		// observes the applied content as well.
		AdoptSnapshot(snapshot);
		PublishRefresh();

		return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed);
	}

	public ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(
		DocumentViewIdentityChange change,
		CancellationToken cancellationToken = default
	)
	{
		return new(AcknowledgeIdentity(change));
	}

	private DocumentViewIdentityResult AcknowledgeIdentity(DocumentViewIdentityChange change)
	{
		if (ThrowOnIdentityAck)
			throw new InvalidOperationException("The view cannot acknowledge the identity change.");

		if (FailIdentityAck)
		{
			return new DocumentViewIdentityResult(
				DocumentViewIdentityOutcome.Failed,
				new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed, "The view rejected the identity change.")
			);
		}

		AdoptSnapshot(change.Snapshot);
		return new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated);
	}

	public ValueTask<DocumentViewDeleteLeaseResult> AcquireDeleteLeaseAsync(CancellationToken cancellationToken = default)
	{
		OnDeleteLeaseAcquired?.Invoke();

		if (ThrowOnDeleteLeaseAcquisition)
			throw new InvalidOperationException("Lease acquisition failed.");

		DocumentViewDeleteLeaseResult result = BlockDeleteLease
			? new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Failed, DeleteLeaseFailure)
			: new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Acquired);

		return new ValueTask<DocumentViewDeleteLeaseResult>(result);
	}

	public ValueTask<DocumentViewDeleteLeaseResult> ReleaseDeleteLeaseAsync(CancellationToken cancellationToken = default)
	{
		DeleteLeaseReleaseCount++;

		if (ThrowOnDeleteLeaseRelease)
			throw new InvalidOperationException("Lease release failed.");

		DocumentViewDeleteLeaseResult result = FailDeleteLeaseRelease
			? new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Failed, DeleteLeaseFailure)
			: new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Released);

		return new ValueTask<DocumentViewDeleteLeaseResult>(result);
	}

	public ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result, CancellationToken cancellationToken = default) =>
		new(AcknowledgeApply(result));

	private DocumentViewApplyResult AcknowledgeApply(DocumentMutationResult result)
	{
		if (ThrowOnAcknowledgeApply)
			throw new InvalidOperationException("The view cannot acknowledge the applied mutation.");

		if (result.Snapshot is null)
			return new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);

		DocumentViewRefreshResult refresh = Refresh(result.Snapshot);

		if (refresh.Outcome != DocumentViewRefreshOutcome.Refreshed)
			return new DocumentViewApplyResult(DocumentViewApplyOutcome.Failed, refresh.Failure);

		// The acknowledgment of an applied mutation is the view's own published content becoming
		// the document state, so successfully applied acknowledgments clear the pending edits that
		// would otherwise keep blocking disk operations.
		HasPendingEdits = false;

		return new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);
	}

	public ValueTask CloseAsync(CancellationToken cancellationToken = default)
	{
		// Closing detaches the view from its document, matching the interface contract.
		CloseCount++;

		if (ThrowOnClose)
			throw new InvalidOperationException("The view cannot close.");

		LastCloseThreadId = Environment.CurrentManagedThreadId;
		DocumentUri = null;
		DocumentKey = null;

		return ValueTask.CompletedTask;
	}

	public void RaiseApply(DocumentReplaceRequest request) => _applyRequested?.Invoke(this, new ApplyRequestedEventArgs(request));

	private void PublishRefresh()
	{
		Interlocked.Increment(ref _refreshCount);
		Interlocked.Exchange(ref _nextRefresh, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
	}

	private void AdoptSnapshot(DocumentSnapshot snapshot)
	{
		DocumentUri = snapshot.DocumentUri;
		DocumentKey = snapshot.DocumentKey;
		Text = snapshot.Content;
	}
}
