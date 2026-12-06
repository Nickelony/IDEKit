namespace Nickelony.Toolkit.FileWatching.Tests;

/// <summary>
/// Covers how a watcher that waits for locked files holds back the change of a file that another program has open,
/// with real files.
/// </summary>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
public sealed class FileWatcherLockedFileTests
{
	private static readonly FileWatchSpecification[] s_specifications = [new("*.ext", IncludeSubdirectories: true)];

	private static FileWatcherOptions Options(TimeSpan maxLockedFileWait)
	{
		return new()
		{
			DispatchDebounceDelay = TimeSpan.FromMilliseconds(20),
			MaxDispatchDelay = TimeSpan.FromMilliseconds(100),
			MaxLockedFileWait = maxLockedFileWait,
		};
	}

	private static FileStream HoldWithoutSharing(string path) =>
		new(path, mode: FileMode.OpenOrCreate, access: FileAccess.ReadWrite, share: FileShare.None);

	[TestMethod]
	public async Task AChangeOfALockedFile_IsReportedOnceAfterTheHandleCloses()
	{
		using var folder = new TemporaryFolder("FileWatcherLocked_");

		string path = Path.Combine(folder.Path, "saved.ext");
		string normalizedPath = LocalPath.Normalize(path);

		var batches = new List<FileChangeBatch>();
		var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: folder.Path,

			dispatchAsync: (batch, _) =>
			{
				lock (batches)
					batches.Add(batch);

				reported.TrySetResult();

				return Task.CompletedTask;
			},

			watchSpecifications: s_specifications,
			options: Options(TimeSpan.FromSeconds(30))
		);

		FileStream held = HoldWithoutSharing(path);

		try
		{
			watcher.QueueChange(path, FileChangeKind.Changed);

			await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

			lock (batches)
				Assert.IsEmpty(batches, "A file that is held without sharing is not reported.");
		}
		finally
		{
			await held.DisposeAsync().ConfigureAwait(false);
		}

		await reported.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		lock (batches)
		{
			FileChangeBatch batch = Assert.ContainsSingle(batches);

			Assert.AreEqual(new FileChange(normalizedPath, FileChangeKind.Changed), Assert.ContainsSingle(batch.Changes));
			Assert.IsEmpty(batch.LockedChanges);
		}
	}

	[TestMethod]
	public async Task AChangeOfAFileThatStaysLocked_IsReportedInChangesAndNamedLockedWhenTheWaitRunsOut()
	{
		using var folder = new TemporaryFolder("FileWatcherLocked_");

		string path = Path.Combine(folder.Path, "busy.ext");
		var reported = new TaskCompletionSource<FileChangeBatch>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: folder.Path,

			dispatchAsync: (batch, _) =>
			{
				reported.TrySetResult(batch);
				return Task.CompletedTask;
			},

			watchSpecifications: s_specifications,
			options: Options(TimeSpan.FromMilliseconds(300))
		);

		using FileStream held = HoldWithoutSharing(path);

		watcher.QueueChange(path, FileChangeKind.Created);

		FileChangeBatch batch = await reported.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(new FileChange(LocalPath.Normalize(path), FileChangeKind.Created), Assert.ContainsSingle(batch.Changes));
		Assert.AreEqual(new FileChange(LocalPath.Normalize(path), FileChangeKind.Created), Assert.ContainsSingle(batch.LockedChanges));
	}

	[TestMethod]
	public async Task WithTheDefaultOptions_AChangeOfALockedFileIsReportedAtOnce()
	{
		using var folder = new TemporaryFolder("FileWatcherLocked_");

		string path = Path.Combine(folder.Path, "busy.ext");
		var reported = new TaskCompletionSource<FileChangeBatch>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: folder.Path,

			dispatchAsync: (batch, _) =>
			{
				reported.TrySetResult(batch);
				return Task.CompletedTask;
			},

			watchSpecifications: s_specifications,
			options: new FileWatcherOptions { DispatchDebounceDelay = TimeSpan.FromMilliseconds(20), MaxDispatchDelay = TimeSpan.FromMilliseconds(100) }
		);

		using FileStream held = HoldWithoutSharing(path);

		watcher.QueueChange(path, FileChangeKind.Changed);

		FileChangeBatch batch = await reported.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(new FileChange(LocalPath.Normalize(path), FileChangeKind.Changed), Assert.ContainsSingle(batch.Changes));
		Assert.IsEmpty(batch.LockedChanges);
	}

	[TestMethod]
	public async Task AChangeOfAFileThatIsNotLocked_IsReportedWithoutWaitingForTheLockedOnes()
	{
		using var folder = new TemporaryFolder("FileWatcherLocked_");

		string busyPath = Path.Combine(folder.Path, "busy.ext");
		string freePath = Path.Combine(folder.Path, "free.ext");

		await File.WriteAllTextAsync(freePath, "content", TestContext.CancellationToken).ConfigureAwait(false);

		var reported = new TaskCompletionSource<FileChangeBatch>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: folder.Path,

			dispatchAsync: (batch, _) =>
			{
				reported.TrySetResult(batch);
				return Task.CompletedTask;
			},

			watchSpecifications: s_specifications,
			options: Options(TimeSpan.FromSeconds(30))
		);

		using FileStream held = HoldWithoutSharing(busyPath);

		watcher.QueueChange(busyPath, FileChangeKind.Changed);
		watcher.QueueChange(freePath, FileChangeKind.Changed);

		FileChangeBatch batch = await reported.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(new FileChange(LocalPath.Normalize(freePath), FileChangeKind.Changed), Assert.ContainsSingle(batch.Changes));
	}

	public required TestContext TestContext { get; set; }
}
