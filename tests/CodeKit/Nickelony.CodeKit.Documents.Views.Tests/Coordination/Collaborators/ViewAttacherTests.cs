using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Covers the view attacher's rejection checks, registration step and subscription undo directly.</summary>
[TestClass]
public sealed class ViewAttacherTests
{
	private const string UnreportedIdMessage = "The view did not report a view id.";

	private sealed class TestHost
	{
		internal TestHost()
		{
			Gate = new StopGate<Task>(SyncRoot);

			Tracker = new ViewTracker(
				owner: this,
				SyncRoot,
				stopGate: Gate,
				options: new DocumentStoreOptions { DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseSensitive } },
				onApplyRequested: static (_, _) => { }
			);

			Attacher = new ViewAttacher(Tracker, Probe.Dispatch, Documents);
		}

		internal object SyncRoot { get; } = new();

		internal StopGate<Task> Gate { get; }

		internal ViewTracker Tracker { get; }

		internal RecordingViewDispatcher Probe { get; } = new();

		internal StubDocumentReader Documents { get; } = new();

		internal ViewAttacher Attacher { get; }

		// Creates a tracked document: the reader answers its snapshot, as the store does for a document it tracks.
		internal DocumentSnapshot Document(string documentId = "doc", long version = 1)
		{
			DocumentSnapshot snapshot = TestSnapshots.Create(documentId, content: "content", version);

			Documents.Snapshots[snapshot.DocumentUri] = snapshot;
			return snapshot;
		}

		internal static DocumentOpenResult Opened(DocumentSnapshot snapshot) => new(DocumentOpenOutcome.Opened, snapshot);

		internal ViewEntry Register(IDocumentView view, DocumentSnapshot snapshot) =>
			Tracker.Register(view, view.ViewId, snapshot).Entry ?? throw new InvalidOperationException("The view was not registered.");

