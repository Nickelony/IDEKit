using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.Toolkit.FileWatching;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class FileReloadCoordinatorTests
{
	private static readonly TimeSpan s_observationTimeout = TimeSpan.FromSeconds(10);

	[TestMethod]
	[DataRow(DocumentConflictResolutionOutcome.ResolvedWithDisk)]
	[DataRow(DocumentConflictResolutionOutcome.ResolvedWithLogical)]
	[DataRow(DocumentConflictResolutionOutcome.ExternalFileConflict)]
	public async Task ProcessQueuedFilesAsync_AResolverAnswer_ReachesReportResolutionWhateverItsOutcome(DocumentConflictResolutionOutcome outcome)
	{
		var observed = new List<DocumentConflictResolutionResult>();
		var failures = new List<DocumentReloadResult>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = (filePath, _) => Task.FromResult(CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict)),
				DecideConflictAsync = (_, _) => Task.FromResult(KeepPromptResult),
				ResolveConflictAsync = (result, _, _) => Task.FromResult<DocumentConflictResolutionResult?>(CreateResolution(result, outcome)),

				ReportResolutionAsync = (resolution, _) =>
				{
					observed.Add(resolution);
					return Task.CompletedTask;
				},

				ReportReloadFailureAsync = (result, _) =>
				{
					failures.Add(result);
					return Task.CompletedTask;
				},
			}
		);

		coordinator.QueueFiles([Script("conflict.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// The hook sees the answer as the resolver gave it, and only an unresolved one is still reported as the conflict.
		Assert.HasCount(1, observed);
		Assert.AreEqual(outcome, observed[0].Outcome);
		Assert.HasCount(outcome == DocumentConflictResolutionOutcome.ExternalFileConflict ? 1 : 0, failures);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_ANullResolverAnswer_IsNotReportedAsAResolution()
	{
		int observed = 0;

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = (filePath, _) => Task.FromResult(CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict)),
				DecideConflictAsync = (_, _) => Task.FromResult(KeepPromptResult),
				ResolveConflictAsync = (_, _, _) => Task.FromResult<DocumentConflictResolutionResult?>(null),

				ReportResolutionAsync = (_, _) =>
				{
					observed++;
					return Task.CompletedTask;
				},
			}
		);

		coordinator.QueueFiles([Script("conflict.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual(0, observed);
	}

	[TestMethod]
	public async Task StartOrJoinObservedPassAsync_AFaultingPass_ReachesReportPassFaultAndKeepsTheFileQueued()
	{
		Exception? reported = null;
		var fault = new InvalidOperationException("Host callback failure.");

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = (_, _) => throw fault,

				ReportPassFaultAsync = (exception, _) =>
				{
					reported = exception;
					return Task.CompletedTask;
				},
			}
		);

		coordinator.QueueFiles([Script("one.txt")]);

		// The task completes after the report, and it never faults.
		await coordinator.StartOrJoinObservedPassAsync();

		Assert.AreSame(fault, reported);
		Assert.IsFalse(coordinator.IsRunning);
		Assert.AreEqual(1, coordinator.PendingFileCount);
	}

	[TestMethod]
	public async Task StartOrJoinObservedPassAsync_AThrowingFaultReport_IsContainedAndTheNextPassRuns()
	{
		var reloaded = new List<string>();

		bool reportCalled = false;
		bool fail = true;

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = (filePath, _) =>
				{
					if (fail)
						throw new InvalidOperationException("Host callback failure.");

					reloaded.Add(filePath);
					return Task.FromResult(CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded));
				},

				ReportPassFaultAsync = (_, _) =>
				{
					reportCalled = true;
					throw new InvalidOperationException("The report failed too.");
				},
			}
		);

		coordinator.QueueFiles([Script("one.txt")]);

		await coordinator.StartOrJoinObservedPassAsync();

		Assert.IsTrue(reportCalled);

		fail = false;
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("one.txt")], [.. reloaded]);
	}

	[TestMethod]
	public async Task StartOrJoinObservedPassAsync_AFaultingPassWithoutAReportHook_IsDroppedAndTheFileStaysQueued()
	{
		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string> { ReloadDocumentAsync = (_, _) => throw new InvalidOperationException("Host callback failure.") }
		);

		coordinator.QueueFiles([Script("one.txt")]);

		// The task of an unreported fault still completes without faulting.
		await coordinator.StartOrJoinObservedPassAsync();

		Assert.IsFalse(coordinator.IsRunning);
		Assert.AreEqual(1, coordinator.PendingFileCount);
	}

	[TestMethod]
	public async Task StartOrJoinObservedPassAsync_ACanceledPass_IsNoFaultAndKeepsTheFileQueued()
	{
		int reported = 0;

		using var cancellation = new CancellationTokenSource();
		var reloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = async (_, token) =>
				{
					reloadStarted.TrySetResult();
					await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);

					return CreateReloadResult(Script("one.txt"), DocumentReloadOutcome.Reloaded);
				},

				ReportPassFaultAsync = (_, _) =>
				{
					reported++;
					return Task.CompletedTask;
				},
			}
		);

		coordinator.QueueFiles([Script("one.txt")]);

		Task started = coordinator.StartOrJoinObservedPassAsync(cancellation.Token);

		await reloadStarted.Task.WaitAsync(s_observationTimeout, TestContext.CancellationToken);
		await cancellation.CancelAsync();
		await started;

		Assert.AreEqual(0, reported);
		Assert.AreEqual(1, coordinator.PendingFileCount);
	}

	[TestMethod]
	public async Task StartOrJoinObservedPassAsync_APassThatRuns_IsJoinedAndItsFaultGoesToTheCallerThatAwaitsItOnly()
	{
		int reported = 0;

		var reloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = async (_, _) =>
				{
					reloadStarted.TrySetResult();
					await release.Task.ConfigureAwait(false);

					throw new InvalidOperationException("Host callback failure.");
				},

				ReportPassFaultAsync = (_, _) =>
				{
					reported++;
					return Task.CompletedTask;
				},
			}
		);

		coordinator.QueueFiles([Script("one.txt")]);

		Task awaited = coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		await reloadStarted.Task.WaitAsync(s_observationTimeout, TestContext.CancellationToken);

		Task joined = coordinator.StartOrJoinObservedPassAsync();
		release.SetResult();

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => awaited);
		await joined;

		Assert.AreEqual(0, reported);
	}

	[TestMethod]
	public async Task StartOrJoinObservedPassAsync_ABatch_QueuesTheCreatedAndChangedFilesAndStartsThePass()
	{
		var reloaded = new List<string>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				reloaded.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		await coordinator.StartOrJoinObservedPassAsync(
			new FileChangeBatch(
				[
					new FileChange(Script("created.txt"), FileChangeKind.Created),
					new FileChange(Script("deleted.txt"), FileChangeKind.Deleted),
					new FileChange(Script("changed.txt"), FileChangeKind.Changed),
				]
			)
		);

		Assert.AreSequenceEqual([Script("created.txt"), Script("changed.txt")], [.. reloaded]);
	}

	[TestMethod]
	public void StartOrJoinObservedPassAsync_ANullArgument_Throws()
	{
		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath => CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded))
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => coordinator.StartOrJoinObservedPassAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(
			() => FileReloadCoordinatorExtensions.StartOrJoinObservedPassAsync<string>(null!, new FileChangeBatch([]))
		);
	}

	private static DocumentConflictResolutionResult CreateResolution(DocumentReloadResult conflict, DocumentConflictResolutionOutcome outcome) =>
		new(
			Outcome: outcome,
			Mode: DocumentConflictResolutionMode.ResolveWithLogical,
			RequestedIdentity: conflict.RequestedIdentity,
			Snapshot: conflict.Snapshot,
			ObservedOnDiskStamp: null,
			Failure: null
		);
}
