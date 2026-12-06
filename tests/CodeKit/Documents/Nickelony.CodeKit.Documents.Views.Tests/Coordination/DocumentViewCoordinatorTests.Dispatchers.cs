using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// The coordinator runs on one dispatcher thread, and its views belong to dispatchers of their own, as views in windows on other UI threads do. Each
// test holds the coordinator inside a call of a view on another thread, or reads the state of such a view, and races a second operation into that
// window. A section stays closed there as it does for a view that completes later, and every touch of a view happens on the thread of its dispatcher.
public sealed partial class DocumentViewCoordinatorTests
{
	private sealed class Windows : IAsyncDisposable
	{
		private readonly DedicatedThreadDispatcher _coordinatorThread = new("coordinator");

		internal Windows(Func<IDocumentStore, IDocumentStore>? wrapStore = null)
		{
			WindowA = new DedicatedThreadDispatcher("window-a");
			WindowB = new DedicatedThreadDispatcher("window-b");

			CoordinatorThreadId = _coordinatorThread.Invoke(() => Environment.CurrentManagedThreadId);
			ThreadA = WindowA.Invoke(() => Environment.CurrentManagedThreadId);
			ThreadB = WindowB.Invoke(() => Environment.CurrentManagedThreadId);

			Host = new CoordinatorTestHost(customDispatch: action => _coordinatorThread.InvokeAsync(action), wrapStore: wrapStore);
		}

		internal CoordinatorTestHost Host { get; }

		internal DedicatedThreadDispatcher WindowA { get; }

		internal DedicatedThreadDispatcher WindowB { get; }

		internal int CoordinatorThreadId { get; }

		internal int ThreadA { get; }

		internal int ThreadB { get; }

		public async ValueTask DisposeAsync()
		{
			await Host.DisposeAsync();

			WindowA.Dispose();
			WindowB.Dispose();
			_coordinatorThread.Dispose();
		}
	}

	// Attaches one view in each window to the document of the fixture, and then makes the named members complete later.
	private async Task<(GatedWindowView A, GatedWindowView B, DocumentSnapshot Snapshot)> AttachTwoWindowsAsync(
		Windows windows,
		params string[] yieldOn
	)
	{
		var a = new GatedWindowView("a", windows.WindowA);
		var b = new GatedWindowView("b", windows.WindowB);

		DocumentViewCoordinatorOpenResult opened = await StartOpen(windows.Host, a).WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		DocumentViewCoordinatorOpenResult attached = await windows
			.Host.Coordinator.AttachViewAsync(opened.Snapshot!.DocumentUri, b, TestContext.CancellationToken)
			.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, attached.Outcome);

		a.GateOn(yieldOn);
		b.GateOn(yieldOn);

