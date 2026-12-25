using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Covers the view synchronizer's blocking, refresh, acknowledgment and issue-normalization rules directly.
/// </summary>
[TestClass]
public sealed class ViewSynchronizerTests
{
	private sealed class TestHost
	{
		// Two snapshots of one name are of one document.
		private static readonly ConcurrentDictionary<string, DocumentKey> s_keys = [];

		internal TestHost(ViewActionDispatcher? dispatch = null)
		{
			Gate = new StopGate<Task>(SyncRoot, owner: this);

			Tracker = new ViewTracker(
				SyncRoot,
				stopGate: Gate,

				options: new DocumentStoreOptions
				{
					IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
				},

				onApplyRequested: static (_, _) => { }
			);

			Synchronizer = new ViewSynchronizer(Tracker, dispatch is null ? Probe.Dispatch : new ViewDispatcher(dispatch), Documents);
		}

		internal object SyncRoot { get; } = new();

		internal StubDocumentReader Documents { get; } = new();

		internal StopGate<Task> Gate { get; }

		internal ViewTracker Tracker { get; }

		internal ViewSynchronizer Synchronizer { get; }

		internal RecordingViewDispatcher Probe { get; } = new();

		internal static DocumentSnapshot Snapshot(string documentId = "doc", long version = 1, DocumentKey? key = null) =>
			TestSnapshots.Create(document: documentId, content: "content", version, documentKey: key ?? KeyOf(documentId));

		private static DocumentKey KeyOf(string documentId) => s_keys.GetOrAdd(documentId, _ => new DocumentKey(Guid.NewGuid()));

		internal static DocumentMutationResult MutationOf(DocumentSnapshot? snapshot)
		{
			var identity = new DocumentRequestIdentity(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of("doc"), 0);
			return new(DocumentMutationOutcome.Changed, identity, snapshot);
		}

		// Registers the view the way an attach does, then starts recording every view member that is served outside a dispatched action.
		internal T Register<T>(T view, string documentId = "doc", long version = 1, DocumentKey? key = null)
			where T : FakeDocumentView
		{
			DocumentSnapshot snapshot = Snapshot(documentId, version, key);

			view.OpenAsync(snapshot).Completed();
			Tracker.Register(view, view.ViewId, snapshot);

			return Probe.Watch(view);
		}
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_WithPendingEditsOrAConflict_ReportsEachViewWithoutAFailure()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("edited") { HasPendingEdits = true });
		fixture.Register(new FakeDocumentView("conflicted") { HasConflict = true });
		fixture.Register(new FakeDocumentView("clean"));

		IReadOnlyList<DocumentViewSynchronizationIssue>? issues = await fixture
			.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc"))
			.ConfigureAwait(false);

