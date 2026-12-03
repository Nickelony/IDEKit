using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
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

				options: new DocumentStoreOptions
				{
					IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
				},

				onApplyRequested: static (_, _) => { }
			);

			Synchronizer = new ViewSynchronizer(Tracker, Probe.Dispatch, Documents);
			Attacher = new ViewAttacher(views: Tracker, dispatch: Probe.Dispatch, Documents, Synchronizer);
		}

		internal object SyncRoot { get; } = new();

		internal StopGate<Task> Gate { get; }

		internal ViewTracker Tracker { get; }

		internal RecordingViewDispatcher Probe { get; } = new();

		internal StubDocumentReader Documents { get; } = new();

		internal ViewSynchronizer Synchronizer { get; }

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
			view.OpenAsync(snapshot).Completed();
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
		DocumentSnapshot newest = TestSnapshots.Create(
			documentUri: loaded.DocumentUri,
			content: "edited",
			version: 2,
			documentKey: loaded.DocumentKey
		);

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
			if (member == nameof(FakeDocumentView.OpenAsync))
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
	public async Task CloseDeletedView_DetachesTheViewAndClosesIt()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Register(view, TestSnapshots.Create("doc", content: "content"));
		await ViewSection.RunAsync(fixture.Probe.Dispatch, section => fixture.Attacher.CloseDeletedView(section, view, issues)).ConfigureAwait(false);

		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsEmpty(issues);
	}

	[TestMethod]
	public async Task CloseDeletedView_WhenTheCloseThrows_StillDetachesAndReportsTheView()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnClose = true };

		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Register(view, TestSnapshots.Create("doc", content: "content"));
		await ViewSection.RunAsync(fixture.Probe.Dispatch, section => fixture.Attacher.CloseDeletedView(section, view, issues)).ConfigureAwait(false);

		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual("a", issues.Single().ViewId);
	}

	[TestMethod]
	public async Task CloseDeletedView_WhenTheCloseThrows_AttachesTheExceptionToTheIssue()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a") { ThrowOnClose = true };

		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Register(view, TestSnapshots.Create("doc", content: "content"));
		await ViewSection.RunAsync(fixture.Probe.Dispatch, section => fixture.Attacher.CloseDeletedView(section, view, issues)).ConfigureAwait(false);

		DocumentOperationFailure? failure = issues.Single().Failure;

		Assert.IsNotNull(failure);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewCloseFailed, failure.Code);
		Assert.AreEqual("The close failed.", failure.Message);
		Assert.IsInstanceOfType<InvalidOperationException>(failure.Exception);
	}

	[TestMethod]
	public async Task CloseCapturedView_ClosesAViewOfTheDeletedDocumentAndAViewTheHostDetached_ButNotAViewRegisteredToAnotherDocument()
	{
		var fixture = new TestHost();
		DocumentSnapshot deleted = TestSnapshots.Create("deleted", content: "content");

		var attached = new FakeDocumentView("attached");
		var detached = new FakeDocumentView("detached");
		var moved = new FakeDocumentView("moved");

		fixture.Register(attached, deleted);
		fixture.Register(moved, TestSnapshots.Create("other", content: "content"));

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
				{
					foreach (FakeDocumentView view in new[] { attached, detached, moved })
						fixture.Attacher.CloseCapturedView(section, view, deletedDocumentKey: deleted.DocumentKey, failedViewIssues: []);
				}
			)
			.ConfigureAwait(false);

		Assert.AreEqual(1, attached.CloseCount);
		Assert.AreEqual(1, detached.CloseCount);
		Assert.AreEqual(0, moved.CloseCount);
		Assert.IsFalse(fixture.Tracker.Contains(attached));
		Assert.IsTrue(fixture.Tracker.Contains(moved));
	}

	[TestMethod]
	public async Task CloseLateAttachedViews_ClosesOnlyTheViewsAttachedToTheDeletedInstance()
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

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
					fixture.Attacher.CloseLateAttachedViews(
						section,
						documentUri: TestDocumentUris.Of("doc"),
						deletedDocumentKey: deletedKey,
						failedViewIssues: []
					)
			)
			.ConfigureAwait(false);

		Assert.AreEqual(1, attachedToDeleted.CloseCount);
		Assert.AreEqual(0, attachedToReopened.CloseCount);
		Assert.AreEqual(1, withoutKey.CloseCount);
		Assert.IsTrue(fixture.Tracker.Contains(attachedToReopened));
		Assert.IsFalse(fixture.Tracker.Contains(attachedToDeleted));
		Assert.IsFalse(fixture.Tracker.Contains(withoutKey));
	}

	// The tests below attach a view whose open completes on a later turn, the window in which a second attach, a release or a change of the store
	// can reach the document before the view registers.
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	[TestMethod]
	public async Task AttachAsync_ForAViewWhoseOpenCompletesLater_RegistersItWhenTheOpenCompletes()
	{
		var fixture = new TestHost();

		DocumentSnapshot snapshot = fixture.Document();
		GatedDocumentView view = new GatedDocumentView("a").GateOn(nameof(GatedDocumentView.OpenAsync));

		Task<DocumentViewCoordinatorOpenResult> attach = fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot));

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);

		Assert.IsFalse(attach.IsCompleted);
		Assert.IsFalse(fixture.Tracker.Contains(view));

		view.Resume(nameof(GatedDocumentView.OpenAsync));
		DocumentViewCoordinatorOpenResult result = await attach.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.IsTrue(fixture.Tracker.Contains(view));
		Assert.AreEqual(1, view.SubscriberCount);
	}

	[TestMethod]
	public async Task AttachAsync_ForTheSameViewWhileItsOpenIsPending_WaitsAndReportsAlreadyOpenWithoutOpeningItAgain()
	{
		var fixture = new TestHost();

		DocumentSnapshot snapshot = fixture.Document();
		GatedDocumentView view = new GatedDocumentView("a").GateOn(nameof(GatedDocumentView.OpenAsync));

		Task<DocumentViewCoordinatorOpenResult> first = fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot));

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);

		Task<DocumentViewCoordinatorOpenResult> second = fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot));

		Assert.IsFalse(second.IsCompleted, "The second attach waits for the attach in flight.");

		view.Resume(nameof(GatedDocumentView.OpenAsync));

		DocumentViewCoordinatorOpenResult firstResult = await first.WaitAsync(s_timeout).ConfigureAwait(false);
		DocumentViewCoordinatorOpenResult secondResult = await second.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, firstResult.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, secondResult.Outcome);
		Assert.AreSame(snapshot, secondResult.Snapshot);
		Assert.AreEqual(1, view.Calls.Count(call => call == $"{nameof(GatedDocumentView.OpenAsync)}:start"));
		Assert.AreEqual(1, view.SubscriberCount);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheAttachInFlightFails_LetsTheWaitingAttachOpenTheView()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = fixture.Document();

		GatedDocumentView view = new GatedDocumentView("a")
			.GateOn(nameof(GatedDocumentView.OpenAsync))
			.AnswerOpenWith(new DocumentViewOpenResult(DocumentViewOpenOutcome.Unavailable));

		Task<DocumentViewCoordinatorOpenResult> first = fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot));

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);

		Task<DocumentViewCoordinatorOpenResult> second = fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot));

		view.Resume(nameof(GatedDocumentView.OpenAsync));
		DocumentViewCoordinatorOpenResult firstResult = await first.WaitAsync(s_timeout).ConfigureAwait(false);

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync), count: 2).ConfigureAwait(false);
		view.Resume(nameof(GatedDocumentView.OpenAsync));

		DocumentViewCoordinatorOpenResult secondResult = await second.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, firstResult.Outcome);
		Assert.AreEqual(1, view.CloseCount);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, secondResult.Outcome);
		Assert.IsTrue(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public async Task AttachAsync_ForTwoViewsWithOneViewIdWhoseOpensArePending_RegistersTheFirstToCompleteAndClosesTheOther()
	{
		var fixture = new TestHost();

		DocumentSnapshot snapshot = fixture.Document();

		GatedDocumentView winner = new GatedDocumentView("same").GateOn(nameof(GatedDocumentView.OpenAsync));
		GatedDocumentView loser = new GatedDocumentView("same").GateOn(nameof(GatedDocumentView.OpenAsync));

		Task<DocumentViewCoordinatorOpenResult> winning = fixture.Attacher.AttachAsync(winner, TestHost.Opened(snapshot));
		Task<DocumentViewCoordinatorOpenResult> losing = fixture.Attacher.AttachAsync(loser, TestHost.Opened(snapshot));

		await winner.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);
		await loser.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);

		winner.Resume(nameof(GatedDocumentView.OpenAsync));
		await winning.WaitAsync(s_timeout).ConfigureAwait(false);

		loser.Resume(nameof(GatedDocumentView.OpenAsync));
		DocumentViewCoordinatorOpenResult losingResult = await losing.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewInUse, losingResult.Outcome);
		Assert.AreEqual(1, loser.CloseCount);
		Assert.IsTrue(fixture.Tracker.Contains(winner));
		Assert.IsFalse(fixture.Tracker.Contains(loser));
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheStoreStoppedTrackingTheDocumentWhileTheViewOpened_ClosesTheViewAndRegistersNothing()
	{
		var fixture = new TestHost();

		DocumentSnapshot snapshot = fixture.Document();
		GatedDocumentView view = new GatedDocumentView("a").GateOn(nameof(GatedDocumentView.OpenAsync));

		Task<DocumentViewCoordinatorOpenResult> attach = fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot));

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);
		_ = fixture.Documents.Snapshots.Remove(snapshot.DocumentUri);

		view.Resume(nameof(GatedDocumentView.OpenAsync));
		DocumentViewCoordinatorOpenResult result = await attach.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsNull(view.DocumentKey);
		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual(0, view.SubscriberCount);
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheDocumentChangedWhileTheViewOpened_RefreshesTheRegisteredViewToTheNewestSnapshot()
	{
		var fixture = new TestHost();

		DocumentSnapshot opened = fixture.Document(version: 1);
		GatedDocumentView view = new GatedDocumentView("a").GateOn(nameof(GatedDocumentView.OpenAsync));

		Task<DocumentViewCoordinatorOpenResult> attach = fixture.Attacher.AttachAsync(view, TestHost.Opened(opened));

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);

		// A replacement reached the store while the view opened and found no registration to refresh.
		DocumentSnapshot newest = TestSnapshots.Create(document: "doc", content: "newest", version: 2, documentKey: opened.DocumentKey);
		fixture.Documents.Snapshots[opened.DocumentUri] = newest;

		view.Resume(nameof(GatedDocumentView.OpenAsync));
		DocumentViewCoordinatorOpenResult result = await attach.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreSame(newest, result.Snapshot);
		Assert.AreEqual("newest", view.Text);
		Assert.IsFalse(fixture.Tracker.IsBehind(view, newest));
		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
	}

	[TestMethod]
	public async Task AttachAsync_WhenTheCatchUpRefreshCompletesLater_EndsAfterTheViewFollowsTheNewestSnapshot()
	{
		var fixture = new TestHost();

		DocumentSnapshot opened = fixture.Document(version: 1);
		GatedDocumentView view = new GatedDocumentView("a").GateOn(nameof(GatedDocumentView.OpenAsync), nameof(GatedDocumentView.RefreshAsync));

		Task<DocumentViewCoordinatorOpenResult> attach = fixture.Attacher.AttachAsync(view, TestHost.Opened(opened));

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);

		DocumentSnapshot newest = TestSnapshots.Create(document: "doc", content: "newest", version: 2, documentKey: opened.DocumentKey);
		fixture.Documents.Snapshots[opened.DocumentUri] = newest;

		view.Resume(nameof(GatedDocumentView.OpenAsync));
		await view.StartedAsync(nameof(GatedDocumentView.RefreshAsync)).ConfigureAwait(false);

		Assert.IsFalse(attach.IsCompleted, "The attach ends after the refresh.");
		Assert.IsTrue(fixture.Tracker.Contains(view), "The view is registered, so later changes reach it.");

		view.Resume(nameof(GatedDocumentView.RefreshAsync));
		DocumentViewCoordinatorOpenResult result = await attach.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("newest", view.Text);
	}

	[TestMethod]
	public async Task AttachAsync_WhenThePendingOpenFaults_ClosesTheViewRethrowsAndEndsTheClaim()
	{
		var fixture = new TestHost();

		DocumentSnapshot snapshot = fixture.Document();
		GatedDocumentView view = new GatedDocumentView("a").GateOn(nameof(GatedDocumentView.OpenAsync));

		Task<DocumentViewCoordinatorOpenResult> attach = fixture.Attacher.AttachAsync(view, TestHost.Opened(snapshot));

		await view.StartedAsync(nameof(GatedDocumentView.OpenAsync)).ConfigureAwait(false);
		view.Fault(nameof(GatedDocumentView.OpenAsync), new InvalidOperationException("The view cannot open."));

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => attach).ConfigureAwait(false);

		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.AreEqual(ViewTracker.AttachClaimKind.Granted, fixture.Tracker.ClaimAttach(view, out _), "The failed attach released its claim.");
	}
}
