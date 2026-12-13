namespace Nickelony.Toolkit.FileWatching.Tests;

// Raises the rename events of the watcher by hand, so no test depends on when the operating system reports one.
[TestClass]
public sealed class FileWatcherRenameTests
{
	private static readonly FileWatchSpecification[] s_specifications = [new("*.ext", IncludeSubdirectories: true)];

	private sealed class RenameHost : IDisposable
	{
		private readonly TemporaryFolder _folder = new("FileWatcherRename_");
		private readonly List<RaisableFileSystemWatcher> _nativeWatchers = [];
		private readonly List<FileChangeBatch> _batches = [];

		internal RenameHost(bool reportRenames)
		{
			Watcher = new FileWatcher(
				rootFolderPath: _folder.Path,

				dispatchAsync: (batch, _) =>
				{
					_batches.Add(batch);
					return Task.CompletedTask;
				},

				watchSpecifications: s_specifications,

				createFileSystemWatcher: (root, specification) =>
				{
					var native = new RaisableFileSystemWatcher(root, specification.Filter);

					_nativeWatchers.Add(native);

					return native;
				},

				options: new FileWatcherOptions { ReportRenames = reportRenames }
			);

			Assert.AreEqual(FileWatcherStartOutcome.Started, Watcher.Start().Outcome);
		}

		internal FileWatcher Watcher { get; }

		internal string Path(string fileName) => System.IO.Path.Combine(_folder.Path, fileName);
		internal string Normalized(string fileName) => LocalPath.Normalize(Path(fileName));
		internal void Rename(string oldName, string newName) => _nativeWatchers[0].RaiseRenamed(_folder.Path, newName, oldName);
		internal void Overflow() => _nativeWatchers[0].RaiseError(new InternalBufferOverflowException("The watcher overflowed."));

		internal async Task<IReadOnlyList<FileChange>> DispatchAsync()
		{
			await Watcher.DispatchPendingChangesAsync().ConfigureAwait(false);
			return [.. _batches.SelectMany(batch => batch.Changes)];
		}

		public void Dispose()
		{
			Watcher.Dispose();
			_folder.Dispose();
		}
	}

	[TestMethod]
	public async Task ARename_WhenRenamesAreReported_IsOneRenamedChangeWithTheOldPath()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("before.ext", "after.ext");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("after.ext"), FileChangeKind.Renamed, host.Normalized("before.ext"))], changes);
	}

	[TestMethod]
	public async Task ARename_WhenRenamesAreNotReported_IsADeleteAndACreate()
	{
		using var host = new RenameHost(reportRenames: false);

		host.Rename("before.ext", "after.ext");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[new FileChange(host.Normalized("before.ext"), FileChangeKind.Deleted), new FileChange(host.Normalized("after.ext"), FileChangeKind.Created)],
			changes
		);
	}

	[TestMethod]
	public async Task ARenameThatTheWindowRenamesAgain_IsOneRenameFromTheFirstOldPathToTheLastNewPath()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("first.ext", "second.ext");
		host.Rename("second.ext", "third.ext");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("third.ext"), FileChangeKind.Renamed, host.Normalized("first.ext"))], changes);
	}

	[TestMethod]
	public async Task ARenameThatTheWindowWritesTo_IsTheRenameAndAChangeOfTheNewPath()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("before.ext", "after.ext");
		host.Watcher.QueueChange(host.Path("after.ext"), FileChangeKind.Changed);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[new FileChange(host.Normalized("after.ext"), FileChangeKind.Renamed, host.Normalized("before.ext")), new FileChange(host.Normalized("after.ext"), FileChangeKind.Changed)],
			changes
		);
	}

	[TestMethod]
	public async Task ARenameOutOfTheWatchedSet_WhenRenamesAreReported_IsADeleteOfTheOldPath()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("inside.ext", "outside.other");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("inside.ext"), FileChangeKind.Deleted)], changes);
	}

	[TestMethod]
	public async Task ARenameIntoTheWatchedSet_WhenRenamesAreReported_IsACreateOfTheNewPath()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("outside.other", "inside.ext");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("inside.ext"), FileChangeKind.Created)], changes);
	}

	[TestMethod]
	public async Task ARenameWhoseOldPathCannotBeNormalized_IsACreateOfTheNewPath()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Watcher.QueueRename("relative-before.ext", host.Path("after.ext"));

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("after.ext"), FileChangeKind.Created)], changes);
	}

	[TestMethod]
	public async Task ARenameThatWasPendingWhenTheWatcherOverflowed_IsStillDeliveredAsARename()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("before.ext", "after.ext");
		host.Overflow();

		Assert.AreEqual(0, host.Watcher.ActiveWatcherCount, "The overflow stopped the native watchers.");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("after.ext"), FileChangeKind.Renamed, host.Normalized("before.ext"))], changes);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Start_RealFileSystemWatcher_WithReportRenames_DeliversTheRenameOfAFileAsOneChange()
	{
		using var folder = new TemporaryFolder("FileWatcherRealReportRenames_");

		string originalPath = Path.Combine(folder.Path, "original.ext");
		string renamedPath = Path.Combine(folder.Path, "renamed.ext");
		string normalizedOriginalPath = LocalPath.Normalize(originalPath);
		string normalizedRenamedPath = LocalPath.Normalize(renamedPath);

		var renameDispatched = new TaskCompletionSource<FileChange>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: folder.Path,

			dispatchAsync: (batch, _) =>
			{
				foreach (FileChange change in batch.Changes.Where(change => change.Kind == FileChangeKind.Renamed))
					renameDispatched.TrySetResult(change);

				return Task.CompletedTask;
			},

			watchSpecifications: s_specifications,
			options: new FileWatcherOptions { ReportRenames = true }
		);

		await File.WriteAllTextAsync(originalPath, "return 1", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		File.Move(originalPath, renamedPath);

		FileChange renamed = await renameDispatched.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(new FileChange(normalizedRenamedPath, FileChangeKind.Renamed, normalizedOriginalPath), renamed);
	}

	public required TestContext TestContext { get; set; }

	private sealed class RaisableFileSystemWatcher(string path, string filter) : FileSystemWatcher(path, filter)
	{
		internal void RaiseRenamed(string directory, string name, string oldName) =>
			OnRenamed(new RenamedEventArgs(changeType: WatcherChangeTypes.Renamed, directory, name, oldName));

		internal void RaiseError(Exception exception) => OnError(new ErrorEventArgs(exception));
	}
}
