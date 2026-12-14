namespace Nickelony.Toolkit.FileWatching.Tests;

// Raises the rename events of the watcher by hand, so no test depends on when the operating system reports one.
[TestClass]
public sealed class FileWatcherRenameTests
{
	private static readonly FileWatchSpecification[] s_specifications = [new("*.ext", IncludeSubdirectories: true)];

	private static readonly FileWatchSpecification[] s_twoGroups =
	[
		new("*", IncludeSubdirectories: true),
		new("*.txt", IncludeSubdirectories: false),
	];

	private sealed class RenameHost : IDisposable
	{
		private readonly TemporaryFolder _folder = new("FileWatcherRename_");
		private readonly List<RaisableFileSystemWatcher> _nativeWatchers = [];
		private readonly List<FileChangeBatch> _batches = [];

		internal RenameHost(bool reportRenames, FileWatchSpecification[]? specifications = null)
		{
			Watcher = new FileWatcher(
				rootFolderPath: _folder.Path,

				dispatchAsync: (batch, _) =>
				{
					lock (_batches)
						_batches.Add(batch);

					return Task.CompletedTask;
				},

				watchSpecifications: specifications ?? s_specifications,

				createFileSystemWatcher: (root, specification) =>
				{
					var native = new RaisableFileSystemWatcher(root, specification.Filter);

					_nativeWatchers.Add(native);

					return native;
				},

				// The tests dispatch by hand, so no timer may split a window into two batches.
				options: new FileWatcherOptions
				{
					ReportRenames = reportRenames,
					DispatchDebounceDelay = TimeSpan.FromHours(1),
					MaxDispatchDelay = TimeSpan.FromHours(1),
				}
			);

			Assert.AreEqual(FileWatcherStartOutcome.Started, Watcher.Start().Outcome);
		}

		internal FileWatcher Watcher { get; }

		internal string Path(string fileName) => System.IO.Path.Combine(_folder.Path, fileName);
		internal string Normalized(string fileName) => LocalPath.Normalize(Path(fileName));
		internal void Rename(string oldName, string newName) => _nativeWatchers[0].RaiseRenamed(_folder.Path, newName, oldName);

		internal RaisableFileSystemWatcher Scope(bool includeSubdirectories) =>
			_nativeWatchers.Single(native => native.IncludeSubdirectories == includeSubdirectories);

		internal void RenameOnEveryScope(string oldName, string newName)
		{
			foreach (RaisableFileSystemWatcher native in _nativeWatchers)
				native.RaiseRenamed(_folder.Path, newName, oldName);
		}

		internal void Overflow() => _nativeWatchers[0].RaiseError(new InternalBufferOverflowException("The watcher overflowed."));

		internal async Task<IReadOnlyList<FileChange>> DispatchAsync()
		{
			await Watcher.DispatchPendingChangesAsync().ConfigureAwait(false);

			lock (_batches)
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

	[TestMethod]
	public async Task ALateReportOfARenameFromTheRootOnlyScope_NeverLandsAfterALaterChangeOfThePath()
	{
		// The recursive and the root-only watcher raise on their own threads, so the root-only report of a rename can arrive
		// after the recursive watcher saw the new file at the old name. The root-only watcher leaves the rename out.
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "changed", Name: "a.txt", OldName: null),
			(Recursive: false, Event: "changed", Name: "a.txt", OldName: null),
			(Recursive: true, Event: "renamed", Name: "d.txt", OldName: "a.txt"),
			(Recursive: true, Event: "created", Name: "a.txt", OldName: null),
			(Recursive: false, Event: "renamed", Name: "d.txt", OldName: "a.txt"),
			(Recursive: false, Event: "created", Name: "a.txt", OldName: null)
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[
				new FileChange(host.Normalized("d.txt"), FileChangeKind.Renamed, host.Normalized("a.txt")),
				new FileChange(host.Normalized("d.txt"), FileChangeKind.Changed),
				new FileChange(host.Normalized("a.txt"), FileChangeKind.Created),
			],

			changes
		);
	}