		Assert.IsNotNull(issues);
		Assert.AreSequenceEqual(["conflicted", "edited"], issues.Select(issue => issue.ViewId).Order(StringComparer.Ordinal));
		Assert.IsTrue(issues.All(issue => issue.Failure is null));
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_WithOnlyCleanViews_ReturnsNull()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("a"));
		fixture.Register(new FakeDocumentView("b"));

		Assert.IsNull(await fixture.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc")).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_ForADocumentId_ChecksOnlyThePeersOfThatDocument()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("other") { HasPendingEdits = true }, documentId: "other");
		fixture.Register(new FakeDocumentView("clean"));

		Assert.IsNull(await fixture.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc")).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_ForGivenViews_ChecksOnlyThoseViews()
	{
		var fixture = new TestHost();

		FakeDocumentView edited = fixture.Register(new FakeDocumentView("edited") { HasPendingEdits = true });
		FakeDocumentView clean = fixture.Register(new FakeDocumentView("clean"));

		Assert.IsNull(await fixture.Synchronizer.GetBlockingIssuesAsync([clean]).ConfigureAwait(false));

		IReadOnlyList<DocumentViewSynchronizationIssue>? issues = await fixture
			.Synchronizer.GetBlockingIssuesAsync([edited, clean])
			.ConfigureAwait(false);

		Assert.AreEqual("edited", issues?.Single().ViewId);
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_WithAnUnsynchronizedView_BlocksUnlessTheUnsynchronizedStateIsIgnored()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"));
		var failure = new DocumentOperationFailure("code", "The view fell behind.");

		fixture.Tracker.RecordFailure(view, failure);

		IReadOnlyList<DocumentViewSynchronizationIssue>? blocking = await fixture
			.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc"))
			.ConfigureAwait(false);

		Assert.AreSame(failure, blocking?.Single().Failure);

		IReadOnlyList<DocumentViewSynchronizationIssue>? recovering = await fixture
			.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc"), includeUnsynchronizedState: false)
			.ConfigureAwait(false);

		Assert.IsNull(recovering);
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_WhenTheStateProbeThrows_ReportsTheProbeFailureAndMarksTheViewUnsynchronized()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a") { ThrowOnStateProbe = true });

		IReadOnlyList<DocumentViewSynchronizationIssue>? issues = await fixture
			.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc"), includeUnsynchronizedState: false)
			.ConfigureAwait(false);

		DocumentViewSynchronizationIssue issue = issues!.Single();

		Assert.AreEqual("a", issue.ViewId);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewStateProbeFailed, issue.Failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(issue.Failure?.Exception);
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out DocumentOperationFailure? recorded));
		Assert.AreSame(issue.Failure, recorded);
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_ReadsTheViewsOnlyInsideOneDispatchedAction()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("a") { HasPendingEdits = true });
		fixture.Register(new FakeDocumentView("b"));

		await fixture.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc")).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.Probe.DispatchCount);
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task GetBlockingIssuesAsync_WaitsForADeferredDispatchBeforeAnswering()
	{
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var fixture = new TestHost(dispatch: action =>
			Task.Run(async () =>
			{
				await release.Task.ConfigureAwait(false);
				action();
			})
		);

		fixture.Register(new FakeDocumentView("a") { HasPendingEdits = true });

		Task<IReadOnlyList<DocumentViewSynchronizationIssue>?> pending = fixture.Synchronizer.GetBlockingIssuesAsync(TestDocumentUris.Of("doc"));

		Assert.IsFalse(pending.IsCompleted);

		release.SetResult();

		Assert.AreEqual("a", (await pending.ConfigureAwait(false))?.Single().ViewId);
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_RefreshesAViewBehindTheSnapshotAndRecordsItsVersion()
	{
		var fixture = new TestHost();

		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), version: 1);
		DocumentSnapshot snapshot = TestHost.Snapshot(version: 5);

		IReadOnlyList<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), snapshot)
			.ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreEqual(1, view.RefreshCount);
		Assert.AreSame(snapshot, view.LastRefreshSnapshot);
		Assert.IsFalse(fixture.Tracker.IsBehind(view, TestHost.Snapshot(version: 5)));
		Assert.IsTrue(fixture.Tracker.IsBehind(view, TestHost.Snapshot(version: 6)));
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_SkipsASynchronizedViewThatIsCurrent()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), version: 5);

		await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.AreEqual(0, view.RefreshCount);
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_RetriesAnUnsynchronizedViewEvenWhenItsVersionIsCurrent()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), version: 5);

		fixture.Tracker.RecordFailure(view, new DocumentOperationFailure("code", "The view fell behind."));

		IReadOnlyList<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreEqual(1, view.RefreshCount);
		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_SkipsAViewWithPendingEditsAndStillReportsIt()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a") { HasPendingEdits = true }, version: 1);

		IReadOnlyList<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.AreEqual(0, view.RefreshCount);
		Assert.AreEqual("a", issues.Single().ViewId);
		Assert.IsNull(issues.Single().Failure);
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_WhenARefreshFails_ReportsTheFailureAndKeepsTheViewUnsynchronized()
	{
		var fixture = new TestHost();
		var failure = new DocumentOperationFailure("code", "The view could not apply the snapshot.");

		FakeDocumentView view = fixture.Register(
			new FakeDocumentView("a") { RefreshResult = new(DocumentViewRefreshOutcome.Failed, failure) },
			version: 1
		);

		IReadOnlyList<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.AreSame(failure, issues.Single().Failure);
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out DocumentOperationFailure? recorded));
		Assert.AreSame(failure, recorded);
		Assert.IsTrue(fixture.Tracker.IsBehind(view, TestHost.Snapshot(version: 5)));
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_WhenARefreshThrows_ReportsTheRefreshFailureCodeWithTheException()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("a") { ThrowOnRefresh = true }, version: 1);

		IReadOnlyList<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewRefreshFailed, issues.Single().Failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(issues.Single().Failure?.Exception);
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_WhenAViewMarksItselfStale_ReportsItAsUnsynchronized()
	{
		var fixture = new TestHost();

		FakeDocumentView view = fixture.Register(
			new FakeDocumentView("a") { RefreshResult = new(DocumentViewRefreshOutcome.MarkedStale) },
			version: 1
		);

		IReadOnlyList<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.AreEqual("a", issues.Single().ViewId);
		Assert.IsNull(issues.Single().Failure);
		Assert.IsTrue(fixture.Tracker.IsMarkedUnsynchronized(view));
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_WhenAViewRefreshes_ClearsItsRecordedFailure()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), version: 1);

		fixture.Tracker.RecordFailure(view, new DocumentOperationFailure("code", "The view fell behind."));

		await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.IsFalse(fixture.Tracker.TryGetUnsynchronized(view, out _));
	}

	[TestMethod]
	public async Task RefreshViewsAndCollectUnsynchronizedAsync_TouchesTheViewsInsideOneDispatchedAction()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("a"), version: 1);
		fixture.Register(new FakeDocumentView("b") { HasConflict = true }, version: 1);

		await fixture
			.Synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(TestDocumentUris.Of("doc"), TestHost.Snapshot(version: 5))
			.ConfigureAwait(false);

		Assert.AreEqual(1, fixture.Probe.DispatchCount);
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task CollectUnsynchronizedIssuesAsync_ReportsPendingStateAndRecordedFailuresWithoutRefreshing()
	{
		var fixture = new TestHost();
		var failure = new DocumentOperationFailure("code", "The view fell behind.");

		FakeDocumentView lagging = fixture.Register(new FakeDocumentView("lagging"), version: 1);
		FakeDocumentView edited = fixture.Register(new FakeDocumentView("edited") { HasPendingEdits = true }, version: 1);

		fixture.Register(new FakeDocumentView("clean"), version: 1);
		fixture.Tracker.RecordFailure(lagging, failure);

		IReadOnlyList<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.CollectUnsynchronizedIssuesAsync(TestDocumentUris.Of("doc"))
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["edited", "lagging"], issues.Select(issue => issue.ViewId).Order(StringComparer.Ordinal));
		Assert.AreSame(failure, issues.Single(issue => issue.ViewId == "lagging").Failure);
		Assert.AreEqual(0, lagging.RefreshCount + edited.RefreshCount);
	}

	[TestMethod]
	public async Task RefreshPeerViews_WithACollector_ReceivesTheViewsThatDidNotRefresh()
	{
		var fixture = new TestHost();
		var failure = new DocumentOperationFailure("code", "The view could not apply the snapshot.");

		FakeDocumentView failing = fixture.Register(
			new FakeDocumentView("failing") { RefreshResult = new(DocumentViewRefreshOutcome.Failed, failure) },
			version: 1
		);

		FakeDocumentView edited = fixture.Register(new FakeDocumentView("edited") { HasPendingEdits = true }, version: 1);
		FakeDocumentView healthy = fixture.Register(new FakeDocumentView("healthy"), version: 1);

		List<DocumentViewSynchronizationIssue> collected = [];

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
					fixture.Synchronizer.RefreshPeerViews(
						section,
						views: [failing, edited, healthy],
						snapshot: TestHost.Snapshot(version: 5),
						failedViewIssues: collected
					)
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["failing", "edited"], collected.Select(issue => issue.ViewId));
		Assert.AreEqual(1, healthy.RefreshCount);
		Assert.AreEqual(0, edited.RefreshCount);
	}

	[TestMethod]
	public async Task AcknowledgeDocumentViewsAsync_AsksEveryPeerOfTheDocumentAndRecordsTheSnapshotVersion()
	{
		var fixture = new TestHost();

		FakeDocumentView first = fixture.Register(new FakeDocumentView("a"), version: 1);
		FakeDocumentView second = fixture.Register(new FakeDocumentView("b"), version: 1);
		FakeDocumentView elsewhere = fixture.Register(new FakeDocumentView("c"), documentId: "other", version: 1);

		DocumentMutationResult mutation = TestHost.MutationOf(TestHost.Snapshot(version: 7));

		List<DocumentViewSynchronizationIssue> issues = await fixture.Synchronizer.AcknowledgeDocumentViewsAsync(mutation).ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreSame(mutation, first.LastApplyResult);
		Assert.AreSame(mutation, second.LastApplyResult);
		Assert.IsNull(elsewhere.LastApplyResult);
		Assert.IsFalse(fixture.Tracker.IsBehind(first, TestHost.Snapshot(version: 7)));
		Assert.IsFalse(fixture.Tracker.IsBehind(second, TestHost.Snapshot(version: 7)));
	}

	[TestMethod]
	public async Task AcknowledgeDocumentViewsAsync_LeavesAPeerThatFollowsANewerSnapshotAlone()
	{
		var fixture = new TestHost();

		FakeDocumentView ahead = fixture.Register(new FakeDocumentView("ahead"), version: 7);
		FakeDocumentView level = fixture.Register(new FakeDocumentView("level"), version: 5);
		FakeDocumentView behind = fixture.Register(new FakeDocumentView("behind"), version: 3);

		DocumentMutationResult mutation = TestHost.MutationOf(TestHost.Snapshot(version: 5));

		List<DocumentViewSynchronizationIssue> issues = await fixture.Synchronizer.AcknowledgeDocumentViewsAsync(mutation).ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.IsNull(ahead.LastApplyResult);
		Assert.AreSame(mutation, level.LastApplyResult);
		Assert.AreSame(mutation, behind.LastApplyResult);
		Assert.IsTrue(fixture.Tracker.IsAhead(ahead, TestHost.Snapshot(version: 5)));
	}

	[TestMethod]
	public async Task AcknowledgeDocumentViewsAsync_WhenAViewFails_ReportsItAndMarksItUnsynchronized()
	{
		var fixture = new TestHost();
		var failure = new DocumentOperationFailure("code", "The view could not adopt the state.");

		FakeDocumentView view = fixture.Register(new FakeDocumentView("a") { ApplyResult = new(DocumentViewApplyOutcome.Failed, failure) });

		List<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.AcknowledgeDocumentViewsAsync(TestHost.MutationOf(TestHost.Snapshot(version: 2)))
			.ConfigureAwait(false);

		Assert.AreSame(failure, issues.Single().Failure);
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out DocumentOperationFailure? recorded));
		Assert.AreSame(failure, recorded);
	}

	[TestMethod]
	public async Task AcknowledgeDocumentViewsAsync_WithoutASnapshot_AsksNoViewAndNeverDispatches()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"));

		List<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.AcknowledgeDocumentViewsAsync(TestHost.MutationOf(snapshot: null))
			.ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.IsNull(view.LastApplyResult);
		Assert.AreEqual(0, fixture.Probe.DispatchCount);
	}

	[TestMethod]
	public async Task AcknowledgeDocumentViewsAsync_WhenTheViewThrows_ReportsTheAcknowledgeFailureCodeWithTheException()
	{
		var fixture = new TestHost();
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a") { ThrowOnAcknowledgeApply = true });

		List<DocumentViewSynchronizationIssue> issues = await fixture
			.Synchronizer.AcknowledgeDocumentViewsAsync(TestHost.MutationOf(TestHost.Snapshot(version: 2)))
			.ConfigureAwait(false);

		DocumentOperationFailure? failure = issues.Single().Failure;

		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed, failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(failure?.Exception);
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out _));
	}

	[TestMethod]
	public async Task SynchronizeIdentitiesAsync_MovesTheRegistrationOfEveryAcknowledgingView()
	{
		var fixture = new TestHost();

		DocumentKey key = new(Guid.NewGuid());

		FakeDocumentView first = fixture.Register(new FakeDocumentView("a"), documentId: "old", key: key);
		FakeDocumentView second = fixture.Register(new FakeDocumentView("b"), documentId: "old", key: key);

		DocumentSnapshot renamed = TestHost.Snapshot("new", version: 2, key);

		DocumentViewSynchronizationResult result = await fixture
			.Synchronizer.SynchronizeIdentitiesAsync(TestDocumentUris.Of("old"), key, renamed)
			.ConfigureAwait(false);

		Assert.AreSame(DocumentViewSynchronizationResult.Synchronized, result);
		Assert.AreEqual(TestDocumentUris.Of("new"), fixture.Tracker.GetDocumentUri(first));
		Assert.AreEqual(TestDocumentUris.Of("new"), fixture.Tracker.GetDocumentUri(second));
		Assert.AreEqual(TestDocumentUris.Of("old"), first.LastIdentityChange?.OldDocumentUri);
		Assert.AreEqual(key, first.LastIdentityChange?.OldDocumentKey);
		Assert.AreSame(renamed, first.LastIdentityChange?.Snapshot);
		Assert.IsEmpty(fixture.Tracker.GetPeers(TestDocumentUris.Of("old"), sourceView: null));
	}

	[TestMethod]
	public async Task SynchronizeIdentitiesAsync_MatchesPeersByTheOldDocumentKeyAndNotByTheDocumentId()
	{
		var fixture = new TestHost();

		DocumentKey renamedKey = new(Guid.NewGuid());
		DocumentKey reopenedKey = new(Guid.NewGuid());

		FakeDocumentView renamedView = fixture.Register(new FakeDocumentView("renamed"), documentId: "path", key: renamedKey);
		FakeDocumentView reopenedView = fixture.Register(new FakeDocumentView("reopened"), documentId: "path", key: reopenedKey);

		await fixture
			.Synchronizer.SynchronizeIdentitiesAsync(TestDocumentUris.Of("path"), renamedKey, TestHost.Snapshot("moved", version: 2, key: renamedKey))
			.ConfigureAwait(false);

		Assert.AreEqual(TestDocumentUris.Of("moved"), fixture.Tracker.GetDocumentUri(renamedView));
		Assert.AreEqual(TestDocumentUris.Of("path"), fixture.Tracker.GetDocumentUri(reopenedView));
		Assert.IsNull(reopenedView.LastIdentityChange);
	}

	[TestMethod]
	public async Task SynchronizeIdentitiesAsync_WhenAViewFails_ReportsItAsUnsynchronizedAndKeepsItsRegistration()
	{
		var fixture = new TestHost();
		DocumentKey key = new(Guid.NewGuid());
		var failure = new DocumentOperationFailure("code", "The view rejected the new identity.");

		FakeDocumentView view = fixture.Register(
			new FakeDocumentView("a") { IdentityResult = new(DocumentViewIdentityOutcome.Failed, failure) },
			documentId: "old",
			key: key
		);

		DocumentViewSynchronizationResult result = await fixture
			.Synchronizer.SynchronizeIdentitiesAsync(TestDocumentUris.Of("old"), key, TestHost.Snapshot("new", version: 2, key))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.Outcome);
		Assert.AreSame(failure, result.Issues.Single().Failure);
		Assert.AreEqual(TestDocumentUris.Of("old"), fixture.Tracker.GetDocumentUri(view));
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out DocumentOperationFailure? recorded));
		Assert.AreSame(failure, recorded);
	}

	[TestMethod]
	public async Task SynchronizeIdentitiesAsync_WhenAViewThrows_ReportsTheIdentityUpdateFailureCode()
	{
		var fixture = new TestHost();
		DocumentKey key = new(Guid.NewGuid());

		fixture.Register(new FakeDocumentView("a") { ThrowOnAcknowledgeIdentity = true }, documentId: "old", key: key);

		DocumentViewSynchronizationResult result = await fixture
			.Synchronizer.SynchronizeIdentitiesAsync(TestDocumentUris.Of("old"), key, TestHost.Snapshot("new", version: 2, key))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed, result.Issues.Single().Failure?.Code);
	}

	[TestMethod]
	public async Task AcknowledgeIdentity_AfterAnEarlierFailure_ClearsTheUnsynchronizedState()
	{
		var fixture = new TestHost();

		DocumentKey key = new(Guid.NewGuid());
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), documentId: "old", key: key);

		fixture.Tracker.RecordFailure(view, new DocumentOperationFailure("code", "The view fell behind."));

		DocumentSnapshot renamed = TestHost.Snapshot("new", version: 2, key);
		List<DocumentViewSynchronizationIssue> issues = [];

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
					fixture.Synchronizer.AcknowledgeIdentity(
						section,
						view,
						change: new DocumentViewIdentityChange(key, TestDocumentUris.Of("old"), renamed),
						failedViewIssues: issues
					)
			)
			.ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
		Assert.IsFalse(fixture.Tracker.IsBehind(view, TestHost.Snapshot(version: 2)));
	}

	[TestMethod]
	public async Task AcknowledgeIdentity_WhenTheStoreHoldsANewerSnapshotOfTheMovedDocument_RefreshesTheViewToIt()
	{
		var fixture = new TestHost();

		DocumentKey key = new(Guid.NewGuid());
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), documentId: "old", key: key);

		// A replacement landed after the rename and found no view under the new id.
		DocumentSnapshot renamed = TestHost.Snapshot("new", version: 2, key);
		DocumentSnapshot edited = TestHost.Snapshot("new", version: 3, key);

		fixture.Documents.Snapshots[TestDocumentUris.Of("new")] = edited;
		List<DocumentViewSynchronizationIssue> issues = [];

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
					fixture.Synchronizer.AcknowledgeIdentity(
						section,
						view,
						change: new DocumentViewIdentityChange(key, TestDocumentUris.Of("old"), renamed),
						failedViewIssues: issues
					)
			)
			.ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreSame(renamed, view.LastIdentityChange?.Snapshot);
		Assert.AreSame(edited, view.LastRefreshSnapshot);
		Assert.IsFalse(fixture.Tracker.IsBehind(view, edited));
	}

	[TestMethod]
	public async Task AcknowledgeIdentity_WhenTheStoreHoldsTheAcknowledgedSnapshot_RefreshesNoView()
	{
		var fixture = new TestHost();

		DocumentKey key = new(Guid.NewGuid());
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), documentId: "old", key: key);

		DocumentSnapshot renamed = TestHost.Snapshot("new", version: 2, key);
		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Documents.Snapshots[TestDocumentUris.Of("new")] = renamed;

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
					fixture.Synchronizer.AcknowledgeIdentity(
						section,
						view,
						change: new DocumentViewIdentityChange(key, TestDocumentUris.Of("old"), renamed),
						failedViewIssues: issues
					)
			)
			.ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreEqual(0, view.RefreshCount);
	}

	[TestMethod]
	public async Task AcknowledgeIdentity_WhenTheStoreHoldsAnotherDocumentInstanceAtTheNewPath_RefreshesNoView()
	{
		var fixture = new TestHost();

		DocumentKey key = new(Guid.NewGuid());
		FakeDocumentView view = fixture.Register(new FakeDocumentView("a"), documentId: "old", key: key);

		List<DocumentViewSynchronizationIssue> issues = [];

		fixture.Documents.Snapshots[TestDocumentUris.Of("new")] = TestHost.Snapshot("new", version: 9, key: new DocumentKey(Guid.NewGuid()));

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
					fixture.Synchronizer.AcknowledgeIdentity(
						section,
						view,
						change: new DocumentViewIdentityChange(key, TestDocumentUris.Of("old"), TestHost.Snapshot("new", version: 2, key)),
						failedViewIssues: issues
					)
			)
			.ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreEqual(0, view.RefreshCount);
	}

	[TestMethod]
	public async Task SynchronizeIdentitiesAsync_TouchesTheViewsOnlyInsideOneDispatchedAction()
	{
		var fixture = new TestHost();

		DocumentKey key = new(Guid.NewGuid());

		fixture.Register(new FakeDocumentView("a"), documentId: "old", key: key);
		fixture.Register(new FakeDocumentView("b"), documentId: "old", key: key);

		await fixture
			.Synchronizer.SynchronizeIdentitiesAsync(TestDocumentUris.Of("old"), key, TestHost.Snapshot("new", version: 2, key))
			.ConfigureAwait(false);

		Assert.AreEqual(1, fixture.Probe.DispatchCount);
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task AcknowledgeDocumentViewsAsync_TouchesTheViewsOnlyInsideOneDispatchedAction()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("a"));
		fixture.Register(new FakeDocumentView("b") { ApplyResult = new(DocumentViewApplyOutcome.Failed) });

		await fixture.Synchronizer.AcknowledgeDocumentViewsAsync(TestHost.MutationOf(TestHost.Snapshot(version: 2))).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.Probe.DispatchCount);
		Assert.IsEmpty(fixture.Probe.MembersOutsideDispatch);
	}

	[TestMethod]
	public async Task RefreshPeerViews_WhenTheStateProbeThrows_RecordsTheProbeFailureAndReportsIt()
	{
		var fixture = new TestHost();
		List<DocumentViewSynchronizationIssue> collected = [];

		FakeDocumentView view = fixture.Register(new FakeDocumentView("a") { ThrowOnStateProbe = true }, version: 1);

		await ViewSection
			.RunAsync(
				fixture.Probe.Dispatch,

				section =>
					fixture.Synchronizer.RefreshPeerViews(
						section,
						views: [view],
						snapshot: TestHost.Snapshot(version: 5),
						failedViewIssues: collected
					)
			)
			.ConfigureAwait(false);

		DocumentViewSynchronizationIssue issue = collected.Single();

		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewStateProbeFailed, issue.Failure?.Code);
		Assert.AreEqual(0, view.RefreshCount);
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out DocumentOperationFailure? recorded));
		Assert.AreSame(issue.Failure, recorded);
	}

	[TestMethod]
	public void ComposeSynchronization_WithoutIssues_IsTheSynchronizedResult() =>
		Assert.AreSame(DocumentViewSynchronizationResult.Synchronized, ViewSynchronizer.ComposeSynchronization([]));

	[TestMethod]
	public void ComposeSynchronization_WithIssues_IsUnsynchronizedAndNormalized()
	{
		var failure = new DocumentOperationFailure("code", "The view failed.");

		DocumentViewSynchronizationResult result = ViewSynchronizer.ComposeSynchronization([
			DocumentViewSynchronizationIssue.FailedView("b"),
			DocumentViewSynchronizationIssue.FailedView("a"),
			DocumentViewSynchronizationIssue.FailedView("B"),
			DocumentViewSynchronizationIssue.FailedView("b", failure),
		]);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.Outcome);
		Assert.AreSequenceEqual(["B", "a", "b"], result.Issues.Select(issue => issue.ViewId));
		Assert.AreSame(failure, result.Issues.Single(issue => issue.ViewId == "b").Failure);
	}

	[TestMethod]
	public void Blocked_NormalizesTheIssuesLikeTheUnsynchronizedResult()
	{
		var result = DocumentViewSynchronizationResult.Blocked([
			DocumentViewSynchronizationIssue.FailedView("b"),
			DocumentViewSynchronizationIssue.FailedView("a"),
			DocumentViewSynchronizationIssue.FailedView("b"),
		]);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.Outcome);
		Assert.AreSequenceEqual(["a", "b"], result.Issues.Select(issue => issue.ViewId));
	}

	[TestMethod]
	public void GetSnapshotPairs_PairsEachViewWithTheSnapshotOfItsDocumentOnce()
	{
		var fixture = new TestHost();

		FakeDocumentView first = fixture.Register(new FakeDocumentView("a"), documentId: "one");
		FakeDocumentView second = fixture.Register(new FakeDocumentView("b"), documentId: "one");
		FakeDocumentView third = fixture.Register(new FakeDocumentView("c"), documentId: "two");

		DocumentSnapshot one = TestHost.Snapshot("one");
		DocumentSnapshot two = TestHost.Snapshot("two");

		List<ViewSnapshotPair> pairs = fixture.Synchronizer.GetSnapshotPairs([one, two, one]);

		Assert.HasCount(3, pairs);
		Assert.AreSame(one, pairs.Single(pair => ReferenceEquals(pair.View, first)).Snapshot);
		Assert.AreSame(one, pairs.Single(pair => ReferenceEquals(pair.View, second)).Snapshot);
		Assert.AreSame(two, pairs.Single(pair => ReferenceEquals(pair.View, third)).Snapshot);
	}

	[TestMethod]
	public void TryGetViewDocumentKey_ReturnsTheKeyOnlyForAViewThatReportsOne()
	{
		DocumentKey key = new(Guid.NewGuid());

		Assert.IsTrue(ViewSynchronizer.TryGetViewDocumentKey(new FakeDocumentView("a") { DocumentKey = key }, out DocumentKey? reported));
		Assert.AreEqual(key, reported);

		Assert.IsFalse(ViewSynchronizer.TryGetViewDocumentKey(new FakeDocumentView("b"), out _));
		Assert.IsFalse(ViewSynchronizer.TryGetViewDocumentKey(new FakeDocumentView("c") { ThrowOnDocumentKey = true }, out _));
	}
}
