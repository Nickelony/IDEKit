using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Covers the delete-lease coordinator's acquisition, rollback and release rules directly.</summary>
[TestClass]
public sealed class DeleteLeaseCoordinatorTests
{
	private sealed class TestHost
	{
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

			Leases = new DeleteLeaseCoordinator(Tracker, new ViewDispatcher(dispatch ?? Inline));
		}

		internal object SyncRoot { get; } = new();

		internal StopGate<Task> Gate { get; }

		internal ViewTracker Tracker { get; }

		internal DeleteLeaseCoordinator Leases { get; }

		internal static Task Inline(Action action)
		{
			action();
			return Task.CompletedTask;
		}

		internal T Register<T>(T view)
			where T : FakeDocumentView
		{
			Tracker.Register(view, view.ViewId, TestSnapshots.Create("doc", "content"));
			return view;
		}
	}

	[TestMethod]
	public async Task AcquireAsync_AcquiresTheLeaseOfEveryView()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView first = fixture.Register(new FakeLeaseDocumentView("a"));
		FakeLeaseDocumentView second = fixture.Register(new FakeLeaseDocumentView("b"));

		List<IDocumentDeleteLeaseView> acquired = [];

		List<DocumentViewSynchronizationIssue> issues = await fixture.Leases.AcquireAsync([first, second], acquired).ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreSequenceEqual([first, second], acquired);
	}

	[TestMethod]
	public async Task AcquireAsync_SkipsAViewWithoutTheLeaseCapability()
	{
		var fixture = new TestHost();
		var plain = new FakeDocumentView("plain");

		List<IDocumentDeleteLeaseView> acquired = [];

		List<DocumentViewSynchronizationIssue> issues = await fixture.Leases.AcquireAsync([plain], acquired).ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.IsEmpty(acquired);
	}

	[TestMethod]
	public async Task AcquireAsync_WhenAViewRejects_RollsBackTheAcquiredLeasesAndReportsTheRejection()
	{
		var fixture = new TestHost();
		FakeLeaseDocumentView first = fixture.Register(new FakeLeaseDocumentView("a"));
		var failure = new DocumentOperationFailure("rejected", "The view holds edits.");

		FakeLeaseDocumentView second = fixture.Register(
			new FakeLeaseDocumentView("b") { AcquireLeaseResult = new(DocumentViewDeleteLeaseOutcome.Failed, failure) }
		);

		List<IDocumentDeleteLeaseView> acquired = [];

		List<DocumentViewSynchronizationIssue> issues = await fixture.Leases.AcquireAsync([first, second], acquired).ConfigureAwait(false);

		Assert.AreEqual("b", issues.Single().ViewId);
		Assert.AreSame(failure, issues.Single().Failure);
		Assert.AreEqual(1, first.ReleaseLeaseCount);
		Assert.AreEqual(0, second.ReleaseLeaseCount);
		Assert.IsEmpty(acquired);
	}

	[TestMethod]
	public async Task AcquireAsync_WhenAViewThrows_ReportsTheDeleteLeaseFailureWithTheException()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a") { ThrowOnAcquireLease = true });
		List<IDocumentDeleteLeaseView> acquired = [];

		List<DocumentViewSynchronizationIssue> issues = await fixture.Leases.AcquireAsync([view], acquired).ConfigureAwait(false);

		Assert.AreEqual(DocumentViewOperationFailureCodes.DeleteLeaseFailed, issues.Single().Failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(issues.Single().Failure?.Exception);
	}

	[TestMethod]
	public async Task AcquireAsync_WhenTheRollbackReleaseFails_RecordsTheViewAsUnsynchronizedAndReportsIt()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView first = fixture.Register(new FakeLeaseDocumentView("a") { ThrowOnReleaseLease = true });

		FakeLeaseDocumentView second = fixture.Register(
			new FakeLeaseDocumentView("b") { AcquireLeaseResult = new(DocumentViewDeleteLeaseOutcome.Failed) }
		);

		List<DocumentViewSynchronizationIssue> issues = await fixture.Leases.AcquireAsync([first, second], []).ConfigureAwait(false);

		Assert.HasCount(2, issues);
		Assert.IsTrue(fixture.Tracker.IsMarkedUnsynchronized(first));
	}

	[TestMethod]
	public async Task ReleaseAsync_ReleasesEveryLease()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView first = fixture.Register(new FakeLeaseDocumentView("a"));
		FakeLeaseDocumentView second = fixture.Register(new FakeLeaseDocumentView("b"));

		List<DocumentViewSynchronizationIssue> issues = [];

		await fixture.Leases.ReleaseAsync([first, second], issues).ConfigureAwait(false);

		Assert.IsEmpty(issues);
		Assert.AreEqual(1, first.ReleaseLeaseCount);
		Assert.AreEqual(1, second.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task ReleaseAsync_WhenAReleaseFails_RecordsTheViewAsUnsynchronizedAndReportsIt()
	{
		var fixture = new TestHost();
		var failure = new DocumentOperationFailure("stuck", "The lease stayed.");

		FakeLeaseDocumentView view = fixture.Register(
			new FakeLeaseDocumentView("a") { ReleaseLeaseResult = new(DocumentViewDeleteLeaseOutcome.Failed, failure) }
		);

		List<DocumentViewSynchronizationIssue> issues = [];

		await fixture.Leases.ReleaseAsync([view], issues).ConfigureAwait(false);

		Assert.AreSame(failure, issues.Single().Failure);
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out DocumentOperationFailure? recorded));
		Assert.AreSame(failure, recorded);
	}

	[TestMethod]
	[DataRow(DocumentViewDeleteLeaseOutcome.Unknown)]
	[DataRow(DocumentViewDeleteLeaseOutcome.Acquired)]
	public async Task ReleaseAsync_WhenTheOutcomeIsNotReleased_IsAFailedRelease(DocumentViewDeleteLeaseOutcome outcome)
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a") { ReleaseLeaseResult = new(outcome) });

		List<DocumentViewSynchronizationIssue> issues = [];

		await fixture.Leases.ReleaseAsync([view], issues).ConfigureAwait(false);

		Assert.ContainsSingle(issues);
		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out _));
	}

	[TestMethod]
	public async Task Release_WithoutRecordingState_ReportsTheFailureButLeavesTheViewSynchronized()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a") { ThrowOnReleaseLease = true });
		List<DocumentViewSynchronizationIssue> issues = [];

		await ViewSection
			.RunAsync(
				new ViewDispatcher(TestHost.Inline),
				section => fixture.Leases.Release(section, views: [view], failedViewIssues: issues, recordState: false)
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentViewOperationFailureCodes.DeleteLeaseFailed, issues.Single().Failure?.Code);
		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
	}

	[TestMethod]
	public async Task Scope_ReleaseOnExit_ReleasesTheLeasesStillHeld()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a"));
		DeleteLeaseSet scope = new(fixture.Leases);

		await fixture.Leases.AcquireAsync([view], scope.AcquiredLeases).ConfigureAwait(false);
		await scope.DisposeAsync().ConfigureAwait(false);

		Assert.AreEqual(1, view.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task Scope_AfterTheLeasesWereReleased_ReleasesNothingOnExit()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a"));
		DeleteLeaseSet scope = new(fixture.Leases);

		await fixture.Leases.AcquireAsync([view], scope.AcquiredLeases).ConfigureAwait(false);
		await fixture.Leases.ReleaseAsync(scope.AcquiredLeases, failedViewIssues: []).ConfigureAwait(false);

		Assert.IsEmpty(scope.AcquiredLeases);

		await scope.DisposeAsync().ConfigureAwait(false);

		Assert.AreEqual(1, view.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task Release_TakesEachLeaseOutOfTheListWhenItsReleaseStarts_SoALaterFaultReleasesNothingTwice()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView first = fixture.Register(new FakeLeaseDocumentView("a"));
		FakeLeaseDocumentView second = fixture.Register(new FakeLeaseDocumentView("b"));

		List<IDocumentDeleteLeaseView> held = [first, second];
		int heldWhenTheSecondStarts = -1;

		second.OnReleaseLease = () => heldWhenTheSecondStarts = held.Count;

		await fixture.Leases.ReleaseAsync(held, failedViewIssues: []).ConfigureAwait(false);

		Assert.AreEqual(0, heldWhenTheSecondStarts, "The second lease left the list before its release started.");
		Assert.IsEmpty(held);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheDispatcherFaultsAfterTheReleaseRan_DoesNotReleaseTheLeasesAgain()
	{
		FakeLeaseDocumentView? view = null;
		bool faulted = false;

		var fixture = new TestHost(action =>
		{
			action();

			if (view is not { ReleaseLeaseCount: > 0 } || faulted)
				return Task.CompletedTask;

			faulted = true;
			throw new InvalidOperationException("The dispatcher failed after the action.");
		});

		view = fixture.Register(new FakeLeaseDocumentView("a"));

		await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() =>
				fixture.Leases.RunAsync(PlanFor(views: [view], log: [], release: DeleteLeaseReleaseMode.BeforeViewUpdates))
			)
			.ConfigureAwait(false);

		Assert.AreEqual(1, view.AcquireLeaseCount);
		Assert.AreEqual(1, view.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task ReleaseViaDispatchAsync_WhenTheDispatcherFaultsBeforeTheAction_MarksEveryViewUnsynchronized()
	{
		var fixture = new TestHost(static _ => throw new InvalidOperationException("The dispatcher failed."));

		FakeLeaseDocumentView first = fixture.Register(new FakeLeaseDocumentView("a"));
		FakeLeaseDocumentView second = fixture.Register(new FakeLeaseDocumentView("b"));

		await fixture.Leases.ReleaseViaDispatchAsync([first, second]).ConfigureAwait(false);

		Assert.IsTrue(fixture.Tracker.IsMarkedUnsynchronized(first));
		Assert.IsTrue(fixture.Tracker.IsMarkedUnsynchronized(second));
		Assert.AreEqual(0, first.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task ReleaseViaDispatchAsync_WhenTheDispatcherFaultsAfterTheActionRan_DoesNotMarkTheReleasedViews()
	{
		var fixture = new TestHost(action =>
		{
			action();
			throw new InvalidOperationException("The dispatcher failed after the action.");
		});

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a"));

		await fixture.Leases.ReleaseViaDispatchAsync([view]).ConfigureAwait(false);

		Assert.AreEqual(1, view.ReleaseLeaseCount);
		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
	}

	private static LeasedOperationDescriptor<string, string> PlanFor(
		IEnumerable<IDocumentView> views,
		List<string> log,
		DeleteLeaseReleaseMode release,
		bool applied = true,
		Func<Task<string>>? executeStore = null
	)
	{
		return new LeasedOperationDescriptor<string, string>
		{
			Views = views,

			RunStoreAsync =
				executeStore
				?? (
					() =>
					{
						log.Add("store");
						return Task.FromResult("stored");
					}
				),

			IsApplied = _ => applied,
			UpdateViews = (_, _, _) => log.Add("update"),
			Release = release,
			CreateBlocked = issues => $"blocked:{issues.Count}",
			CreateCanceled = issues => $"canceled:{issues.Count}",
			CreateResult = (store, issues) => $"{store}:{issues.Count}",
		};
	}

	[TestMethod]
	public async Task RunAsync_ReleasesTheLeasesBeforeTheViewsUpdateWhenTheViewsClose()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a"));
		List<string> log = [];

		var observed = new List<string>();

		Task<string> Store()
		{
			observed.Add($"leased:{view.AcquireLeaseCount - view.ReleaseLeaseCount}");
			return Task.FromResult("stored");
		}

		string result = await fixture
			.Leases.RunAsync(PlanFor(views: [view], log, release: DeleteLeaseReleaseMode.BeforeViewUpdates, executeStore: Store))
			.ConfigureAwait(false);

		Assert.AreEqual("stored:0", result);
		Assert.AreSequenceEqual(["leased:1"], observed);
		Assert.AreEqual(1, view.ReleaseLeaseCount);
		Assert.AreSequenceEqual(["update"], log);
	}

	[TestMethod]
	public async Task RunAsync_ReleasesTheLeasesAfterTheViewsUpdateWhenTheViewsStayAttached()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a"));
		List<string> log = [];
		int releasesDuringUpdate = -1;

		LeasedOperationDescriptor<string, string> plan = new()
		{
			Views = [view],
			RunStoreAsync = () => Task.FromResult("stored"),
			IsApplied = _ => true,
			UpdateViews = (_, _, _) => releasesDuringUpdate = view.ReleaseLeaseCount,
			Release = DeleteLeaseReleaseMode.AfterViewUpdates,
			CreateBlocked = _ => "blocked",
			CreateCanceled = _ => "canceled",
			CreateResult = (store, _) => store,
		};

		await fixture.Leases.RunAsync(plan).ConfigureAwait(false);

		Assert.AreEqual(0, releasesDuringUpdate);
		Assert.AreEqual(1, view.ReleaseLeaseCount);
		Assert.IsEmpty(log);
	}

	[TestMethod]
	public async Task RunAsync_WhenAViewRejectsItsLease_ReturnsTheBlockedResultAndNeverRunsTheStore()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView acquired = fixture.Register(new FakeLeaseDocumentView("a"));
		FakeLeaseDocumentView rejecting = fixture.Register(new FakeLeaseDocumentView("b"));

		rejecting.AcquireLeaseResult = new(DocumentViewDeleteLeaseOutcome.Failed);
		List<string> log = [];

		string result = await fixture
			.Leases.RunAsync(PlanFor([acquired, rejecting], log, DeleteLeaseReleaseMode.BeforeViewUpdates))
			.ConfigureAwait(false);

		Assert.AreEqual("blocked:1", result);
		Assert.IsEmpty(log);
		Assert.AreEqual(1, acquired.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheStopCanceledAnAcquisition_ReturnsTheCanceledResultAndRollsTheLeasesBack()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView acquired = fixture.Register(new FakeLeaseDocumentView("a"));
		FakeLeaseDocumentView canceled = fixture.Register(new FakeLeaseDocumentView("b"));

		canceled.AcquireLeaseResult = new(
			DocumentViewDeleteLeaseOutcome.Failed,
			new DocumentOperationFailure(DocumentOperationFailureCodes.Canceled, "The view ended the call.", new OperationCanceledException())
		);

		List<string> log = [];

		string result = await fixture
			.Leases.RunAsync(PlanFor([acquired, canceled], log, DeleteLeaseReleaseMode.BeforeViewUpdates))
			.ConfigureAwait(false);

		// The canceled acquisition is no failed view, the store was not reached, and the lease that was acquired is back.
		Assert.AreEqual("canceled:0", result);
		Assert.IsEmpty(log);
		Assert.AreEqual(1, acquired.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheStopCanceledAnAcquisitionAndAnotherViewRejected_CancelsAndStillReportsTheRejectingView()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView canceled = fixture.Register(new FakeLeaseDocumentView("a"));
		FakeLeaseDocumentView rejecting = fixture.Register(new FakeLeaseDocumentView("b"));

		canceled.AcquireLeaseResult = new(
			DocumentViewDeleteLeaseOutcome.Failed,
			new DocumentOperationFailure(DocumentOperationFailureCodes.Canceled, "The view ended the call.", new OperationCanceledException())
		);

		rejecting.AcquireLeaseResult = new(DocumentViewDeleteLeaseOutcome.Failed);
		List<string> log = [];

		string result = await fixture
			.Leases.RunAsync(PlanFor([canceled, rejecting], log, DeleteLeaseReleaseMode.BeforeViewUpdates))
			.ConfigureAwait(false);

		Assert.AreEqual("canceled:1", result);
		Assert.IsEmpty(log);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheStoreDidNotTakeEffect_ReleasesTheLeasesWithoutUpdatingTheViews()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a"));
		List<string> log = [];

		string result = await fixture
			.Leases.RunAsync(PlanFor(views: [view], log, release: DeleteLeaseReleaseMode.BeforeViewUpdates, applied: false))
			.ConfigureAwait(false);

		Assert.AreEqual("stored:0", result);
		Assert.AreSequenceEqual(["store"], log);
		Assert.AreEqual(1, view.ReleaseLeaseCount);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheStoreThrows_ReleasesTheLeasesAndPropagates()
	{
		var fixture = new TestHost();

		FakeLeaseDocumentView view = fixture.Register(new FakeLeaseDocumentView("a"));
		List<string> log = [];

		LeasedOperationDescriptor<string, string> plan = PlanFor(
			views: [view],
			log,
			release: DeleteLeaseReleaseMode.AfterViewUpdates,
			executeStore: () => throw new InvalidOperationException("boom")
		);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => fixture.Leases.RunAsync(plan)).ConfigureAwait(false);

		Assert.AreEqual(1, view.ReleaseLeaseCount);
	}
}