		return (a, b, opened.Snapshot);
	}

	// Every member the coordinator read or started on the view, except the id, which any thread may read, ran on the thread of the view's dispatcher.
	private static void AssertTouchedOnlyOn(GatedWindowView view, int threadId)
	{
		(string What, int ThreadId)[] touches = [.. view.Touches.Where(touch => touch.What != nameof(IDocumentView.ViewId))];

		Assert.IsTrue(touches.Length > 0, "The coordinator touched the view.");

		string[] elsewhere = [.. touches.Where(touch => touch.ThreadId != threadId).Select(touch => touch.What)];

		Assert.IsEmpty(elsewhere, $"These members of {view.ViewId} ran off the thread of its dispatcher: {string.Join(", ", elsewhere)}.");
	}

	[TestMethod]
	public async Task Operations_ForTwoViewsOnTwoDispatchers_TouchEachViewOnlyOnTheThreadOfItsDispatcher()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(snapshot, "replaced"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, replaced.ViewSynchronization.Outcome);
		Assert.AreEqual("replaced", a.Text);
		Assert.AreEqual("replaced", b.Text);

		Assert.IsTrue(a.Type("typed"));

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(fixture.DocumentPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.AreEqual("typed", b.Text);

		DocumentSnapshot current = StoreSnapshotOf(fixture);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(current.Identity, current.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.StoreResult?.Outcome);

		foreach (GatedWindowView view in new[] { a, b })
		{
			Assert.AreEqual(1, view.CloseCount);

			Assert.IsLessThan(
				Array.IndexOf(view.Calls, "CloseAsync:start"),
				Array.IndexOf(view.Calls, "ReleaseDeleteLeaseAsync:end"),
				"The lease is released before the close."
			);
		}

		AssertTouchedOnlyOn(a, windows.ThreadA);
		AssertTouchedOnlyOn(b, windows.ThreadB);
	}

	[TestMethod]
	public async Task ReplaceAsync_ForAViewThatCarriesTheDispatcherOfTheCoordinator_TouchesItOnTheThreadOfTheCoordinator()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		var view = new GatedWindowView("inline", fixture.Dispatcher);

		DocumentViewCoordinatorOpenResult opened = await StartOpen(fixture, view).WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		await fixture.Coordinator.ReplaceAsync(ReplaceRequest(opened.Snapshot!, "replaced"), TestContext.CancellationToken);

		Assert.AreEqual("replaced", view.Text);
		AssertTouchedOnlyOn(view, windows.CoordinatorThreadId);
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenAViewInAnotherWindowOpensLater_RegistersItAfterItsOpenAndBringsItToWhatReachedTheStoreMeanwhile()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		var a = new GatedWindowView("a", windows.WindowA);
		var b = new GatedWindowView("b", windows.WindowB);

		a.GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = StartOpen(fixture, a);

		await a.StartedAsync(Open);

		Assert.IsFalse(open.IsCompleted);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(a));

		DocumentViewCoordinatorOpenResult attachedB = await fixture
			.Coordinator.AttachViewAsync(TestDocumentUris.Of(fixture.DocumentPath), b, TestContext.CancellationToken)
			.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, attachedB.Outcome);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(StoreSnapshotOf(fixture), "replaced"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreEqual("replaced", b.Text);

		a.Resume(Open);
		DocumentViewCoordinatorOpenResult result = await open.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("replaced", result.Snapshot?.Content);
		Assert.AreEqual("replaced", a.Text);
		Assert.HasCount(2, fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(fixture.DocumentPath)));

		AssertTouchedOnlyOn(a, windows.ThreadA);
		AssertTouchedOnlyOn(b, windows.ThreadB);
	}

	[TestMethod]
	public async Task AttachViewAsync_ForOneViewInAnotherWindowWhileItOpens_WaitsForTheFirstAttachAndOpensTheViewOnce()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		DocumentSnapshot snapshot = await OpenOtherDocumentAsync(fixture, "shown.txt");
		var view = new GatedWindowView("a", windows.WindowA);

		view.GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> first = fixture.Coordinator.AttachViewAsync(
			snapshot.DocumentUri,
			view,
			TestContext.CancellationToken
		);

		await view.StartedAsync(Open);

		Task<DocumentViewCoordinatorOpenResult> second = fixture.Coordinator.AttachViewAsync(
			snapshot.DocumentUri,
			view,
			TestContext.CancellationToken
		);

		// The second attach holds no claim on the view, so it waits for the first one to finish with it.
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.IsFalse(second.IsCompleted);

		view.Resume(Open);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, (await first.WaitAsync(s_viewTimeout)).Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, (await second.WaitAsync(s_viewTimeout)).Outcome);
		Assert.AreEqual(1, view.Calls.Count(call => call == "OpenAsync:start"));

		AssertTouchedOnlyOn(view, windows.ThreadA);
	}

	[TestMethod]
	public async Task CloseAsync_WithViewsInTwoWindows_IsBlockedByEachRegisteredViewAndNotByAnAttachThatIsStillOpening()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		string[] calls = a.Calls;

		DocumentViewCoordinatorDocumentResult<DocumentCloseResult> blocked = await fixture.Coordinator.CloseAsync(
			new DocumentCloseRequest(snapshot.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, blocked.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["a", "b"], ViewIdsOf(blocked.ViewSynchronization));
		Assert.AreSequenceEqual(calls, a.Calls);

		fixture.Coordinator.DetachView(a);
		fixture.Coordinator.DetachView(b);

		var late = new GatedWindowView("late", windows.WindowB);

		late.GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = fixture.Coordinator.AttachViewAsync(snapshot.DocumentUri, late, TestContext.CancellationToken);

		await late.StartedAsync(Open);

		// The view is not registered, so nothing blocks the release.
		DocumentViewCoordinatorDocumentResult<DocumentCloseResult> released = await fixture.Coordinator.CloseAsync(
			new DocumentCloseRequest(snapshot.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCloseOutcome.Closed, released.StoreResult?.Outcome);

		late.Resume(Open);
		DocumentViewCoordinatorOpenResult result = await open.WaitAsync(s_viewTimeout);

		// The retry of the open finds no document at the URI, which an attach to a URI reports as not found.
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.NotFound, result.Outcome);
		Assert.AreEqual(1, late.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(late));

		AssertTouchedOnlyOn(late, windows.ThreadB);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTypingLandsInAWindowBeforeItsLeaseAcquisitionCompletes_BlocksTheDeleteAndRollsBackTheLeaseOfEveryWindow()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		a.GateOn(AcquireLease);

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await a.StartedAsync(AcquireLease);
		await TestPolling.UntilAsync(() => b.LeaseDepth == 1, s_viewTimeout, "The view in the second window acquired its lease.");

		// The lease of the second window refuses typing, and the first window has not acquired its lease yet.
		Assert.IsFalse(b.Type("refused"));
		Assert.IsTrue(a.Type("typed"));
		Assert.IsFalse(delete.IsCompleted);

		a.Resume(AcquireLease);
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["a"], ViewIdsOf(result.ViewSynchronization));
		Assert.AreEqual(DocumentViewSynchronizationIssueKind.PendingEdits, result.ViewSynchronization.Issues.Single().Kind);
		Assert.IsTrue(File.Exists(fixture.DocumentPath));
		Assert.AreEqual(1, a.ReleaseCount);
		Assert.AreEqual(1, b.ReleaseCount);
		Assert.AreEqual(0, a.LeaseDepth);
		Assert.AreEqual(0, b.LeaseDepth);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(a));
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(b));

		AssertTouchedOnlyOn(a, windows.ThreadA);
		AssertTouchedOnlyOn(b, windows.ThreadB);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_WhenTypingLandsInAWindowAfterItsPublicationEnded_ReportsThatWindowAsBlocking()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, _) = await AttachTwoWindowsAsync(windows, Publish);

		Assert.IsTrue(a.Type("typed"));

		Task<DocumentViewCoordinatorPublicationResult> publish = fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(fixture.DocumentPath),
			TestContext.CancellationToken
		);

		await a.StartedAsync(Publish);
		await b.StartedAsync(Publish);

		// The second window has nothing to publish, and its publication ends before the first one raises its edit.
		b.Resume(Publish);

		await TestPolling.UntilAsync(
			() => b.Calls.Contains("PublishPendingEditsAsync:end"),
			s_viewTimeout,
			"The publication of the second window ended."
		);

		Assert.IsFalse(publish.IsCompleted, "The call waits for the publication of the first window.");
		Assert.IsTrue(b.Type("late"));

		a.Resume(Publish);
		DocumentViewCoordinatorPublicationResult result = await publish.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["b"], ViewIdsOf(result.ViewSynchronization));
		Assert.AreEqual(DocumentViewSynchronizationIssueKind.PendingEdits, result.ViewSynchronization.Issues.Single().Kind);
		Assert.AreEqual("typed", StoreSnapshotOf(fixture).Content, "The edit of the first window reached the store.");
		Assert.AreEqual("late", b.Text, "The second window keeps its typing.");

		AssertTouchedOnlyOn(a, windows.ThreadA);
		AssertTouchedOnlyOn(b, windows.ThreadB);
	}

	[TestMethod]
	public async Task RenameAsync_WhenAViewInAnotherWindowAcknowledgesLater_FollowsAReplacementThatReachedTheMovedDocumentInEveryWindow()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		a.GateOn(AcknowledgeIdentity);

		string destinationPath = Path.Combine(fixture.FolderPath, "renamed.txt");

		Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> rename = fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		await a.StartedAsync(AcknowledgeIdentity);

		// The registrations still name the old path, so a replacement of the moved document finds no view to refresh.
		Assert.IsTrue(fixture.Store.TryGetSnapshot(TestDocumentUris.Of(destinationPath), out DocumentSnapshot? moved));

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(moved, "after the rename"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreEqual("initial", a.Text);

		a.Resume(AcknowledgeIdentity);
		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> result = await rename.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);
		Assert.AreEqual("after the rename", a.Text);
		Assert.AreEqual("after the rename", b.Text);
		Assert.HasCount(2, fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(destinationPath)));
		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri));

		AssertTouchedOnlyOn(a, windows.ThreadA);
		AssertTouchedOnlyOn(b, windows.ThreadB);
	}

	[TestMethod]
	public async Task StopAsync_WhenViewsInTwoWindowsCloseLater_CompletesAfterBothClosesAndRefusesNewOperationsMeanwhile()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, _) = await AttachTwoWindowsAsync(windows, Close);

		Task stop = fixture.Coordinator.StopAsync();

		await a.StartedAsync(Close);
		await b.StartedAsync(Close);

		Assert.IsFalse(stop.IsCompleted);
		Assert.AreEqual(0, a.SubscriberCount, "The stop unsubscribes the views before it closes them.");
		Assert.AreEqual(0, b.SubscriberCount);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => StartOpen(fixture, new GatedWindowView("another", windows.WindowA)));

		a.Resume(Close);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.IsFalse(stop.IsCompleted, "The stop waits for the close in the second window.");

		b.Resume(Close);
		await stop.WaitAsync(s_viewTimeout);

		Assert.AreEqual(1, a.CloseCount);
		Assert.AreEqual(1, b.CloseCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(a));
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(b));

		AssertTouchedOnlyOn(a, windows.ThreadA);
		AssertTouchedOnlyOn(b, windows.ThreadB);
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTypingLandsInAWindowBetweenTheCheckAndTheStoreCall_KeepsTheTypingAndReportsTheWindow()
	{
		RecordingDocumentStore? recording = null;

		await using var windows = new Windows(wrapStore: store => recording = new RecordingDocumentStore(store));
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		// The check of the views ran on their threads before this call, and the typing lands in the window the check does not cover.
		recording!.OnMember = member =>
		{
			if (member == nameof(IDocumentStore.Replace))
				Assert.IsTrue(b.Type("typed in the second window"));
		};

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> result = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(snapshot, "replaced"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, result.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["b"], ViewIdsOf(result.ViewSynchronization));
		Assert.AreEqual(DocumentViewSynchronizationIssueKind.PendingEdits, result.ViewSynchronization.Issues.Single().Kind);
		Assert.AreEqual("replaced", a.Text);
		Assert.AreEqual("typed in the second window", b.Text, "The refresh keeps the typing of the window.");

		AssertTouchedOnlyOn(a, windows.ThreadA);
		AssertTouchedOnlyOn(b, windows.ThreadB);
	}
}
