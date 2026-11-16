using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task OpenWithView_ConcurrentSameInstanceWithContractAbidingViewReportsAlreadyOpen()
	{
		// The pump serializes dispatched actions, which is the documented obligation for views that are
		// not thread-safe; a second open of the same instance must then resolve as a no-op without
		// calling the view a second time or treating the view as in use by someone else.
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		fixture.View.ReportAlreadyOpenWhenAttached = true;

		Task<DocumentViewCoordinatorOpenResult> first = fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		Task<DocumentViewCoordinatorOpenResult> second = fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		DocumentViewCoordinatorOpenResult[] results = await Task.WhenAll(first, second);
		Assert.ContainsSingle(result => result.Outcome == DocumentViewCoordinatorOpenOutcome.Opened, results);

		DocumentViewCoordinatorOpenResult alreadyOpen = results.Single(result => result.Outcome == DocumentViewCoordinatorOpenOutcome.AlreadyOpen);

		Assert.IsNotNull(alreadyOpen.Snapshot);
		Assert.AreEqual("initial", alreadyOpen.Snapshot!.Content);
		Assert.AreEqual(0, fixture.View.CloseCount, "A concurrent same-instance open must not close the view.");
	}

	[TestMethod]
	public async Task OpenWithView_RacingDuplicateViewIdsDetachTheLoser()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);

		var firstView = new FakeCoordinatorView(fixture, "shared-view");
		var secondView = new FakeCoordinatorView(fixture, "shared-view");

		Task<DocumentViewCoordinatorOpenResult> first = fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: firstView,
			cancellationToken: TestContext.CancellationToken
		);

		Task<DocumentViewCoordinatorOpenResult> second = fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: secondView,
			cancellationToken: TestContext.CancellationToken
		);

		DocumentViewCoordinatorOpenResult[] results = await Task.WhenAll(first, second);
		Assert.ContainsSingle(result => result.Outcome == DocumentViewCoordinatorOpenOutcome.Opened, results);

		DocumentViewCoordinatorOpenResult inUse = results.Single(result => result.Outcome == DocumentViewCoordinatorOpenOutcome.ViewInUse);

		Assert.IsNotNull(inUse.Snapshot, "The duplicate was detected after the document was loaded.");
		Assert.AreEqual(1, firstView.CloseCount + secondView.CloseCount, "The losing view is detached again.");
		Assert.AreEqual(1, firstView.ApplySubscriberCount + secondView.ApplySubscriberCount, "Only the winning view stays subscribed.");
	}

	[TestMethod]
	public async Task Commit_ViewThatGainsPendingEditsDuringTheCommitIsReportedUnsynchronized()
	{
		var fileSystem = new GatedDocumentFileSystem(new LocalDocumentFileSystem());
		await using var fixture = new CoordinatorTestHost(fileSystem);

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		DocumentMutationResult edited = fixture.Store.Replace(
			new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "edited", snapshot.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);

		Task<DocumentViewCoordinatorDocumentResult<DocumentCommitResult>> commit = fixture.Coordinator.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.WriteEntered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		// The user keeps typing while the commit writes: the view has pending edits when the
		// post-operation report is composed, so the view is not in sync with the committed document.
		// The view holds its own unpublished buffer, which the refresh must not overwrite.
		fixture.View.SetText("unpublished");
		fixture.View.HasPendingEdits = true;
		fileSystem.ReleaseWrite();

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> result = await commit;
		Assert.AreEqual(DocumentCommitOutcome.Committed, result.StoreResult?.Outcome);

		// The report covers view state, not only failures: the entry carries no failure detail,
		// because the blocking state itself is the reason and the host can inspect it on the view.
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.ViewSynchronization.Outcome);

		DocumentViewSynchronizationIssue issue = result.ViewSynchronization.Issues.Single();

		Assert.AreEqual(fixture.View.ViewId, issue.ViewId);
		Assert.IsNull(issue.Failure);
		Assert.IsTrue(fixture.View.HasPendingEdits, "The refresh does not clear the view's pending edits.");
		Assert.AreEqual("unpublished", fixture.View.Text, "A view with unpublished edits is not refreshed over.");
	}

	[TestMethod]
	public async Task ApplyRequested_StaleRejectionIsAcknowledgedAndDoesNotBlockLaterOperations()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		// Advance the document behind the view so the published replacement is stale.
		DocumentMutationResult behind = fixture.Store.Replace(
			new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "behind the view", snapshot.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, behind.Outcome);
		Task refreshed = fixture.View.NextRefresh;

		fixture.View.RaiseApply(
			new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "stale publish", snapshot.FileFormat)
		);

		// The rejected replacement is acknowledged to the view, which adopts the current state; the
		// rejection is not retained as unsynchronized view state, so later disk operations proceed.
		await refreshed.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
		Assert.AreEqual("behind the view", fixture.View.Text);

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await fixture.Coordinator.CommitAsync(
			new DocumentCommitRequest(
				new(behind.Snapshot!.DocumentKey, behind.Snapshot.DocumentUri, behind.Snapshot.Version),
				behind.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, committed.ViewSynchronization.Outcome);
		Assert.AreEqual("behind the view", File.ReadAllText(fixture.DocumentPath));
	}

	[TestMethod]
	public async Task Delete_LateViewReboundToAnotherInstanceIsLeftAlone()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot snapshot = await fixture.OpenViewAsync();
		var lateView = new FakeCoordinatorView(fixture, "late-view");

		// The late view attaches during the delete window and reports the key of another document
		// instance by the time the sweep runs, which is what a view rebound to a reopened document at
		// the same path reports; the sweep must leave it attached instead of closing it.
		lateView.OnAfterOpen = () => lateView.DocumentKeyOverride = new DocumentKey(Guid.NewGuid());
		Task<DocumentViewCoordinatorOpenResult> attachTask = fixture.AttachViewDuringDeleteLease(lateView);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, (await attachTask).Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.AreEqual(1, fixture.View.CloseCount, "The captured view is closed with the removed instance.");
		Assert.AreEqual(0, lateView.CloseCount, "A late view rebound to another instance is left alone by the sweep.");
	}

	[TestMethod]
	public async Task Delete_ViewThatFailsLeaseReleaseAndCloseReportsOneIssue()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		fixture.View.FailDeleteLeaseRelease = true;
		fixture.View.DeleteLeaseFailure = new DocumentOperationFailure("DeleteLeaseReleaseFailed", "The view cannot release its lease.");
		fixture.View.ThrowOnClose = true;

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.ViewSynchronization.Outcome);

		// The release failure and the close failure both report the same view; the issue list is
		// de-duplicated by view id and keeps the entry that carries the failure.
		Assert.HasCount(1, result.ViewSynchronization.Issues, "A view reported twice keeps one issue.");
		Assert.AreEqual(fixture.View.ViewId, result.ViewSynchronization.Issues[0].ViewId);
		Assert.AreEqual("DeleteLeaseReleaseFailed", result.ViewSynchronization.Issues[0].Failure!.Code);
	}

	[TestMethod]
	public async Task Delete_ViewWithoutDeleteLeaseCapabilityIsSkipped()
	{
		await using var fixture = new CoordinatorTestHost();
		var plainView = new PlainTestView();

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: plainView,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(
				new(opened.Snapshot!.DocumentKey, opened.Snapshot.DocumentUri, opened.Snapshot.Version),
				opened.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.AreEqual(1, plainView.CloseCount, "A view without the lease capability is skipped, not leased.");
		Assert.IsFalse(File.Exists(fixture.DocumentPath));
	}

	// A view with only the base capability: delete operations must skip its missing lease instead of
	// failing the operation.
	private sealed class PlainTestView : IDocumentView
	{
		private EventHandler<ApplyRequestedEventArgs>? _applyRequested;
		private string _text = string.Empty;

		public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested
		{
			add => _applyRequested += value;
			remove => _applyRequested -= value;
		}

		public string ViewId { get; } = "plain-view";

		public DocumentKey? DocumentKey { get; private set; }

		public bool HasPendingEdits { get; set; }

		public bool HasConflict { get; set; }

		public int CloseCount { get; private set; }

		public int RefreshCount { get; private set; }

		public ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
		{
			Adopt(snapshot);
			return new ValueTask<DocumentViewOpenResult>(new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened));
		}

		public ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
		{
			RefreshCount++;
			Adopt(snapshot);

			return new ValueTask<DocumentViewRefreshResult>(new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed));
		}

		public ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(
			DocumentViewIdentityChange change,
			CancellationToken cancellationToken = default
		)
		{
			Adopt(change.Snapshot);
			return new ValueTask<DocumentViewIdentityResult>(new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated));
		}

		public ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result, CancellationToken cancellationToken = default)
		{
			if (result.Snapshot is not null)
				Adopt(result.Snapshot);

			return new ValueTask<DocumentViewApplyResult>(new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied));
		}

		public ValueTask CloseAsync(CancellationToken cancellationToken = default)
		{
			CloseCount++;
			DocumentKey = null;

			return ValueTask.CompletedTask;
		}

		private void Adopt(DocumentSnapshot snapshot)
		{
			DocumentKey = snapshot.DocumentKey;
			_text = snapshot.Content;
		}
	}
}