		// Registers a view the way an attach leaves it: opened on the document, so it reports a document key.
		internal ViewEntry RegisterOpened(FakeDocumentView view, DocumentSnapshot snapshot)
		{
			view.Open(snapshot);
			return Register(view, snapshot);
		}
	}

	[TestMethod]
	public async Task FindRejectionAsync_ForACleanUnattachedView_ReturnsNull()
	{
		var fixture = new TestHost();

		FakeDocumentView view = fixture.Probe.Watch(new FakeDocumentView("a"));

		Assert.IsNull(await fixture.Attacher.FindRejectionAsync(view).ConfigureAwait(false));
		Assert.AreEqual(1, fixture.Probe.DispatchCount);
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task FindRejectionAsync_WhenTheViewIdThrows_RejectsTheViewWithTheOpenFailureAndTheException()
	{
		var fixture = new TestHost();

		DocumentViewCoordinatorOpenResult? rejection = await fixture
			.Attacher.FindRejectionAsync(new FakeDocumentView("a") { ThrowOnViewId = true })
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewUnavailable, rejection?.Outcome);
		Assert.IsNull(rejection?.Snapshot);
		Assert.AreEqual(DocumentViewOperationFailureCodes.OpenFailed, rejection?.Failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(rejection?.Failure?.Exception);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public async Task FindRejectionAsync_WhenTheViewIdIsBlank_RejectsTheViewWithTheUnreportedIdMessage(string viewId)
	{
		var fixture = new TestHost();

		DocumentViewCoordinatorOpenResult? rejection = await fixture.Attacher.FindRejectionAsync(new FakeDocumentView(viewId)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewUnavailable, rejection?.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.OpenFailed, rejection?.Failure?.Code);
		Assert.AreEqual(UnreportedIdMessage, rejection?.Failure?.Message);
	}

	[TestMethod]
	public async Task FindRejectionAsync_ForARegisteredView_ReportsAlreadyOpenWithTheSnapshotOfItsDocument()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		DocumentSnapshot snapshot = fixture.Document();

		fixture.RegisterOpened(view, snapshot);

		DocumentViewCoordinatorOpenResult? rejection = await fixture.Attacher.FindRejectionAsync(view).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, rejection?.Outcome);
		Assert.AreSame(snapshot, rejection?.Snapshot);
	}

	[TestMethod]
	public async Task FindRejectionAsync_ForARegisteredViewWhoseDocumentIsNotTracked_ReportsAlreadyOpenWithoutASnapshot()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.RegisterOpened(view, TestSnapshots.Create("untracked", "content"));

		DocumentViewCoordinatorOpenResult? rejection = await fixture.Attacher.FindRejectionAsync(view).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, rejection?.Outcome);
		Assert.IsNull(rejection?.Snapshot);
	}

	[TestMethod]
	public async Task FindRejectionAsync_ForAnotherViewHoldingTheViewId_ReportsViewInUse()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("dup"), fixture.Document());

		DocumentViewCoordinatorOpenResult? rejection = await fixture.Attacher.FindRejectionAsync(new FakeDocumentView("dup")).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewInUse, rejection?.Outcome);
		Assert.IsNull(rejection?.Snapshot);
		Assert.IsNull(rejection?.Failure);
	}

	[TestMethod]
	public async Task FindRejectionAsync_ForAViewThatHoldsADocumentEditsOrAConflict_ReportsViewUnavailableWithoutAFailure()
	{
		var fixture = new TestHost();

		FakeDocumentView[] views =
		[
			new("attached") { DocumentKey = new DocumentKey(Guid.NewGuid()) },
			new("edited") { HasPendingEdits = true },
			new("conflicted") { HasConflict = true },
		];

		foreach (FakeDocumentView view in views)
		{
			DocumentViewCoordinatorOpenResult? rejection = await fixture.Attacher.FindRejectionAsync(view).ConfigureAwait(false);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewUnavailable, rejection?.Outcome, view.ViewId);
			Assert.IsNull(rejection?.Failure, view.ViewId);
		}
	}

	[TestMethod]
	public async Task FindRejectionAsync_WhenTheStateProbeThrows_ReportsViewUnavailableWithTheException()
	{
		var fixture = new TestHost();

		DocumentViewCoordinatorOpenResult? rejection = await fixture
			.Attacher.FindRejectionAsync(new FakeDocumentView("a") { ThrowOnStateProbe = true })
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewUnavailable, rejection?.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.OpenFailed, rejection?.Failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(rejection?.Failure?.Exception);
	}

	[TestMethod]
	public async Task AttachAsync_ForAStoreOutcomeThatDidNotOpenTheDocument_ReportsTheMappedOutcomeWithTheStoreFailure()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");
		var failure = new DocumentOperationFailure(DocumentOperationFailureCodes.LoadFailed, "The file could not be read.");
		var missing = new DocumentOpenResult(DocumentOpenOutcome.NotFound, null);
		var failed = new DocumentOpenResult(DocumentOpenOutcome.LoadFailed, null, failure);

		DocumentViewCoordinatorOpenResult notFound = await fixture.Attacher.AttachAsync(view, missing).ConfigureAwait(false);
		DocumentViewCoordinatorOpenResult loadFailed = await fixture.Attacher.AttachAsync(view, failed).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.NotFound, notFound.Outcome);
		Assert.AreSame(missing, notFound.StoreResult);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.LoadFailed, loadFailed.Outcome);
		Assert.AreSame(failure, loadFailed.Failure);
		Assert.IsNull(loadFailed.Snapshot);
		Assert.AreEqual(0, view.OpenCount);
		Assert.AreEqual(0, view.CloseCount);
	}

	[TestMethod]
	public async Task AttachAsync_ForAnOpenedDocumentWithoutASnapshot_Throws()
	{
		var fixture = new TestHost();

		await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() =>
				fixture.Attacher.AttachAsync(new FakeDocumentView("a"), new DocumentOpenResult(DocumentOpenOutcome.Opened, null))
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	[DataRow(DocumentOpenOutcome.Opened)]
	[DataRow(DocumentOpenOutcome.AlreadyOpen)]
	public async Task AttachAsync_ForAnOpenedDocument_RegistersTheViewAndSubscribesToItsApplyRequests(DocumentOpenOutcome storeOutcome)
	{
		var fixture = new TestHost();

		FakeDocumentView view = fixture.Probe.Watch(new FakeDocumentView("a"));
		DocumentSnapshot snapshot = fixture.Document();

		var openResult = new DocumentOpenResult(storeOutcome, snapshot);

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, openResult).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.AreSame(openResult, result.StoreResult);
		Assert.AreEqual(snapshot.DocumentUri, fixture.Tracker.GetDocumentUri(view));
		Assert.AreEqual(1, view.OpenCount);
		Assert.AreEqual(1, view.SubscriberCount);
		Assert.AreEqual(0, view.CloseCount);
		Assert.AreEqual(1, fixture.Probe.DispatchCount);
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheStoreMovedOnSinceTheOpen_OpensAndRegistersTheViewOnTheNewestSnapshot()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		DocumentSnapshot loaded = fixture.Document(version: 1);

		// A replacement reached the store after the open returned its snapshot, and found no view of this document to refresh.
		DocumentSnapshot newest = TestSnapshots.Create(documentUri: loaded.DocumentUri, content: "edited", version: 2, documentKey: loaded.DocumentKey);

		fixture.Documents.Snapshots[loaded.DocumentUri] = newest;

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(loaded)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreSame(newest, result.Snapshot);
		Assert.AreSame(newest, view.LastOpenSnapshot);
		Assert.IsFalse(fixture.Tracker.IsBehind(view, newest));
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheStoreHoldsAnotherDocumentInstanceAtThePath_RefusesTheAttachAndLeavesTheViewUntouched()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Probe.Watch(new FakeDocumentView("a"));

		DocumentSnapshot loaded = fixture.Document(version: 1);

		// The loaded document closed and another one was opened at its path.
		fixture.Documents.Snapshots[loaded.DocumentUri] = TestSnapshots.Create(loaded.DocumentUri, content: "other", version: 5);

		DocumentOpenResult openResult = TestHost.Opened(loaded);

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, openResult).ConfigureAwait(false);

		AssertRefusedAsUntracked(fixture, view, result, openResult);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheStoreStoppedTrackingTheDocument_RefusesTheAttachAndLeavesTheViewUntouched()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Probe.Watch(new FakeDocumentView("a"));

		DocumentSnapshot loaded = fixture.Document();

		// A release ran between the store open and the registration.
		fixture.Documents.Snapshots.Remove(loaded.DocumentUri);

		DocumentOpenResult openResult = TestHost.Opened(loaded);

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, openResult).ConfigureAwait(false);

		AssertRefusedAsUntracked(fixture, view, result, openResult);
	}

	[TestMethod]
	public async Task AttachAsync_AfterARefusedAttach_AttachesTheSameViewToTheReopenedDocument()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		DocumentSnapshot released = fixture.Document();

		fixture.Documents.Snapshots.Remove(released.DocumentUri);

		DocumentViewCoordinatorOpenResult refused = await fixture.Attacher.AttachAsync(view, TestHost.Opened(released)).ConfigureAwait(false);

		DocumentSnapshot reopened = fixture.Document();
		DocumentViewCoordinatorOpenResult attached = await fixture.Attacher.AttachAsync(view, TestHost.Opened(reopened)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, refused.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, attached.Outcome);
		Assert.AreSame(reopened, view.LastOpenSnapshot);
		Assert.AreEqual(1, view.OpenCount);
		Assert.AreEqual(1, view.SubscriberCount);
	}

	private static void AssertRefusedAsUntracked(
		TestHost fixture,
		FakeDocumentView view,
		DocumentViewCoordinatorOpenResult result,
		DocumentOpenResult openResult
	)
	{
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreEqual(DocumentViewOperationFailureCodes.OpenFailed, result.Failure?.Code);
		Assert.IsNull(result.Failure?.Exception);
		Assert.AreSame(openResult, result.StoreResult);
		Assert.AreEqual(0, view.OpenCount);
		Assert.AreEqual(0, view.CloseCount);
		Assert.AreEqual(0, view.SubscriberCount);
		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task AttachAsync_ForAnAlreadyRegisteredInstance_ReportsAlreadyOpenWithoutOpeningTheViewAgain()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		DocumentSnapshot snapshot = fixture.Document();

		fixture.Register(view, snapshot);

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.AreEqual(0, view.OpenCount);
		Assert.AreEqual(0, view.CloseCount);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheViewReportsItIsAttachedElsewhere_ReportsViewInUseAndLeavesTheViewOpen()
	{
		var fixture = new TestHost();
		var failure = new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, "The view is attached to another document.");

		var view = new FakeDocumentView("a") { OpenResult = new(DocumentViewOpenOutcome.AlreadyOpen, failure) };
		DocumentSnapshot snapshot = fixture.Document();

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewInUse, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.AreSame(failure, result.Failure);
		Assert.AreEqual(0, view.CloseCount);
		Assert.IsFalse(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheViewGetsRegisteredWhileItOpens_ReportsAlreadyOpenAndKeepsTheRegistration()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = fixture.Document();
		var view = new FakeDocumentView("a") { OpenResult = new(DocumentViewOpenOutcome.AlreadyOpen) };

		// A concurrent attach of the same instance registers it between this attach's admission and the view's answer.
		view.OnMember = member =>
		{
			if (member == nameof(FakeDocumentView.Open))
				fixture.Register(view, snapshot);
		};

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.IsTrue(fixture.Tracker.Contains(view));
		Assert.AreEqual(0, view.CloseCount);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheViewDoesNotAcceptTheAttachment_ClosesItAndReportsTheViewFailure()
	{
		var fixture = new TestHost();
		var failure = new DocumentOperationFailure(DocumentViewOperationFailureCodes.OpenFailed, "The view cannot show the document.");

		FakeDocumentView view = fixture.Probe.Watch(new FakeDocumentView("a") { OpenResult = new(DocumentViewOpenOutcome.Unavailable, failure) });

		DocumentSnapshot snapshot = fixture.Document();

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.AreSame(failure, result.Failure);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual(0, view.SubscriberCount);
		Assert.AreEqual(2, fixture.Probe.DispatchCount);
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheViewGivesNoReasonForRejecting_ReportsTheDefaultOpenFailure()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { OpenResult = new(DocumentViewOpenOutcome.Unavailable) };

		DocumentViewCoordinatorOpenResult result = await fixture
			.Attacher.AttachAsync(view, TestHost.Opened(fixture.Document()))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, result.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.OpenFailed, result.Failure?.Code);
		Assert.AreEqual("The view did not accept the document attachment.", result.Failure?.Message);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheViewReportsNoUsableId_ClosesItAndReportsViewRejected()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("   ");

		DocumentViewCoordinatorOpenResult result = await fixture
			.Attacher.AttachAsync(view, TestHost.Opened(fixture.Document()))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, result.Outcome);
		Assert.AreEqual(UnreportedIdMessage, result.Failure?.Message);
		Assert.AreEqual(1, view.CloseCount);
		Assert.AreEqual(0, view.SubscriberCount);
		Assert.IsFalse(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public async Task AttachAsync_ForADifferentViewWithTheSameViewId_ClosesTheDuplicateAndLeavesTheRegisteredViewAlone()
	{
		var fixture = new TestHost();

		DocumentSnapshot snapshot = fixture.Document();

		var registered = new FakeDocumentView("dup");
		var duplicate = new FakeDocumentView("dup");

		fixture.Register(registered, snapshot);

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(duplicate, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewInUse, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.AreEqual(1, duplicate.CloseCount);
		Assert.IsFalse(fixture.Tracker.Contains(duplicate));
		Assert.AreEqual(0, registered.CloseCount);
		Assert.IsTrue(fixture.Tracker.Contains(registered));
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheViewOpenThrows_ClosesTheViewAndRethrows()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnOpen = true };

		DocumentSnapshot snapshot = fixture.Document();

		await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() => fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)))
			.ConfigureAwait(false);

		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheViewOpenThrowsAndTheCloseThrowsToo_RethrowsTheOpenFailure()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnOpen = true, ThrowOnClose = true };

		InvalidOperationException exception = await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() => fixture.Attacher.AttachAsync(view, TestHost.Opened(fixture.Document())))
			.ConfigureAwait(false);

		Assert.AreEqual("The open failed.", exception.Message);
		Assert.AreEqual(1, view.CloseCount);
	}

	[TestMethod]
	public async Task AttachAsync_WhenClosingARejectedViewThrows_StillReportsViewRejected()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { OpenResult = new(DocumentViewOpenOutcome.Unavailable), ThrowOnClose = true };

		DocumentViewCoordinatorOpenResult result = await fixture
			.Attacher.AttachAsync(view, TestHost.Opened(fixture.Document()))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, result.Outcome);
		Assert.AreEqual(1, view.CloseCount);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheEventSubscriptionThrows_RemovesTheRegistrationClosesTheViewAndRethrows()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnAddHandler = true };

		DocumentSnapshot snapshot = fixture.Document();

		await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() => fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)))
			.ConfigureAwait(false);

		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual(1, view.CloseCount);
		Assert.AreEqual(0, view.SubscriberCount);
	}

	[TestMethod]
	public async Task AttachAsync_WhenADetachWinsBeforeTheSubscription_UndoesTheSubscriptionAndReportsAlreadyOpen()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = fixture.Document();
		var view = new FakeDocumentView("a");

		view.OnAddHandler = () => fixture.Tracker.Remove(view);

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsNotNull(result.StoreResult);
		Assert.AreEqual(0, view.SubscriberCount);
		Assert.IsFalse(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public async Task AttachAsync_WhenADetachWinsAndTheUndoThrows_StillReportsAlreadyOpen()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnRemoveHandler = true };

		DocumentSnapshot snapshot = fixture.Document();

		view.OnAddHandler = () => fixture.Tracker.Remove(view);

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsFalse(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public async Task AttachAsync_WhenAReattachReplacesTheRegistration_KeepsTheHandlerOfTheNewRegistration()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = fixture.Document();
		var view = new FakeDocumentView("a");

		// The view is detached and attached again while the first attach is still subscribing; the second attach subscribes its own token.
		view.OnAddHandler = () =>
		{
			view.OnAddHandler = null;
			fixture.Tracker.Remove(view);

			ViewEntry reattached = fixture.Register(view, snapshot);

			view.ApplyRequested += reattached.Forwarder.Handler;
		};

		DocumentViewCoordinatorOpenResult result = await fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot)).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.IsTrue(fixture.Tracker.Contains(view));
		Assert.AreEqual(1, view.SubscriberCount);
	}

	[TestMethod]
	public void Detach_RemovesTheRegistrationAndUnsubscribesItsOwnHandler()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		ViewEntry registration = fixture.Register(view, TestSnapshots.Create("doc", content: "content"));

		view.ApplyRequested += registration.Forwarder.Handler;

		fixture.Attacher.Detach(view);
		fixture.Attacher.Detach(view);

		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual(0, view.SubscriberCount);
	}

	[TestMethod]
	public void Detach_WhenTheEventAccessorThrows_StillRemovesTheRegistration()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		ViewEntry registration = fixture.Register(view, TestSnapshots.Create("doc", content: "content"));

		view.ApplyRequested += registration.Forwarder.Handler;
		view.ThrowOnRemoveHandler = true;

		fixture.Attacher.Detach(view);

		Assert.IsFalse(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public void CloseDeletedView_DetachesTheViewAndClosesIt()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Register(view, TestSnapshots.Create("doc", content: "content"));
		fixture.Attacher.CloseDeletedView(view, issues);

		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsEmpty(issues);
	}

	[TestMethod]
	public void CloseDeletedView_WhenTheCloseThrows_StillDetachesAndReportsTheView()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnClose = true };

		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Register(view, TestSnapshots.Create("doc", content: "content"));
		fixture.Attacher.CloseDeletedView(view, issues);

		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual("a", issues.Single().ViewId);
	}

	[TestMethod]
	public void CloseDeletedView_WhenTheCloseThrows_AttachesTheExceptionToTheIssue()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnClose = true };

		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Register(view, TestSnapshots.Create("doc", content: "content"));
		fixture.Attacher.CloseDeletedView(view, issues);

		DocumentOperationFailure? failure = issues.Single().Failure;

		Assert.IsNotNull(failure);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewCloseFailed, failure.Code);
		Assert.AreEqual("The close failed.", failure.Message);
		Assert.IsInstanceOfType<InvalidOperationException>(failure.Exception);
	}

	[TestMethod]
	public void CloseLateAttachedViews_ClosesOnlyTheViewsAttachedToTheDeletedInstance()
	{
		var fixture = new TestHost();
		var deletedKey = new DocumentKey(Guid.NewGuid());
		var reopenedKey = new DocumentKey(Guid.NewGuid());
		var attachedToDeleted = new FakeDocumentView("deleted") { DocumentKey = deletedKey };
		var attachedToReopened = new FakeDocumentView("reopened") { DocumentKey = reopenedKey };
		var withoutKey = new FakeDocumentView("without-key") { DocumentKey = null };

		fixture.Register(attachedToDeleted, TestSnapshots.Create("doc", content: "content", documentKey: deletedKey));
		fixture.Register(attachedToReopened, TestSnapshots.Create("doc", content: "content", documentKey: reopenedKey));
		fixture.Register(withoutKey, TestSnapshots.Create("doc", content: "content"));

		fixture.Attacher.CloseLateAttachedViews(TestDocumentUris.Of("doc"), deletedKey, []);

		Assert.AreEqual(1, attachedToDeleted.CloseCount);
		Assert.AreEqual(0, attachedToReopened.CloseCount);
		Assert.AreEqual(1, withoutKey.CloseCount);
		Assert.IsTrue(fixture.Tracker.Contains(attachedToReopened));
		Assert.IsFalse(fixture.Tracker.Contains(attachedToDeleted));
		Assert.IsFalse(fixture.Tracker.Contains(withoutKey));
	}
}
