using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentViewReloadHooksFactoryTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	[TestMethod]
	public async Task ReloadHooks_PublishTheHeldBackText_SoAChangedFileUnderItIsAConflict_ThatTheDecisionResolves()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		DocumentReloadOutcome? decided = null;

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				fixture.Coordinator,
				fixture.Dispatcher,

				(conflict, _) =>
				{
					decided = conflict.Outcome;
					return Task.FromResult<DocumentConflictResolutionMode?>(DocumentConflictResolutionMode.ResolveWithDisk);
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// Without the publication the store would see a clean document and reload over the typed text without asking.
		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, decided);
		Assert.AreEqual("changed on disk", view.Text);
		Assert.IsFalse(view.HasPendingEdits);
	}

	[TestMethod]
	public async Task ReloadHooks_ANullDecision_KeepsTheConflictAndReportsIt()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		var reported = new List<DocumentReloadResult>();

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				coordinator: fixture.Coordinator,
				dispatcher: fixture.Dispatcher,
				decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

				reportHooks: new DocumentViewReloadReportHooks
				{
					ReportReloadFailureAsync = (result, _) =>
					{
						reported.Add(result);
						return Task.CompletedTask;
					},
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, reported.Single().Outcome);
		Assert.AreEqual("typed", view.Text);
	}

	[TestMethod]
	public async Task ReloadHooks_ThePromptOfAPassStartedOffTheDispatcher_StartsOnTheDispatcherThread()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		var view = new FakePublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		int promptThreadId = -1;

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				fixture.Coordinator,
				fixture.Dispatcher,

				(_, _) =>
				{
					promptThreadId = Environment.CurrentManagedThreadId;
					return Task.FromResult<DocumentConflictResolutionMode?>(DocumentConflictResolutionMode.ResolveWithDisk);
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// The pass runs on the test thread and on the pool, and the prompt of a host shows a dialog, so it must reach the views' thread.
		Assert.AreNotEqual(-1, promptThreadId);
		Assert.AreEqual(fixture.PumpThreadId, promptThreadId);
		Assert.AreEqual("changed on disk", view.Text);
	}

	[TestMethod]
	public async Task ReloadHooks_TheReloadFailureReportOfACallOffTheDispatcher_StartsOnTheDispatcherThread()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		int reportThreadId = -1;

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			coordinator: fixture.Coordinator,
			dispatcher: fixture.Dispatcher,
			decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

			reportHooks: new DocumentViewReloadReportHooks
			{
				ReportReloadFailureAsync = (_, _) =>
				{
					reportThreadId = Environment.CurrentManagedThreadId;
					return Task.CompletedTask;
				},
			}
		);

		await hooks.ReportReloadFailureAsync!(CreateConflict(fixture), TestContext.CancellationToken);

		Assert.AreNotEqual(Environment.CurrentManagedThreadId, reportThreadId);
		Assert.AreEqual(fixture.PumpThreadId, reportThreadId);
	}

	[TestMethod]
	public async Task ReloadHooks_ThePassFaultReport_StartsOnTheDispatcherThread_AndKeepsTheFault()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);

		Exception? reported = null;
		int reportThreadId = -1;

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			coordinator: fixture.Coordinator,
			dispatcher: fixture.Dispatcher,
			decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

			reportHooks: new DocumentViewReloadReportHooks
			{
				ReportPassFaultAsync = (exception, _) =>
				{
					reported = exception;
					reportThreadId = Environment.CurrentManagedThreadId;

					return Task.CompletedTask;
				},
			}
		);

		var fault = new InvalidOperationException("A hook of the pass threw.");

		await hooks.ReportPassFaultAsync!(fault, TestContext.CancellationToken);

		Assert.AreSame(fault, reported);
		Assert.AreEqual(fixture.PumpThreadId, reportThreadId);
	}

	[TestMethod]
	public async Task ReloadHooks_NoPassFaultReport_LeavesTheHookUnset()
	{
		await using var fixture = new CoordinatorTestHost();

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			fixture.Coordinator,
			fixture.Dispatcher,
			(_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null)
		);

		Assert.IsNull(hooks.ReportPassFaultAsync);
		Assert.IsNull(hooks.ReportResolutionAsync);
		Assert.IsNull(hooks.ReportReloadFailureAsync);
	}

	[TestMethod]
	public async Task ReloadHooks_AReportHooksValueThatSetsOneCallback_LeavesTheOtherHooksUnset()
	{
		await using var fixture = new CoordinatorTestHost();

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			fixture.Coordinator,
			fixture.Dispatcher,
			(_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),
			new DocumentViewReloadReportHooks { ReportResolutionAsync = (_, _) => Task.CompletedTask }
		);

		Assert.IsNotNull(hooks.ReportResolutionAsync);
		Assert.IsNull(hooks.ReportReloadFailureAsync);
		Assert.IsNull(hooks.ReportPassFaultAsync);
	}

	[TestMethod]
	public async Task ReloadHooks_ADispatcherThatCompletesWithoutRunningTheCall_FaultsTheHook()
	{
		await using var fixture = new CoordinatorTestHost();
		bool decided = false;

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			fixture.Coordinator,
			new ScriptedUiDispatcher(_ => Task.CompletedTask),

			(_, _) =>
			{
				decided = true;
				return Task.FromResult<DocumentConflictResolutionMode?>(null);
			}
		);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => hooks.DecideConflictAsync!(CreateConflict(fixture), TestContext.CancellationToken));

		Assert.IsFalse(decided);
	}

	[TestMethod]
	public async Task ReloadHooks_AChangedFileOfACleanDocument_ReportsTheSnapshotsBeforeAndAfter_OnTheDispatcherThread()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		var view = new FakePublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);

		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		var reported = new List<(string Before, string After, int ThreadId)>();

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				coordinator: fixture.Coordinator,
				dispatcher: fixture.Dispatcher,
				decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

				reportHooks: new DocumentViewReloadReportHooks
				{
					ReportReloadedAsync = (before, after, _) =>
					{
						reported.Add((before.Content, after.Content, Environment.CurrentManagedThreadId));
						return Task.CompletedTask;
					},
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		(string before, string after, int threadId) = Assert.ContainsSingle(reported);

		Assert.AreEqual("initial", before);
		Assert.AreEqual("changed on disk", after);
		Assert.AreEqual(fixture.PumpThreadId, threadId);
		Assert.AreEqual("changed on disk", view.Text, "Every view followed the file before the report.");
	}

	[TestMethod]
	public async Task ReloadHooks_AFaultOfTheReloadReport_DoesNotFailThePass_AndPostsTheFaultToTheDispatcher()
	{
		await using var fixture = new CoordinatorTestHost();

		string otherPath = Path.Combine(fixture.FolderPath, "other.txt");

		File.WriteAllText(otherPath, "other initial");

		var view = new FakePublishingView("first");
		var otherView = new FakePublishingView("second");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);
		await fixture.Coordinator.OpenWithViewAsync(otherPath, otherView, s_openOptions);

		File.WriteAllText(fixture.DocumentPath, "changed on disk");
		File.WriteAllText(otherPath, "other changed on disk");

		var fault = new InvalidOperationException("The review cannot start.");
		int reports = 0;

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				coordinator: fixture.Coordinator,
				dispatcher: fixture.Dispatcher,
				decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

				reportHooks: new DocumentViewReloadReportHooks
				{
					ReportReloadedAsync = (_, _, _) =>
					{
						reports++;
						throw fault;
					},
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath, otherPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual(2, reports, "The fault of the first report does not keep the file behind it from reloading.");
		Assert.AreEqual("changed on disk", view.Text);
		Assert.AreEqual("other changed on disk", otherView.Text);

		Assert.HasCount(2, fixture.Posted);

		InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => fixture.Posted[0]());

		Assert.AreSame(fault, thrown);
	}

	[TestMethod]
	public async Task ReloadHooks_AResolvedConflict_ReportsTheResolutionOnTheDispatcherThreadAfterTheViewsFollow()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		var view = new FakePublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		var reported = new List<(DocumentConflictResolutionOutcome Outcome, string ViewText, int ThreadId)>();

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				coordinator: fixture.Coordinator,
				dispatcher: fixture.Dispatcher,
				decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(DocumentConflictResolutionMode.ResolveWithDisk),

				reportHooks: new DocumentViewReloadReportHooks
				{
					ReportResolutionAsync = (resolution, _) =>
					{
						reported.Add((resolution.Outcome, view.Text, Environment.CurrentManagedThreadId));
						return Task.CompletedTask;
					},
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		(DocumentConflictResolutionOutcome outcome, string viewText, int threadId) = Assert.ContainsSingle(reported);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, outcome);
		Assert.AreEqual("changed on disk", viewText, "Every view followed the resolution before the report.");
		Assert.AreEqual(fixture.PumpThreadId, threadId);
	}

	[TestMethod]
	public async Task ReloadHooks_AFaultOfTheResolutionReport_DoesNotFailThePass_AndPostsTheFaultToTheDispatcher()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		var fault = new InvalidOperationException("The baseline cannot move.");

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				coordinator: fixture.Coordinator,
				dispatcher: fixture.Dispatcher,
				decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(DocumentConflictResolutionMode.ResolveWithDisk),
				reportHooks: new DocumentViewReloadReportHooks { ReportResolutionAsync = (_, _) => throw fault }
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual("changed on disk", view.Text);

		InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => Assert.ContainsSingle(fixture.Posted)());

		Assert.AreSame(fault, thrown);
	}

	[TestMethod]
	public async Task ReloadHooks_AFileWrittenWithTheSameText_ReportsNoReload()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions);

		File.WriteAllText(fixture.DocumentPath, "initial");
		File.SetLastWriteTimeUtc(fixture.DocumentPath, DateTime.UtcNow.AddMinutes(1));

		int reports = 0;

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			coordinator: fixture.Coordinator,
			dispatcher: fixture.Dispatcher,
			decideConflictAsync: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

			reportHooks: new DocumentViewReloadReportHooks
			{
				ReportReloadedAsync = (_, _, _) =>
				{
					reports++;
					return Task.CompletedTask;
				},
			}
		);

		DocumentReloadResult reloaded = await hooks.ReloadDocumentAsync(fixture.DocumentPath, TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, reloaded.Outcome);
		Assert.AreEqual(0, reports);
	}

	[TestMethod]
	public async Task ReloadHooks_ANullArgument_Throws()
	{
		await using var fixture = new CoordinatorTestHost();

		static Task<DocumentConflictResolutionMode?> Decide(DocumentReloadResult _1, CancellationToken _2) =>
			Task.FromResult<DocumentConflictResolutionMode?>(null);

		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewReloadHooksFactory.Create(null!, fixture.Dispatcher, Decide));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewReloadHooksFactory.Create(fixture.Coordinator, null!, Decide));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewReloadHooksFactory.Create(fixture.Coordinator, fixture.Dispatcher, null!));
	}

	[TestMethod]
	public async Task ReloadHooks_ATokenCanceledBeforeTheReload_ReportACanceledReloadInsteadOfAReloadThatTheViewsBlocked()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions)).Snapshot!;

		// A canceled publication asks no view to publish, so the view still holds text the store does not have.
		view.Type("edited");

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			fixture.Coordinator,
			fixture.Dispatcher,
			(_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null)
		);

		DocumentReloadResult reloaded = await hooks.ReloadDocumentAsync(opened.DocumentUri.LocalPath!, cancellation.Token);

		Assert.AreEqual(DocumentReloadOutcome.Canceled, reloaded.Outcome);
		Assert.AreEqual(opened.DocumentUri, reloaded.Snapshot?.DocumentUri);
		Assert.IsTrue(view.HasPendingEdits);
	}

	[TestMethod]
	public async Task ReloadHooks_AViewThatCannotPublish_ReportTheReloadAsBlockedByViewsWithTheCurrentSnapshot()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, view, s_openOptions)).Snapshot!;

		view.Type("typed");
		view.ThrowOnPublish = true;

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			fixture.Coordinator,
			fixture.Dispatcher,
			(_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null)
		);

		DocumentReloadResult reloaded = await hooks.ReloadDocumentAsync(opened.DocumentUri.LocalPath!, TestContext.CancellationToken);

		// The reload never reached the store, so no store operation is in progress: the host tells a blocked reload from one that waits.
		Assert.AreEqual(DocumentReloadOutcome.BlockedByViews, reloaded.Outcome);
		Assert.AreEqual(opened.DocumentUri, reloaded.Snapshot?.DocumentUri);
	}

	private static DocumentReloadResult CreateConflict(CoordinatorTestHost fixture) =>
		new(DocumentReloadOutcome.ExternalFileConflict, new DocumentRequestIdentity(default, TestDocumentUris.Of(fixture.DocumentPath), 0), null);

	public required TestContext TestContext { get; set; }
}
