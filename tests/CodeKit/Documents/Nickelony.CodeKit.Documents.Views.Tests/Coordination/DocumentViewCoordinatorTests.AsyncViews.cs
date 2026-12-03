using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// Each test holds the coordinator inside a call of a view that completes on a later turn and races a second operation into that window. The views of
// the other tests complete inside the call, which keeps every section one dispatched action.
public sealed partial class DocumentViewCoordinatorTests
{
	private static readonly TimeSpan s_viewTimeout = TimeSpan.FromSeconds(10);

	private static string Open => nameof(GatedDocumentView.OpenAsync);

	private static string Refresh => nameof(GatedDocumentView.RefreshAsync);

	private static string AcknowledgeIdentity => nameof(GatedDocumentView.AcknowledgeIdentityAsync);

	private static string Close => nameof(GatedDocumentView.CloseAsync);

	private static string AcquireLease => nameof(GatedDocumentView.AcquireDeleteLeaseAsync);

	private static string ReleaseLease => nameof(GatedDocumentView.ReleaseDeleteLeaseAsync);

	private static string Publish => nameof(GatedDocumentView.PublishPendingEditsAsync);

	private Task<DocumentViewCoordinatorOpenResult> StartOpen(CoordinatorTestHost fixture, IDocumentView view)
	{
		return fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view,
			cancellationToken: TestContext.CancellationToken
		);
	}

	// Attaches a view whose calls complete inside the call, then makes the named members complete later.
	private async Task<(GatedDocumentView View, DocumentSnapshot Snapshot)> AttachGatedAsync(
		CoordinatorTestHost fixture,
		string viewId,
		params string[] yieldOn
	)
	{
		var view = new GatedDocumentView(viewId);

		DocumentViewCoordinatorOpenResult opened = await StartOpen(fixture, view).WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		view.GateOn(yieldOn);
		return (view, opened.Snapshot!);
	}

	private Task<DocumentViewCoordinatorOpenResult> StartCreateUntitled(CoordinatorTestHost fixture, IDocumentView view, string initialText = "new")
	{
		return fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText,
			options: s_openOptions,
			view,
			cancellationToken: TestContext.CancellationToken
		);
	}

	// Tracks a second document in the directory of the fixture without attaching a view to it.
	private async Task<DocumentSnapshot> OpenOtherDocumentAsync(CoordinatorTestHost fixture, string fileName)
	{
		string path = Path.Combine(fixture.FolderPath, fileName);

		await File.WriteAllTextAsync(path, "other", TestContext.CancellationToken);

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenAsync(path, s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		return opened.Snapshot!;
	}

	// Does what a host does to show a view on another document: detaches it, closes it and attaches it to the document.
	private async Task MoveViewAsync(CoordinatorTestHost fixture, GatedDocumentView view, DocumentSnapshot document)
	{
		fixture.Coordinator.DetachView(view);
		await view.CloseAsync();

		DocumentViewCoordinatorOpenResult attached = await fixture.Coordinator.AttachViewAsync(
			document.DocumentUri,
			view,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, attached.Outcome);
	}

	private static DocumentSnapshot StoreSnapshotOf(CoordinatorTestHost fixture)
	{
		Assert.IsTrue(fixture.Store.TryGetSnapshot(TestDocumentUris.Of(fixture.DocumentPath), out DocumentSnapshot? snapshot));
		return snapshot;
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenTheViewOpensLater_RegistersTheViewWhenTheOpenCompletes()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = StartOpen(fixture, view);

		await view.StartedAsync(Open);

		Assert.IsFalse(open.IsCompleted);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
		Assert.AreEqual(0, view.SubscriberCount);

		view.Resume(Open);
		DocumentViewCoordinatorOpenResult result = await open.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("initial", view.Text);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(view));
		Assert.AreEqual(1, view.SubscriberCount);
		Assert.AreEqual(1, fixture.Coordinator.AttachedDocuments.Count);
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenTheDocumentIsClosedWhileTheViewOpens_RefusesTheAttachAndClosesTheView()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = StartOpen(fixture, view);

		await view.StartedAsync(Open);

		// The view is not registered, so nothing blocks the release.
		DocumentViewCoordinatorDocumentResult<DocumentCloseResult> released = await fixture.Coordinator.CloseAsync(
			new DocumentCloseRequest(StoreSnapshotOf(fixture).Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCloseOutcome.Closed, released.StoreResult?.Outcome);

		view.Resume(Open);
		DocumentViewCoordinatorOpenResult result = await open.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
		Assert.AreEqual(0, view.SubscriberCount);
		Assert.IsEmpty(fixture.Coordinator.AttachedDocuments);
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenTheDocumentIsReplacedWhileTheViewOpens_BringsTheViewToTheReplacedText()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = StartOpen(fixture, view);

		await view.StartedAsync(Open);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(StoreSnapshotOf(fixture), "replaced"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);

		view.Resume(Open);
		DocumentViewCoordinatorOpenResult result = await open.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("replaced", result.Snapshot?.Content);
		Assert.AreEqual("replaced", view.Text);
		Assert.AreEqual(replaced.StoreResult!.Snapshot!.Version, fixture.Coordinator.AttachedDocuments.Single().Version);
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenTheOpenFaultsLater_ReportsOpenFailedAndClosesTheView()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = StartOpen(fixture, view);

		await view.StartedAsync(Open);
		view.Fault(Open, new InvalidOperationException("The view cannot open."));

		DocumentViewCoordinatorOpenResult result = await open.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, result.Outcome);
		Assert.AreEqual("The view cannot open.", result.Failure?.Message);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
	}

	[TestMethod]
	public async Task CreateUntitledWithViewAsync_WhenTheOpenFaultsLater_ClosesTheNewDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> create = StartCreateUntitled(fixture, view);

		await view.StartedAsync(Open);

		Assert.ContainsSingle(fixture.Store.GetSnapshots());

		view.Fault(Open, new InvalidOperationException("The view cannot open."));
		DocumentViewCoordinatorOpenResult result = await create.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, result.Outcome);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsEmpty(fixture.Store.GetSnapshots());
		Assert.IsEmpty(fixture.Coordinator.AttachedDocuments);
	}

	[TestMethod]
	public async Task CreateUntitledWithViewAsync_WhenTheViewRefusesTheDocumentLater_ClosesTheNewDocument()
	{
		await using var fixture = new CoordinatorTestHost();

		GatedDocumentView view = new GatedDocumentView("late")
			.GateOn(Open)
			.AnswerOpenWith(new DocumentViewOpenResult(DocumentViewOpenOutcome.Unavailable));

		Task<DocumentViewCoordinatorOpenResult> create = StartCreateUntitled(fixture, view);

		await view.StartedAsync(Open);
		view.Resume(Open);

		DocumentViewCoordinatorOpenResult result = await create.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, result.Outcome);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsEmpty(fixture.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task CreateUntitledWithViewAsync_ForTwoCallsWithOneViewWhileItOpens_ClosesTheDocumentOfTheSecondCall()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> first = StartCreateUntitled(fixture, view, "first");

		await view.StartedAsync(Open);

		Task<DocumentViewCoordinatorOpenResult> second = StartCreateUntitled(fixture, view, "second");

		await TestPolling.UntilAsync(() => fixture.Store.GetSnapshots().Count == 2, s_viewTimeout, "The second call creates its document.");

		view.Resume(Open);

		DocumentViewCoordinatorOpenResult firstResult = await first.WaitAsync(s_viewTimeout);
		DocumentViewCoordinatorOpenResult secondResult = await second.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, firstResult.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, secondResult.Outcome);
		Assert.AreEqual(firstResult.Snapshot?.DocumentKey, Assert.ContainsSingle(fixture.Store.GetSnapshots()).DocumentKey);
		Assert.AreEqual("first", view.Text);
		Assert.AreEqual(1, view.Calls.Count(call => call == "OpenAsync:start"));
		Assert.AreEqual(0, view.CloseCount);
	}

	[TestMethod]
	public async Task CreateUntitledWithViewAsync_WhenTheCallThatHoldsTheViewFails_OpensTheViewForTheWaitingCall()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> first = StartCreateUntitled(fixture, view, "first");

		await view.StartedAsync(Open);

		Task<DocumentViewCoordinatorOpenResult> second = StartCreateUntitled(fixture, view, "second");

		await TestPolling.UntilAsync(() => fixture.Store.GetSnapshots().Count == 2, s_viewTimeout, "The second call creates its document.");

		view.Fault(Open, new InvalidOperationException("The view cannot open."));
		DocumentViewCoordinatorOpenResult firstResult = await first.WaitAsync(s_viewTimeout);

		await view.StartedAsync(Open, count: 2);
		view.Resume(Open);

		DocumentViewCoordinatorOpenResult secondResult = await second.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, firstResult.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, secondResult.Outcome);
		Assert.AreEqual(secondResult.Snapshot?.DocumentKey, Assert.ContainsSingle(fixture.Store.GetSnapshots()).DocumentKey);
		Assert.AreEqual("second", view.Text);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(view));
	}

	[TestMethod]
	public async Task AttachViewAsync_WhenTheTokenIsCanceledWhileTheViewOpens_ReturnsCanceledAtOnceAndClosesTheView()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await OpenOtherDocumentAsync(fixture, "shown.txt");
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		using var cancellation = new CancellationTokenSource();

		Task<DocumentViewCoordinatorOpenResult> attach = fixture.Coordinator.AttachViewAsync(snapshot.DocumentUri, view, cancellation.Token);

		await view.StartedAsync(Open);
		await cancellation.CancelAsync();

		DocumentViewCoordinatorOpenResult result = await attach.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
		Assert.AreEqual(0, view.SubscriberCount);

		view.Resume(Open);
	}

	[TestMethod]
	public async Task AttachViewAsync_WhenTheTokenIsCanceledWhileAnotherAttachOpensTheView_ReturnsCanceledWithoutClosingTheView()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await OpenOtherDocumentAsync(fixture, "shown.txt");
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		using var cancellation = new CancellationTokenSource();

		Task<DocumentViewCoordinatorOpenResult> first = fixture.Coordinator.AttachViewAsync(
			snapshot.DocumentUri,
			view,
			TestContext.CancellationToken
		);

		await view.StartedAsync(Open);

		Task<DocumentViewCoordinatorOpenResult> second = fixture.Coordinator.AttachViewAsync(snapshot.DocumentUri, view, cancellation.Token);

		// The second attach waits for the first one to finish with the view.
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);
		await cancellation.CancelAsync();

		DocumentViewCoordinatorOpenResult secondResult = await second.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, secondResult.Outcome);
		Assert.AreEqual(0, view.CloseCount, "The attach that opens the view still owns it.");

		view.Resume(Open);
		DocumentViewCoordinatorOpenResult firstResult = await first.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, firstResult.Outcome);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(view));
		Assert.AreEqual(1, view.Calls.Count(call => call == "OpenAsync:start"));
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenTheTokenIsCanceledWhileTheViewOpens_ReturnsCanceledAndClosesTheDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);
		using var cancellation = new CancellationTokenSource();

		Task<DocumentViewCoordinatorOpenResult> open = fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view,
			cancellationToken: cancellation.Token
		);

		await view.StartedAsync(Open);
		await cancellation.CancelAsync();

		DocumentViewCoordinatorOpenResult result = await open.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, result.Outcome);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
		Assert.IsEmpty(fixture.Store.GetSnapshots());

		view.Resume(Open);
	}

	[TestMethod]
	public async Task CreateUntitledWithViewAsync_WhenTheTokenIsCanceledWhileTheViewOpens_ReturnsCanceledAndClosesTheNewDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);
		using var cancellation = new CancellationTokenSource();

		Task<DocumentViewCoordinatorOpenResult> create = fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "new",
			options: s_openOptions,
			view,
			cancellationToken: cancellation.Token
		);

		await view.StartedAsync(Open);
		await cancellation.CancelAsync();

		DocumentViewCoordinatorOpenResult result = await create.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, result.Outcome);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
		Assert.IsEmpty(fixture.Store.GetSnapshots());

		view.Resume(Open);
	}

	[TestMethod]
	public async Task StopAsync_WhileTheViewOpens_WaitsForTheAttachAndClosesTheViewItOpened()
	{
		await using var fixture = new CoordinatorTestHost();
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = StartOpen(fixture, view);

		await view.StartedAsync(Open);

		Task stop = fixture.Coordinator.StopAsync();

		Assert.IsFalse(stop.IsCompleted, "The stop waits for the attach in flight.");

		view.Resume(Open);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => open);
		await stop.WaitAsync(s_viewTimeout);

		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
		Assert.AreEqual(0, view.SubscriberCount);
	}

	[TestMethod]
	public async Task StopAsync_WhenAViewClosesLater_CompletesAfterTheCloseAndRefusesNewOperationsMeanwhile()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, _) = await AttachGatedAsync(fixture, "late", Close);

		Task stop = fixture.Coordinator.StopAsync();

		await view.StartedAsync(Close);

		Assert.IsFalse(stop.IsCompleted);
		Assert.AreEqual(0, view.SubscriberCount, "The stop unsubscribes the view before it closes it.");

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => StartOpen(fixture, new GatedDocumentView("another")));

		view.Resume(Close);
		await stop.WaitAsync(s_viewTimeout);

		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
	}

	[TestMethod]
	public async Task StopAsync_WhenAViewCloseFaultsLater_StillCompletes()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, _) = await AttachGatedAsync(fixture, "late", Close);

		Task stop = fixture.Coordinator.StopAsync();

		await view.StartedAsync(Close);
		view.Fault(Close, new InvalidOperationException("The view cannot close."));

		await stop.WaitAsync(s_viewTimeout);

		Assert.AreEqual(0, view.SubscriberCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheLeaseAcquisitionCompletesLater_ChecksTheViewAfterTheAcquisitionAndBlocksOnTypingThatLandedMeanwhile()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcquireLease);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);

		Assert.IsTrue(view.Type("typed while the lease is acquired"), "The barrier does not hold before the entry completed.");
		Assert.IsFalse(delete.IsCompleted);
		Assert.IsTrue(File.Exists(fixture.DocumentPath), "The store is not reached before every entry completed.");

		view.Resume(AcquireLease);
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.IsNull(result.StoreResult);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationIssueKind.PendingEdits, result.ViewSynchronization.Issues.Single().Kind);
		Assert.AreEqual(1, view.ReleaseCount, "The blocked delete releases the lease it acquired.");
		Assert.AreEqual(0, view.LeaseDepth);
		Assert.IsTrue(File.Exists(fixture.DocumentPath));
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(view));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheLeaseAcquisitionCompletesLater_DeletesAfterTheAcquisitionHoldsTheBarrier()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcquireLease);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);
		view.Resume(AcquireLease);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.IsFalse(File.Exists(fixture.DocumentPath));
		Assert.AreEqual(1, view.ReleaseCount);
		Assert.AreEqual(0, view.LeaseDepth);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));

		Assert.AreSequenceEqual(
			[
				"AcquireDeleteLeaseAsync:start",
				"AcquireDeleteLeaseAsync:end",
				"ReleaseDeleteLeaseAsync:start",
				"ReleaseDeleteLeaseAsync:end",
				"CloseAsync:start",
				"CloseAsync:end",
			],

			view.Calls.Where(call => !call.StartsWith("OpenAsync", StringComparison.Ordinal))
		);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheLeaseReleaseCompletesLater_ClosesTheViewAfterTheRelease()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", ReleaseLease);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(ReleaseLease);

		Assert.IsFalse(delete.IsCompleted);
		Assert.AreEqual(0, view.CloseCount, "The view closes after its lease was released.");

		view.Resume(ReleaseLease);
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenACapturedViewIsAttachedToAnotherDocumentWhileTheLeaseAcquisitionIsPending_LeavesThatViewOpen()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcquireLease);

		DocumentSnapshot other = await OpenOtherDocumentAsync(fixture, "other.txt");

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);
		await MoveViewAsync(fixture, view, other);

		view.Resume(AcquireLease);
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.AreEqual(1, view.CloseCount, "Only the host closed the view.");
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(view));
		Assert.AreSame(view, Assert.ContainsSingle(fixture.Coordinator.GetAttachedViews(other.DocumentUri)));
		Assert.AreEqual(other.DocumentKey, view.Held?.DocumentKey);
		Assert.AreEqual(0, view.LeaseDepth);
	}

	[TestMethod]
	public async Task DeleteFolderAsync_WhenACapturedViewIsAttachedToAnotherDocumentWhileTheLeaseAcquisitionIsPending_LeavesThatViewOpen()
	{
		await using var fixture = new CoordinatorTestHost();

		string directory = Path.Combine(fixture.FolderPath, "removed");

		Directory.CreateDirectory(directory);

		string path = Path.Combine(directory, "inside.txt");

		await File.WriteAllTextAsync(path, "inside", TestContext.CancellationToken);

		var view = new GatedDocumentView("late");

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: path,
			options: s_openOptions,
			view,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		view.GateOn(AcquireLease);

		DocumentSnapshot other = await OpenOtherDocumentAsync(fixture, "kept.txt");

		Task<DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>> delete = fixture.Coordinator.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(directory),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);
		await MoveViewAsync(fixture, view, other);

		view.Resume(AcquireLease);
		DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.IsFalse(Directory.Exists(directory));
		Assert.AreEqual(1, view.CloseCount, "Only the host closed the view.");
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(view));
		Assert.AreSame(view, Assert.ContainsSingle(fixture.Coordinator.GetAttachedViews(other.DocumentUri)));
		Assert.AreEqual(0, view.LeaseDepth);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenAViewWasDetachedMeanwhile_StillClosesIt()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcquireLease);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);

		fixture.Coordinator.DetachView(view);

		view.Resume(AcquireLease);
		await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(1, view.CloseCount, "A detached view that showed the deleted document is closed.");
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenAnotherViewRejectsTheLeaseWhileAnAcquisitionCompletesLater_RollsBackAfterThatAcquisition()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcquireLease);

		var rejecting = new FakeCoordinatorView(fixture, "rejecting") { BlockDeleteLease = true };

		await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: rejecting,
			cancellationToken: TestContext.CancellationToken
		);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);

		Assert.AreEqual(0, view.ReleaseCount, "The rollback waits for the entry that is still pending.");

		view.Resume(AcquireLease);
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.IsNull(result.StoreResult);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization.Outcome);
		Assert.Contains("rejecting", ViewIdsOf(result.ViewSynchronization));
		Assert.AreEqual(1, view.ReleaseCount);
		Assert.AreEqual(0, view.LeaseDepth);
		Assert.IsTrue(File.Exists(fixture.DocumentPath));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheLeaseAcquisitionFaultsLater_BlocksWithTheExceptionAndReleasesNothingItNeverAcquired()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcquireLease);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);
		view.Fault(AcquireLease, new InvalidOperationException("The view cannot acquire the lease."));

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.IsNull(result.StoreResult);
		Assert.AreEqual(DocumentViewOperationFailureCodes.DeleteLeaseFailed, result.ViewSynchronization.Issues.Single().Failure?.Code);
		Assert.AreEqual(0, view.ReleaseCount);
		Assert.IsTrue(File.Exists(fixture.DocumentPath));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenAReplacementReachesTheStoreWhileTheLeaseAcquisitionIsPending_ReleasesTheLeaseAfterTheStaleDelete()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcquireLease);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(snapshot, "replaced"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);

		view.Resume(AcquireLease);
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentDeleteOutcome.StaleVersion, result.StoreResult?.Outcome);
		Assert.AreEqual(1, view.ReleaseCount);
		Assert.AreEqual(0, view.LeaseDepth);
		Assert.AreEqual("replaced", view.Text);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(view));
		Assert.IsTrue(File.Exists(fixture.DocumentPath));
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_WhenTheViewPublishesLater_WaitsForTheRaiseAndTheApply()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, _) = await AttachGatedAsync(fixture, "late", Publish);

		Assert.IsTrue(view.Type("typed"));

		Task<DocumentViewCoordinatorPublicationResult> publish = fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(fixture.DocumentPath),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Publish);

		Assert.IsFalse(publish.IsCompleted);
		Assert.AreEqual("initial", StoreSnapshotOf(fixture).Content);

		view.Resume(Publish);
		DocumentViewCoordinatorPublicationResult result = await publish.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);
		Assert.AreEqual("typed", result.Snapshot?.Content);
		Assert.AreEqual("typed", StoreSnapshotOf(fixture).Content);
		Assert.IsFalse(view.HasPendingEdits);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_ForTwoCallsWhilePublicationsAreOutstanding_CompletesBothWithTheOnePublishedText()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, _) = await AttachGatedAsync(fixture, "late", Publish);

		Assert.IsTrue(view.Type("typed"));
		DocumentUri uri = TestDocumentUris.Of(fixture.DocumentPath);

		Task<DocumentViewCoordinatorPublicationResult> first = fixture.Coordinator.PublishPendingEditsAsync(uri, TestContext.CancellationToken);
		Task<DocumentViewCoordinatorPublicationResult> second = fixture.Coordinator.PublishPendingEditsAsync(uri, TestContext.CancellationToken);

		await view.StartedAsync(Publish, count: 2);

		view.Resume(Publish);
		DocumentViewCoordinatorPublicationResult firstResult = await first.WaitAsync(s_viewTimeout);

		view.Resume(Publish);
		DocumentViewCoordinatorPublicationResult secondResult = await second.WaitAsync(s_viewTimeout);

		Assert.AreEqual("typed", firstResult.Snapshot?.Content);
		Assert.AreEqual("typed", secondResult.Snapshot?.Content);
		Assert.AreEqual(firstResult.Snapshot?.Version, secondResult.Snapshot?.Version, "The second publication found nothing left to publish.");
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_WhenTheTokenIsCanceledWhileTheViewPublishes_ReturnsCanceledAtOnce()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, _) = await AttachGatedAsync(fixture, "late", Publish);
		using var cancellation = new CancellationTokenSource();

		Assert.IsTrue(view.Type("typed"));

		Task<DocumentViewCoordinatorPublicationResult> publish = fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(fixture.DocumentPath),
			cancellation.Token
		);

		await view.StartedAsync(Publish);
		await cancellation.CancelAsync();

		DocumentViewCoordinatorPublicationResult result = await publish.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Canceled, result.ViewSynchronization.Outcome);
		Assert.IsNull(result.Snapshot);

		// The view finishes its publication later, and the store applies what it raised.
		view.Resume(Publish);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_WhenThePublicationFaultsLater_BlocksWithTheException()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, _) = await AttachGatedAsync(fixture, "late", Publish);

		Assert.IsTrue(view.Type("typed"));

		Task<DocumentViewCoordinatorPublicationResult> publish = fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(fixture.DocumentPath),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Publish);
		view.Fault(Publish, new InvalidOperationException("The view cannot publish."));

		DocumentViewCoordinatorPublicationResult result = await publish.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewPublishFailed, result.ViewSynchronization.Issues.Single().Failure?.Code);
		Assert.IsNull(result.Snapshot);
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheViewRefreshesLater_ReplacesInTheActionOfTheCheckAndEndsAfterTheRefresh()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", Refresh);

		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> replace = fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(snapshot, "replaced"),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh);

		Assert.AreEqual(
			"replaced",
			StoreSnapshotOf(fixture).Content,
			"The check and the replacement are one step, so the store already holds the text."
		);

		Assert.IsFalse(replace.IsCompleted);
		Assert.AreEqual("initial", view.Text);

		view.Resume(Refresh);
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> result = await replace.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);
		Assert.AreEqual("replaced", view.Text);
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTwoRefreshesOfOneViewFinishOutOfOrder_LeavesTheViewOnTheNewestSnapshot()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", Refresh);

		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> first = fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(snapshot, "first"),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh);

		DocumentSnapshot afterFirst = StoreSnapshotOf(fixture);

		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> second = fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(afterFirst, "second"),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh, count: 2);

		// The refresh to the newer snapshot finishes first, and the older one finishes after it.
		view.Resume(Refresh, newest: true);
		await second.WaitAsync(s_viewTimeout);

		view.Resume(Refresh);
		await first.WaitAsync(s_viewTimeout);

		Assert.AreEqual("second", view.Text);
		Assert.AreEqual(StoreSnapshotOf(fixture).Version, fixture.Coordinator.AttachedDocuments.Single().Version);
		Assert.IsFalse(fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri).Count == 0);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheViewAcknowledgesLater_FollowsAReplacementThatReachedTheMovedDocumentMeanwhile()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcknowledgeIdentity);

		string destinationPath = Path.Combine(fixture.FolderPath, "renamed.txt");

		Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> rename = fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcknowledgeIdentity);

		// The registration still names the old path, so a replacement of the moved document finds no view to refresh.
		Assert.IsTrue(fixture.Store.TryGetSnapshot(TestDocumentUris.Of(destinationPath), out DocumentSnapshot? moved));

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(moved, "after the rename"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreEqual("initial", view.Text);

		view.Resume(AcknowledgeIdentity);
		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> result = await rename.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);
		Assert.AreEqual("after the rename", view.Text);
		Assert.HasCount(1, fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(destinationPath)));
		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri));
	}

	[TestMethod]
	public async Task RenameAsync_WhenTwoRenamesAreAcknowledgedInReverseOrder_KeepsTheViewRegisteredAtTheNewestPath()
	{
		await using var fixture = new CoordinatorTestHost();
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", AcknowledgeIdentity);

		string firstPath = Path.Combine(fixture.FolderPath, "first.txt");
		string secondPath = Path.Combine(fixture.FolderPath, "second.txt");

		Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> first = fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, firstPath),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcknowledgeIdentity);

		Assert.IsTrue(fixture.Store.TryGetSnapshot(TestDocumentUris.Of(firstPath), out DocumentSnapshot? afterFirst));

		Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> second = fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(afterFirst.Identity, afterFirst.OnDiskStamp, secondPath),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcknowledgeIdentity, count: 2);

		// The acknowledgment of the newer rename finishes first, and the older one finishes after it.
		view.Resume(AcknowledgeIdentity, newest: true);
		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> secondResult = await second.WaitAsync(s_viewTimeout);

		view.Resume(AcknowledgeIdentity);
		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> firstResult = await first.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, secondResult.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, firstResult.ViewSynchronization.Outcome);
		Assert.HasCount(1, fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(secondPath)));
		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(firstPath)));
		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri));
		Assert.AreEqual(secondResult.StoreResult.Snapshot!.Version, view.Held?.Version);
		Assert.AreEqual(TestDocumentUris.Of(secondPath).ToString(), fixture.Coordinator.AttachedDocuments.Single().DocumentUri.ToString());
	}

	[TestMethod]
	public async Task SaveAsync_WhenTheViewRefreshesLater_ComposesTheReportAfterTheRefreshOnTheThreadOfTheViews()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "late", Refresh);

		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> replace = fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(snapshot, "dirty"),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh);
		view.Resume(Refresh);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await replace.WaitAsync(s_viewTimeout);

		// The replacement's own refresh finished. The commit moves the persisted version, so the view is refreshed once more.
		DocumentSnapshot dirty = replaced.StoreResult!.Snapshot!;
		int touchesBefore = view.Touches.Length;

		Task<DocumentViewCoordinatorDocumentResult<DocumentSaveResult>> commit = fixture.Coordinator.SaveAsync(
			new DocumentSaveRequest(dirty.Identity, dirty.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh, count: 2);

		Assert.IsFalse(commit.IsCompleted, "The report waits for the refresh.");

		view.Resume(Refresh);
		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> result = await commit.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentSaveOutcome.Saved, result.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);

		(string What, int ThreadId)[] touches = [.. view.Touches.Skip(touchesBefore)];

		Assert.IsTrue(touches.Any(touch => touch.What == nameof(GatedDocumentView.HasPendingEdits)), "The report reads the state of the view.");

		Assert.IsTrue(
			touches.All(touch => touch.ThreadId == fixture.PumpThreadId),
			"The coordinator reads and calls the view only on its dispatcher thread."
		);
	}
}