	[TestMethod]
	public async Task ALateReportOfARenameAfterANewFileAtTheOldName_KeepsTheNewFile()
	{
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "renamed", Name: "d.txt", OldName: "a.txt"),
			(Recursive: true, Event: "created", Name: "a.txt", OldName: null),
			(Recursive: true, Event: "changed", Name: "a.txt", OldName: null),
			(Recursive: false, Event: "renamed", Name: "d.txt", OldName: "a.txt"),
			(Recursive: false, Event: "created", Name: "a.txt", OldName: null),
			(Recursive: false, Event: "changed", Name: "a.txt", OldName: null)
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[new FileChange(host.Normalized("d.txt"), FileChangeKind.Renamed, host.Normalized("a.txt")), new FileChange(host.Normalized("a.txt"), FileChangeKind.Created)],
			changes
		);
	}

	[TestMethod]
	public async Task AChainThroughATemporaryNameThatTwoScopesReport_IsOneRenameFromTheFirstNameToTheLast()
	{
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "renamed", Name: "t.txt", OldName: "a.txt"),
			(Recursive: true, Event: "renamed", Name: "b.txt", OldName: "t.txt"),
			(Recursive: false, Event: "renamed", Name: "t.txt", OldName: "a.txt"),
			(Recursive: false, Event: "renamed", Name: "b.txt", OldName: "t.txt")
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("b.txt"), FileChangeKind.Renamed, host.Normalized("a.txt"))], changes);
	}

	[TestMethod]
	public async Task AMoveOverAnExistingFile_WithTheRootOnlyScopeBehind_DeletesTheMovedNameAndChangesTheTarget()
	{
		// W1: the late root-only deletion of the replaced file must not land after the rename and delete the new file.
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "deleted", Name: "a.txt", OldName: null),
			(Recursive: true, Event: "renamed", Name: "a.txt", OldName: "c.txt"),
			(Recursive: false, Event: "deleted", Name: "a.txt", OldName: null),
			(Recursive: false, Event: "renamed", Name: "a.txt", OldName: "c.txt")
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("c.txt"), FileChangeKind.Deleted), new FileChange(host.Normalized("a.txt"), FileChangeKind.Changed)], changes);
	}

	[TestMethod]
	public async Task ASaveThroughATemporaryFile_WithTheRootOnlyScopeBehind_ChangesTheFile()
	{
		// W2: the usual save of an editor; the temporary name matches only the recursive group.
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "created", Name: "a.txt.tmp", OldName: null),
			(Recursive: true, Event: "changed", Name: "a.txt.tmp", OldName: null),
			(Recursive: true, Event: "deleted", Name: "a.txt", OldName: null),
			(Recursive: true, Event: "renamed", Name: "a.txt", OldName: "a.txt.tmp"),
			(Recursive: false, Event: "deleted", Name: "a.txt", OldName: null),
			(Recursive: false, Event: "renamed", Name: "a.txt", OldName: "a.txt.tmp")
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("a.txt"), FileChangeKind.Changed)], changes);
	}

	[TestMethod]
	public async Task ALateRootOnlyChangeOfTheOldName_AfterTheRecursiveRename_NamesNoGoneFile()
	{
		// W3.
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "changed", Name: "a.txt", OldName: null),
			(Recursive: true, Event: "renamed", Name: "b.txt", OldName: "a.txt"),
			(Recursive: false, Event: "changed", Name: "a.txt", OldName: null)
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[new FileChange(host.Normalized("b.txt"), FileChangeKind.Renamed, host.Normalized("a.txt")), new FileChange(host.Normalized("b.txt"), FileChangeKind.Changed)],
			changes
		);
	}

	[TestMethod]
	public async Task ALateRootOnlyCreationOfTheOldName_AfterTheRecursiveRename_NamesNoGoneFile()
	{
		// W4.
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "created", Name: "a.txt", OldName: null),
			(Recursive: true, Event: "renamed", Name: "b.txt", OldName: "a.txt"),
			(Recursive: false, Event: "created", Name: "a.txt", OldName: null)
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("b.txt"), FileChangeKind.Created)], changes);
	}

	[TestMethod]
	public async Task ABehindRootOnlyStreamOfAChangedAndRenamedFile_AddsNothingToTheRecursiveStream()
	{
		// W5.
		using var host = new RenameHost(reportRenames: true, s_twoGroups);

		Raise(
			host,
			(Recursive: true, Event: "changed", Name: "a.txt", OldName: null),
			(Recursive: true, Event: "renamed", Name: "b.txt", OldName: "a.txt"),
			(Recursive: false, Event: "changed", Name: "a.txt", OldName: null),
			(Recursive: false, Event: "renamed", Name: "b.txt", OldName: "a.txt")
		);

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[new FileChange(host.Normalized("b.txt"), FileChangeKind.Renamed, host.Normalized("a.txt")), new FileChange(host.Normalized("b.txt"), FileChangeKind.Changed)],
			changes
		);
	}

	private static void Raise(RenameHost host, params (bool Recursive, string Event, string Name, string? OldName)[] events)
	{
		string root = host.Path(string.Empty);

		foreach ((bool recursive, string kind, string name, string? oldName) in events)
		{
			RaisableFileSystemWatcher native = host.Scope(includeSubdirectories: recursive);

			switch (kind)
			{
				case "changed":
					native.RaiseChanged(root, name);
					break;

				case "created":
					native.RaiseCreated(root, name);
					break;

				case "deleted":
					native.RaiseDeleted(root, name);
					break;

				default:
					native.RaiseRenamed(root, name, oldName ?? string.Empty);
					break;
			}
		}
	}

	public required TestContext TestContext { get; set; }

	private sealed class RaisableFileSystemWatcher(string path, string filter) : FileSystemWatcher(path, filter)
	{
		internal void RaiseChanged(string directory, string name) => OnChanged(new FileSystemEventArgs(WatcherChangeTypes.Changed, directory, name));
		internal void RaiseDeleted(string directory, string name) => OnDeleted(new FileSystemEventArgs(WatcherChangeTypes.Deleted, directory, name));
		internal void RaiseCreated(string directory, string name) => OnCreated(new FileSystemEventArgs(WatcherChangeTypes.Created, directory, name));

		internal void RaiseRenamed(string directory, string name, string oldName) =>
			OnRenamed(new RenamedEventArgs(changeType: WatcherChangeTypes.Renamed, directory, name, oldName));

		internal void RaiseError(Exception exception) => OnError(new ErrorEventArgs(exception));
	}

	[TestMethod]
	public async Task ASwapOfTwoFilesThroughATemporaryName_IsAChangeOfBothFiles()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("a.ext", "temporary.ext");
		host.Rename("b.ext", "a.ext");
		host.Rename("temporary.ext", "b.ext");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("a.ext"), FileChangeKind.Changed), new FileChange(host.Normalized("b.ext"), FileChangeKind.Changed)], changes);
	}

	[TestMethod]
	public async Task ARenameThatAFileIsCreatedBeneathBeforeItIsRenamedAgain_KeepsTheRenamesApplicableInOrder()
	{
		using var host = new RenameHost(reportRenames: true);

		host.Rename("a.ext", "b.ext");
		host.Watcher.QueueChange(host.Path("a.ext"), FileChangeKind.Created);
		host.Rename("b.ext", "c.ext");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[new FileChange(host.Normalized("c.ext"), FileChangeKind.Renamed, host.Normalized("a.ext")), new FileChange(host.Normalized("a.ext"), FileChangeKind.Created)],
			changes
		);
	}

	[TestMethod]
	public async Task ARenameThatTwoScopesReport_IsOneRenamedChange()
	{
		// The recursive and the flat scope each own a native watcher, and both see a rename at the root.
		using var host = new RenameHost(reportRenames: true, [new FileWatchSpecification("*", IncludeSubdirectories: true), new FileWatchSpecification("*.txt", IncludeSubdirectories: false)]);

		host.RenameOnEveryScope("a.txt", "b.txt");

		IReadOnlyList<FileChange> changes = await host.DispatchAsync().ConfigureAwait(false);

		Assert.AreSequenceEqual([new FileChange(host.Normalized("b.txt"), FileChangeKind.Renamed, host.Normalized("a.txt"))], changes);
	}
}
