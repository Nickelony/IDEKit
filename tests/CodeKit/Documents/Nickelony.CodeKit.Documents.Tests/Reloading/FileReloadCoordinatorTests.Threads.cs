using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Reloading;

namespace Nickelony.CodeKit.Documents.Tests;

// A dedicated thread stands for the dispatcher thread of a host: the pass starts there, and each hook runs where its documentation says.
// An earlier hook that completes asynchronously waits for a release that opens only once the starting thread has returned from the call that
// started the pass, so the coordinator is certain to be waiting for it. A hook that completes by itself, as one that yields to the thread pool
// does, can finish before the coordinator awaits it, and then the pass never leaves the starting thread.
public sealed partial class FileReloadCoordinatorTests
{
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ReloadDocumentAsync_RunsOnTheStartingThread_UntilAHookCompletesAsynchronously(bool earlierHookIsAsynchronous)
	{
		var hookThreads = new List<Thread>();
		TaskCompletionSource release = CreateRelease();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = async (filePath, _) =>
				{
					lock (hookThreads)
						hookThreads.Add(Thread.CurrentThread);

					if (earlierHookIsAsynchronous)
						await release.Task;

					return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
				},
			}
		);

		Thread starter = await StartPassOnADedicatedThreadAsync(coordinator, release, Script("one.txt"), Script("two.txt"));

		Assert.AreSame(starter, hookThreads[0]);
		AssertRanAfter(hookThreads[1], starter, earlierHookIsAsynchronous);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task DecideConflictAsync_RunsOnTheStartingThread_UntilAHookCompletesAsynchronously(bool earlierHookIsAsynchronous)
	{
		Thread? hookThread = null;
		TaskCompletionSource release = CreateRelease();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = async (filePath, _) =>
				{
					if (earlierHookIsAsynchronous)
						await release.Task;

					return CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict);
				},

				DecideConflictAsync = (_, _) =>
				{
					hookThread = Thread.CurrentThread;
					return Task.FromResult(KeepPromptResult);
				},

				ResolveConflictAsync = (_, _, _) => Task.FromResult<DocumentConflictResolutionResult?>(null),
			}
		);

		Thread starter = await StartPassOnADedicatedThreadAsync(coordinator, release, Script("conflict.txt"));

		AssertRanAfter(hookThread, starter, earlierHookIsAsynchronous);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ResolveConflictAsync_RunsOnTheStartingThread_UntilAHookCompletesAsynchronously(bool earlierHookIsAsynchronous)
	{
		Thread? hookThread = null;
		TaskCompletionSource release = CreateRelease();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = (filePath, _) => Task.FromResult(CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict)),

				DecideConflictAsync = async (_, _) =>
				{
					if (earlierHookIsAsynchronous)
						await release.Task;

					return KeepPromptResult;
				},

				ResolveConflictAsync = (_, _, _) =>
				{
					hookThread = Thread.CurrentThread;
					return Task.FromResult<DocumentConflictResolutionResult?>(null);
				},
			}
		);

		Thread starter = await StartPassOnADedicatedThreadAsync(coordinator, release, Script("conflict.txt"));

		AssertRanAfter(hookThread, starter, earlierHookIsAsynchronous);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ReportReloadFailureAsync_RunsOnTheStartingThread_UntilAHookCompletesAsynchronously(bool earlierHookIsAsynchronous)
	{
		Thread? hookThread = null;
		TaskCompletionSource release = CreateRelease();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = async (filePath, _) =>
				{
					if (earlierHookIsAsynchronous)
						await release.Task;

					return CreateReloadResult(filePath, DocumentReloadOutcome.ReadFailed);
				},

				ReportReloadFailureAsync = (_, _) =>
				{
					hookThread = Thread.CurrentThread;
					return Task.CompletedTask;
				},
			}
		);

		Thread starter = await StartPassOnADedicatedThreadAsync(coordinator, release, Script("failed.txt"));

		AssertRanAfter(hookThread, starter, earlierHookIsAsynchronous);
	}

	// Continues the hooks that wait for it on the thread pool, whichever thread opens it.
	private static TaskCompletionSource CreateRelease() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private async Task<Thread> StartPassOnADedicatedThreadAsync(
		FileReloadCoordinator<string> coordinator,
		TaskCompletionSource release,
		params string[] filePaths
	)
	{
		Thread? starter = null;
		Task? pass = null;

		coordinator.QueueFiles(filePaths);

		TestThreads.Run(() =>
		{
			starter = Thread.CurrentThread;
			pass = coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);
		});

		// The starting thread has ended, so the pass is either complete or waiting on the hook that holds the release.
		release.SetResult();

		await pass!;

		return starter!;
	}

	private static void AssertRanAfter(Thread? hookThread, Thread starter, bool earlierHookIsAsynchronous)
	{
		Assert.IsNotNull(hookThread);

		if (earlierHookIsAsynchronous)
		{
			Assert.IsTrue(hookThread.IsThreadPoolThread, "A hook after an asynchronous one runs on the thread pool.");
			Assert.AreNotSame(starter, hookThread);
		}
		else
		{
			Assert.AreSame(starter, hookThread, "A hook runs on the starting thread until one completes asynchronously.");
		}
	}
}
