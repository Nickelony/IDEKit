using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileSystemWatcherSetTests
{
	private static readonly FileWatchSpecification[] s_twoSpecifications =
	[
		new("*.one", IncludeSubdirectories: false),
		new("*.two", IncludeSubdirectories: true),
	];

	private static readonly FileWatchSpecification[] s_fourSpecifications =
	[
		new("*.one", IncludeSubdirectories: false),
		new("*.two", IncludeSubdirectories: false),
		new("*.three", IncludeSubdirectories: true),
		new("*.four", IncludeSubdirectories: true),
	];

	private sealed class TestHost : IDisposable
	{
		private readonly TemporaryFolder _folder = new("FileSystemWatcherSet_");
		private readonly IReadOnlyList<FileWatchSpecification> _specifications;

		internal TestHost(
			Func<string, FileWatchSpecification, FileSystemWatcher>? createFileSystemWatcher = null,
			IReadOnlyList<FileWatchSpecification>? specifications = null,
			LocalPathComparisonPolicy? pathComparison = null,
			int bufferSize = 64 * 1024,
			bool reportRenames = false,
			bool useRaisableWatchers = false
		)
		{
			if (useRaisableWatchers)
			{
				createFileSystemWatcher = (root, specification) =>
				{
					var watcher = new RaisableFileSystemWatcher(root, specification.Filter);

					Watchers.Add(watcher);

					return watcher;
				};
			}

			_specifications = specifications ?? s_twoSpecifications;

			Set = new FileSystemWatcherSet(
				rootFolderPath: _folder.Path,
				pathComparison: pathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform,

				queueChange: (path, kind) =>
				{
					lock (Changes)
						Changes.Add((path, kind));
				},

				handleError: (_, _) => { },
				createFileSystemWatcher,
				bufferSize,
				logger: NullLogger.Instance,

				queueRename: reportRenames
					? (oldPath, newPath) =>
					{
						lock (Changes)
							Renames.Add((oldPath, newPath));
					}
					: null
			);
		}

		internal FileSystemWatcherSet Set { get; }

		internal List<(string Path, FileChangeKind Kind)> Changes { get; } = [];
		internal List<(string OldPath, string NewPath)> Renames { get; } = [];
		internal List<RaisableFileSystemWatcher> Watchers { get; } = [];

		internal string FolderPath => _folder.Path;

		internal bool HasChange(string path, FileChangeKind kind)
		{
			lock (Changes)
				return Changes.Any(change => change.Kind == kind && string.Equals(change.Path, path, StringComparison.OrdinalIgnoreCase));
		}

		internal bool HasAnyChange(string path)
		{
			lock (Changes)
				return Changes.Any(change => string.Equals(change.Path, path, StringComparison.OrdinalIgnoreCase));
		}

		internal Task<bool> WaitForChangeAsync(string path, FileChangeKind kind) =>
			TestPolling.ForConditionAsync(() => HasChange(path, kind), TestPolling.DefaultTimeout);

		internal FileSystemWatcherActivationOutcome Activate(
			Func<bool>? isDisposed = null,
			Action<FileSystemWatcher>? onRegistered = null,
			Action? onActivated = null
		)
		{
			return Set.Activate(
				specifications: _specifications,
				isDisposed: isDisposed ?? (() => false),
				onRegistered,
				onActivated: onActivated ?? (() => { })
			);
		}

		public void Dispose()
		{
			Set.StopAll();
			_folder.Dispose();
		}
	}

	[TestMethod]
	public void Activate_RegistersOneWatcherPerScopeAndRunsTheActivationCallbackOnce()
	{
		using var fixture = new TestHost();
		int activations = 0;

		FileSystemWatcherActivationOutcome outcome = fixture.Activate(onActivated: () => activations++);

		Assert.AreEqual(FileSystemWatcherActivationOutcome.Started, outcome);
		Assert.AreEqual(2, fixture.Set.Count);
		Assert.AreEqual(1, activations);
	}

	[TestMethod]
	[DataRow(4 * 1024)]
	[DataRow(64 * 1024)]
	public void Activate_GivesEachWatcherTheConfiguredBufferSize(int bufferSize)
	{
		using var fixture = new TestHost(bufferSize: bufferSize);
		var sizes = new List<int>();

		fixture.Activate(onRegistered: watcher => sizes.Add(watcher.InternalBufferSize));

		Assert.AreSequenceEqual([bufferSize, bufferSize], sizes);
	}

	[TestMethod]
	public void Activate_WhenTheSetIsActive_ReportsAlreadyRunningWithoutCreatingOrNotifying()
	{
		using var fixture = new TestHost();
		int activations = 0;

		fixture.Activate(onActivated: () => activations++);

		FileSystemWatcherActivationOutcome outcome = fixture.Activate(onActivated: () => activations++);

		Assert.AreEqual(FileSystemWatcherActivationOutcome.AlreadyRunning, outcome);
		Assert.AreEqual(2, fixture.Set.Count);
		Assert.AreEqual(1, activations);
	}

	[TestMethod]
	public void Activate_WhenTheOwnerIsDisposedBeforehand_CreatesNothing()
	{
		int created = 0;

		using var fixture = new TestHost(
			(root, specification) =>
			{
				created++;
				return new FileSystemWatcher(root, specification.Filter);
			}
		);

		FileSystemWatcherActivationOutcome outcome = fixture.Activate(isDisposed: () => true);

		Assert.AreEqual(FileSystemWatcherActivationOutcome.Disposed, outcome);
		Assert.AreEqual(0, created);
		Assert.AreEqual(0, fixture.Set.Count);
	}

	[TestMethod]
	public void Activate_WhenTheOwnerIsDisposedWhileActivating_ReportsDisposedWithoutTheActivationCallback()
	{
		using var fixture = new TestHost();

		int activations = 0;
		int checks = 0;

		// The entry check passes, and the check after the last watcher started sees the disposal.
		FileSystemWatcherActivationOutcome outcome = fixture.Activate(isDisposed: () => ++checks > 1, onActivated: () => activations++);

		Assert.AreEqual(FileSystemWatcherActivationOutcome.Disposed, outcome);
		Assert.AreEqual(0, activations);
	}

	[TestMethod]
	public void Activate_WhenTheSetIsStoppedBetweenRegistrationAndActivation_PropagatesTheFaultOfTheDisposedWatcher()
	{
		using var fixture = new TestHost();
		int activations = 0;

		// An error handler that runs in this window stops the set and disposes the registered watcher, so enabling it faults; the owner
		// classifies the fault as a failed start.
		Assert.ThrowsExactly<ObjectDisposedException>(() =>
			fixture.Activate(onRegistered: _ => fixture.Set.StopAll(), onActivated: () => activations++)
		);

		Assert.AreEqual(0, fixture.Set.Count);
		Assert.AreEqual(0, activations);
	}

	[TestMethod]
	public void Activate_WhenTheCreatorThrows_PropagatesAndLeavesTheSetEmpty()
	{
		using var fixture = new TestHost(static (_, _) => throw new InvalidOperationException("Simulated creation failure."));

		Assert.ThrowsExactly<InvalidOperationException>(() => fixture.Activate());
		Assert.AreEqual(0, fixture.Set.Count);
	}

	[TestMethod]
	public void StopAll_DisposesEveryWatcherAndForgetsThem()
	{
		var created = new List<FileSystemWatcher>();

		using var fixture = new TestHost(
			(root, specification) =>
			{
				var watcher = new FileSystemWatcher(root, specification.Filter);
				created.Add(watcher);

				return watcher;
			}
		);

		fixture.Activate();

		Assert.IsTrue(fixture.Set.Contains(created[0]));

		fixture.Set.StopAll();

		Assert.AreEqual(0, fixture.Set.Count);
		Assert.IsFalse(fixture.Set.Contains(created[0]));
		Assert.IsFalse(created[1].EnableRaisingEvents);
	}

	[TestMethod]
	public async Task Activate_ForwardsCreatedChangedAndDeletedEventsWithTheirKinds()
	{
		using var fixture = new TestHost();

		fixture.Activate();

		string filePath = Path.Combine(fixture.FolderPath, "watched.one");

		await File.WriteAllTextAsync(filePath, "content").ConfigureAwait(false);

		Assert.IsTrue(await fixture.WaitForChangeAsync(filePath, FileChangeKind.Created).ConfigureAwait(false));
		Assert.IsTrue(await fixture.WaitForChangeAsync(filePath, FileChangeKind.Changed).ConfigureAwait(false));

		File.Delete(filePath);

		Assert.IsTrue(await fixture.WaitForChangeAsync(filePath, FileChangeKind.Deleted).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task Activate_ForARenameOutOfTheWatchedSet_ForwardsOnlyTheDeleteOfTheOldPath()
	{
		using var fixture = new TestHost();

		string oldPath = Path.Combine(fixture.FolderPath, "inside.one");
		string newPath = Path.Combine(fixture.FolderPath, "outside.other");

		await File.WriteAllTextAsync(oldPath, "content").ConfigureAwait(false);

		fixture.Activate();
		File.Move(oldPath, newPath);

		Assert.IsTrue(await fixture.WaitForChangeAsync(oldPath, FileChangeKind.Deleted).ConfigureAwait(false));

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.IsFalse(fixture.HasAnyChange(newPath), "A path outside the watched set is never forwarded.");
	}

	[TestMethod]
	public async Task Activate_ForARenameIntoTheWatchedSet_ForwardsOnlyTheCreateOfTheNewPath()
	{
		using var fixture = new TestHost();

		string oldPath = Path.Combine(fixture.FolderPath, "outside.other");
		string newPath = Path.Combine(fixture.FolderPath, "inside.one");

		await File.WriteAllTextAsync(oldPath, "content").ConfigureAwait(false);

		fixture.Activate();
		File.Move(oldPath, newPath);

		Assert.IsTrue(await fixture.WaitForChangeAsync(newPath, FileChangeKind.Created).ConfigureAwait(false));

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.IsFalse(fixture.HasAnyChange(oldPath), "A path outside the watched set is never forwarded.");
	}

	[TestMethod]
	public void Activate_RegistersOneUnfilteredWatcherPerIncludeSubdirectoriesValue()
	{
		var requested = new List<(string Filter, bool IncludeSubdirectories)>();

		using var fixture = new TestHost(
			(root, specification) =>
			{
				requested.Add((specification.Filter, specification.IncludeSubdirectories));
				return new FileSystemWatcher(root, specification.Filter);
			},

			specifications: s_fourSpecifications
		);

		FileSystemWatcherActivationOutcome outcome = fixture.Activate();

		Assert.AreEqual(FileSystemWatcherActivationOutcome.Started, outcome);
		Assert.AreEqual(2, fixture.Set.Count);

		Assert.AreSequenceEqual([("*", false), ("*", true)], requested);
	}

	[TestMethod]
	public async Task Activate_ForwardsEventsOfEverySpecificationOfTheScopeAndDropsTheRest()
	{
		using var fixture = new TestHost(specifications: s_fourSpecifications);

		fixture.Activate();

		string firstPath = Path.Combine(fixture.FolderPath, "first.one");
		string secondPath = Path.Combine(fixture.FolderPath, "second.two");
		string unmatchedPath = Path.Combine(fixture.FolderPath, "ignored.other");

		await File.WriteAllTextAsync(unmatchedPath, "content").ConfigureAwait(false);
		await File.WriteAllTextAsync(firstPath, "content").ConfigureAwait(false);
		await File.WriteAllTextAsync(secondPath, "content").ConfigureAwait(false);

		Assert.IsTrue(await fixture.WaitForChangeAsync(firstPath, FileChangeKind.Created).ConfigureAwait(false));
		Assert.IsTrue(await fixture.WaitForChangeAsync(secondPath, FileChangeKind.Created).ConfigureAwait(false));

		File.Delete(unmatchedPath);
		File.Delete(firstPath);

		Assert.IsTrue(await fixture.WaitForChangeAsync(firstPath, FileChangeKind.Deleted).ConfigureAwait(false));

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.IsFalse(fixture.HasAnyChange(unmatchedPath), "A name that no specification matches is never forwarded.");
	}

	[TestMethod]
	public async Task Activate_WatchesSubdirectoriesOnlyForTheRecursiveScope()
	{
		using var fixture = new TestHost(specifications: s_fourSpecifications);
		string subdirectory = Path.Combine(fixture.FolderPath, "nested");

		Directory.CreateDirectory(subdirectory);
		fixture.Activate();

		string flatPath = Path.Combine(subdirectory, "flat.one");
		string recursivePath = Path.Combine(subdirectory, "recursive.four");

		await File.WriteAllTextAsync(flatPath, "content").ConfigureAwait(false);
		await File.WriteAllTextAsync(recursivePath, "content").ConfigureAwait(false);

		Assert.IsTrue(await fixture.WaitForChangeAsync(recursivePath, FileChangeKind.Created).ConfigureAwait(false));

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.IsFalse(fixture.HasAnyChange(flatPath), "A scope without subdirectories ignores nested files.");
	}

	[TestMethod]
	public async Task Activate_ForARenameWithinTheWatchedSet_ForwardsADeleteOfTheOldPathAndACreateOfTheNewPath()
	{
		using var fixture = new TestHost(specifications: s_fourSpecifications);

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.two");

		await File.WriteAllTextAsync(oldPath, "content").ConfigureAwait(false);

		fixture.Activate();
		File.Move(oldPath, newPath);

		Assert.IsTrue(await fixture.WaitForChangeAsync(oldPath, FileChangeKind.Deleted).ConfigureAwait(false));
		Assert.IsTrue(await fixture.WaitForChangeAsync(newPath, FileChangeKind.Created).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task Activate_WhenTheComparisonIgnoresCase_ForwardsAFileWhoseNameDiffersInCase()
	{
		using var fixture = new TestHost(pathComparison: LocalPathComparisonPolicy.CaseInsensitive);

		fixture.Activate();

		string filePath = Path.Combine(fixture.FolderPath, "Upper.ONE");

		await File.WriteAllTextAsync(filePath, "content").ConfigureAwait(false);

		Assert.IsTrue(await fixture.WaitForChangeAsync(filePath, FileChangeKind.Created).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task Activate_WhenTheComparisonIsCaseSensitive_DropsAFileWhoseNameDiffersInCase()
	{
		using var fixture = new TestHost(pathComparison: LocalPathComparisonPolicy.CaseSensitive);

		fixture.Activate();

		string ignoredPath = Path.Combine(fixture.FolderPath, "Upper.ONE");
		string matchedPath = Path.Combine(fixture.FolderPath, "lower.one");

		await File.WriteAllTextAsync(ignoredPath, "content").ConfigureAwait(false);
		await File.WriteAllTextAsync(matchedPath, "content").ConfigureAwait(false);

		Assert.IsTrue(await fixture.WaitForChangeAsync(matchedPath, FileChangeKind.Created).ConfigureAwait(false));

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.IsFalse(
			fixture.HasAnyChange(ignoredPath),
			"A name that differs in case from the filter is not forwarded under a case-sensitive comparison."
		);
	}

	[TestMethod]
	public void Activate_ForARenameWithinTheWatchedSet_WhenRenamesAreReported_QueuesOneRenameAndNoDeleteOrCreate()
	{
		using var fixture = new TestHost(useRaisableWatchers: true, reportRenames: true);
		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.one");

		RaiseRenamed(fixture, oldPath, newPath);

		Assert.AreEqual((oldPath, newPath), Assert.ContainsSingle(fixture.Renames));
		Assert.IsEmpty(fixture.Changes);
	}

	[TestMethod]
	public void Activate_ForARenameWithinTheWatchedSet_WhenRenamesAreNotReported_QueuesADeleteAndACreate()
	{
		using var fixture = new TestHost(useRaisableWatchers: true);
		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.one");

		RaiseRenamed(fixture, oldPath, newPath);

		Assert.AreSequenceEqual([(oldPath, FileChangeKind.Deleted), (newPath, FileChangeKind.Created)], fixture.Changes);
		Assert.IsEmpty(fixture.Renames);
	}

	[TestMethod]
	public void Activate_ForARenameOutOfTheWatchedSet_WhenRenamesAreReported_QueuesOnlyTheDeleteOfTheOldPath()
	{
		using var fixture = new TestHost(useRaisableWatchers: true, reportRenames: true);
		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "inside.one");

		RaiseRenamed(fixture, oldPath, Path.Combine(fixture.FolderPath, "outside.other"));

		Assert.AreSequenceEqual([(oldPath, FileChangeKind.Deleted)], fixture.Changes);
		Assert.IsEmpty(fixture.Renames);
	}

	[TestMethod]
	public void Activate_ForARenameIntoTheWatchedSet_WhenRenamesAreReported_QueuesOnlyTheCreateOfTheNewPath()
	{
		using var fixture = new TestHost(useRaisableWatchers: true, reportRenames: true);
		fixture.Activate();

		string newPath = Path.Combine(fixture.FolderPath, "inside.one");

		RaiseRenamed(fixture, Path.Combine(fixture.FolderPath, "outside.other"), newPath);

		Assert.AreSequenceEqual([(newPath, FileChangeKind.Created)], fixture.Changes);
		Assert.IsEmpty(fixture.Renames);
	}

	[TestMethod]
	public void Activate_ForARenameBetweenNamesNoSpecificationMatches_WhenRenamesAreReported_QueuesNothing()
	{
		using var fixture = new TestHost(useRaisableWatchers: true, reportRenames: true);
		fixture.Activate();

		RaiseRenamed(fixture, Path.Combine(fixture.FolderPath, "before.other"), Path.Combine(fixture.FolderPath, "after.other"));

		Assert.IsEmpty(fixture.Changes);
		Assert.IsEmpty(fixture.Renames);
	}

	[TestMethod]
	public void Activate_ForARenameThatOnlyChangesTheCase_WhenRenamesAreReported_QueuesADeleteAndACreate()
	{
		using var fixture = new TestHost(
			useRaisableWatchers: true,
			pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
			reportRenames: true
		);

		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "name.one");
		string newPath = Path.Combine(fixture.FolderPath, "NAME.one");

		RaiseRenamed(fixture, oldPath, newPath);

		Assert.AreSequenceEqual([(oldPath, FileChangeKind.Deleted), (newPath, FileChangeKind.Created)], fixture.Changes);
		Assert.IsEmpty(fixture.Renames);
	}

	// Raises the event on the watcher of the scope that holds files of the flat specification, without touching the file system.
	private static void RaiseRenamed(TestHost fixture, string oldPath, string newPath)
	{
		RaisableFileSystemWatcher watcher = fixture.Watchers.Single(candidate => !candidate.IncludeSubdirectories);
		watcher.RaiseRenamed(Path.GetDirectoryName(newPath) ?? string.Empty, Path.GetFileName(newPath), Path.GetFileName(oldPath));
	}

	private sealed class RaisableFileSystemWatcher(string path, string filter) : FileSystemWatcher(path, filter)
	{
		internal void RaiseEvent(WatcherChangeTypes type, string directory, string name)
		{
			var arguments = new FileSystemEventArgs(type, directory, name);

			switch (type)
			{
				case WatcherChangeTypes.Created:
					OnCreated(arguments);
					break;

				case WatcherChangeTypes.Deleted:
					OnDeleted(arguments);
					break;

				default:
					OnChanged(arguments);
					break;
			}
		}

		internal void RaiseRenamed(string directory, string name, string oldName) =>
			OnRenamed(new RenamedEventArgs(changeType: WatcherChangeTypes.Renamed, directory, name, oldName));
	}

	[TestMethod]
	public void Activate_ForARenameThatTheRecursiveGroupMatchesToo_WhenRenamesAreReported_QueuesOneRenameFromTheRecursiveWatcherOnly()
	{
		using var fixture = new TestHost(
			specifications: [new FileWatchSpecification("*", IncludeSubdirectories: true), new FileWatchSpecification("*.one", IncludeSubdirectories: false)],
			useRaisableWatchers: true,
			reportRenames: true
		);

		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.one");

		RaiseRenamedOnEveryWatcher(fixture, oldPath, newPath);

		Assert.AreEqual((oldPath, newPath), Assert.ContainsSingle(fixture.Renames));
		Assert.IsEmpty(fixture.Changes);
	}

	[TestMethod]
	public void Activate_ForARenameThatOnlyTheRootOnlyGroupMatches_WhenRenamesAreReported_QueuesTheRename()
	{
		using var fixture = new TestHost(
			specifications: [new FileWatchSpecification("*.two", IncludeSubdirectories: true), new FileWatchSpecification("*.one", IncludeSubdirectories: false)],
			useRaisableWatchers: true,
			reportRenames: true
		);

		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.one");

		RaiseRenamedOnEveryWatcher(fixture, oldPath, newPath);

		Assert.AreEqual((oldPath, newPath), Assert.ContainsSingle(fixture.Renames));
	}

	[TestMethod]
	public void Activate_ForARenameThatTheRecursiveGroupMatchesByOneNameOnly_WhenRenamesAreReported_QueuesTheCoveredNameOnceAndTheOtherAsACreate()
	{
		using var fixture = new TestHost(
			specifications: [new FileWatchSpecification("*.two", IncludeSubdirectories: true), new FileWatchSpecification("*", IncludeSubdirectories: false)],
			useRaisableWatchers: true,
			reportRenames: true
		);

		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "before.two");
		string newPath = Path.Combine(fixture.FolderPath, "after.one");

		RaiseRenamedOnEveryWatcher(fixture, oldPath, newPath);

		// The recursive watcher reports the covered old name as a deletion; the root-only watcher leaves that name to it and
		// reports the new name, which only it matches, as a creation.
		Assert.IsEmpty(fixture.Renames);
		Assert.AreSequenceEqual([(oldPath, FileChangeKind.Deleted), (newPath, FileChangeKind.Created)], fixture.Changes);
	}

	[TestMethod]
	public void Activate_ForARenameThatBothGroupsMatch_WhenRenamesAreNotReported_QueuesTheDeleteAndTheCreateOfEachGroup()
	{
		using var fixture = new TestHost(
			specifications: [new FileWatchSpecification("*", IncludeSubdirectories: true), new FileWatchSpecification("*.one", IncludeSubdirectories: false)],
			useRaisableWatchers: true
		);

		fixture.Activate();

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.one");

		RaiseRenamedOnEveryWatcher(fixture, oldPath, newPath);

		Assert.AreSequenceEqual(
			[(oldPath, FileChangeKind.Deleted), (newPath, FileChangeKind.Created), (oldPath, FileChangeKind.Deleted), (newPath, FileChangeKind.Created)],
			fixture.Changes
		);
	}

	private static void RaiseRenamedOnEveryWatcher(TestHost fixture, string oldPath, string newPath)
	{
		foreach (RaisableFileSystemWatcher watcher in fixture.Watchers)
			watcher.RaiseRenamed(Path.GetDirectoryName(newPath) ?? string.Empty, Path.GetFileName(newPath), Path.GetFileName(oldPath));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Activate_ForACreateChangeAndDeleteOfACoveredName_LeavesThemToTheRecursiveWatcherOnlyWhenRenamesAreReported(bool reportRenames)
	{
		using var fixture = new TestHost(
			specifications: [new FileWatchSpecification("*", IncludeSubdirectories: true), new FileWatchSpecification("*.one", IncludeSubdirectories: false)],
			useRaisableWatchers: true,
			reportRenames: reportRenames
		);

		fixture.Activate();

		RaisableFileSystemWatcher rootOnly = fixture.Watchers.Single(candidate => !candidate.IncludeSubdirectories);

		foreach (WatcherChangeTypes type in new[] { WatcherChangeTypes.Created, WatcherChangeTypes.Changed, WatcherChangeTypes.Deleted })
			rootOnly.RaiseEvent(type, fixture.FolderPath, "covered.one");

		// With renames on the recursive watcher reports the name, so the root-only watcher queues nothing; without them
		// the root-only watcher keeps queuing, as it always did.
		Assert.HasCount(reportRenames ? 0 : 3, fixture.Changes);
	}

	[TestMethod]
	public void Activate_WhenRenamesAreReported_ActivatesTheRecursiveWatcherFirst()
	{
		using var fixture = new TestHost(
			specifications: [new FileWatchSpecification("*.one", IncludeSubdirectories: false), new FileWatchSpecification("*", IncludeSubdirectories: true)],
			useRaisableWatchers: true,
			reportRenames: true
		);

		fixture.Activate();

		Assert.AreSequenceEqual([true, false], [.. fixture.Watchers.Select(watcher => watcher.IncludeSubdirectories)]);
	}

	[TestMethod]
	public void Activate_WhenRenamesAreNotReported_ActivatesTheScopesInTheOrderOfTheSpecifications()
	{
		using var fixture = new TestHost(
			specifications: [new FileWatchSpecification("*.one", IncludeSubdirectories: false), new FileWatchSpecification("*", IncludeSubdirectories: true)],
			useRaisableWatchers: true
		);

		fixture.Activate();

		Assert.AreSequenceEqual([false, true], [.. fixture.Watchers.Select(watcher => watcher.IncludeSubdirectories)]);
	}
}
