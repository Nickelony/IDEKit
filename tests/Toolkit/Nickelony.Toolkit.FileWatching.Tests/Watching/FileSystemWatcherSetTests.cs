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
		private readonly TemporaryDirectory _folder = new("FileSystemWatcherSet_");
		private readonly IReadOnlyList<FileWatchSpecification> _specifications;

		internal TestHost(
			Func<string, FileWatchSpecification, FileSystemWatcher>? createFileSystemWatcher = null,
			bool mergeBySubdirectoryScope = false,
			IReadOnlyList<FileWatchSpecification>? specifications = null
		)
		{
			_specifications = specifications ?? s_twoSpecifications;

			Set = new FileSystemWatcherSet(
				rootFolderPath: _folder.Path,
				pathComparison: LocalPathComparisonPolicy.ForCurrentPlatform,

				queueChange: (path, kind) =>
				{
					lock (Changes)
						Changes.Add((path, kind));
				},

				handleError: (_, _) => { },
				createFileSystemWatcher,
				mergeBySubdirectoryScope,
				logger: NullLogger.Instance
			);
		}

		internal FileSystemWatcherSet Set { get; }

		internal List<(string Path, FileChangeKind Kind)> Changes { get; } = [];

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
	public void Activate_RegistersOneWatcherPerSpecificationAndRunsTheActivationCallbackOnce()
	{
		using var fixture = new TestHost();
		int activations = 0;

		FileSystemWatcherActivationOutcome outcome = fixture.Activate(onActivated: () => activations++);

		Assert.AreEqual(FileSystemWatcherActivationOutcome.Started, outcome);
		Assert.AreEqual(2, fixture.Set.Count);
		Assert.AreEqual(1, activations);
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
	public async Task Activate_ForARenameWithinTheWatchedSet_ForwardsADeleteOfTheOldPathAndACreateOfTheNewPath()
	{
		using var fixture = new TestHost();

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.one");

		await File.WriteAllTextAsync(oldPath, "content").ConfigureAwait(false);

		fixture.Activate();
		File.Move(oldPath, newPath);

		Assert.IsTrue(await fixture.WaitForChangeAsync(oldPath, FileChangeKind.Deleted).ConfigureAwait(false));
		Assert.IsTrue(await fixture.WaitForChangeAsync(newPath, FileChangeKind.Created).ConfigureAwait(false));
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

		Assert.IsFalse(fixture.HasChange(newPath, FileChangeKind.Created), "A path outside the watched set is never forwarded.");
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

		Assert.IsFalse(fixture.HasChange(oldPath, FileChangeKind.Deleted), "A path outside the watched set is never forwarded.");
	}

	[TestMethod]
	public async Task Activate_WatchesSubdirectoriesOnlyWhereTheSpecificationRecurses()
	{
		using var fixture = new TestHost();
		string subdirectory = Path.Combine(fixture.FolderPath, "nested");

		Directory.CreateDirectory(subdirectory);
		fixture.Activate();

		string flatPath = Path.Combine(subdirectory, "flat.one");
		string recursivePath = Path.Combine(subdirectory, "recursive.two");

		await File.WriteAllTextAsync(flatPath, "content").ConfigureAwait(false);
		await File.WriteAllTextAsync(recursivePath, "content").ConfigureAwait(false);

		Assert.IsTrue(await fixture.WaitForChangeAsync(recursivePath, FileChangeKind.Created).ConfigureAwait(false));

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.IsFalse(fixture.HasChange(flatPath, FileChangeKind.Created), "A specification without subdirectories ignores nested files.");
	}

	[TestMethod]
	public void Activate_WhenMergedBySubdirectoryScope_RegistersOneUnfilteredWatcherPerIncludeSubdirectoriesValue()
	{
		var requested = new List<(string Filter, bool IncludeSubdirectories)>();

		using var fixture = new TestHost(
			(root, specification) =>
			{
				requested.Add((specification.Filter, specification.IncludeSubdirectories));
				return new FileSystemWatcher(root, specification.Filter);
			},

			mergeBySubdirectoryScope: true,
			specifications: s_fourSpecifications
		);

		FileSystemWatcherActivationOutcome outcome = fixture.Activate();

		Assert.AreEqual(FileSystemWatcherActivationOutcome.Started, outcome);
		Assert.AreEqual(2, fixture.Set.Count);

		CollectionAssert.AreEqual(new[] { ("*", false), ("*", true) }, requested);
	}

	[TestMethod]
	public void Activate_WhenNotMerged_RegistersOneWatcherPerSpecificationWithItsOwnFilter()
	{
		var requested = new List<string>();

		using var fixture = new TestHost(
			(root, specification) =>
			{
				requested.Add(specification.Filter);
				return new FileSystemWatcher(root, specification.Filter);
			},

			specifications: s_fourSpecifications
		);

		fixture.Activate();

		Assert.AreEqual(4, fixture.Set.Count);
		CollectionAssert.AreEqual(new[] { "*.one", "*.two", "*.three", "*.four" }, requested);
	}

	[TestMethod]
	public async Task Activate_WhenMerged_ForwardsEventsOfEverySpecificationOfTheScopeAndDropsTheRest()
	{
		using var fixture = new TestHost(mergeBySubdirectoryScope: true, specifications: s_fourSpecifications);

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
	public async Task Activate_WhenMerged_WatchesSubdirectoriesOnlyForTheRecursiveScope()
	{
		using var fixture = new TestHost(mergeBySubdirectoryScope: true, specifications: s_fourSpecifications);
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
	public async Task Activate_WhenMerged_ForARenameOutOfTheWatchedSet_ForwardsOnlyTheDeleteOfTheOldPath()
	{
		using var fixture = new TestHost(mergeBySubdirectoryScope: true);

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
	public async Task Activate_WhenMerged_ForARenameIntoTheWatchedSet_ForwardsOnlyTheCreateOfTheNewPath()
	{
		using var fixture = new TestHost(mergeBySubdirectoryScope: true);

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
	public async Task Activate_WhenMerged_ForARenameWithinTheWatchedSet_ForwardsADeleteOfTheOldPathAndACreateOfTheNewPath()
	{
		using var fixture = new TestHost(mergeBySubdirectoryScope: true, specifications: s_fourSpecifications);

		string oldPath = Path.Combine(fixture.FolderPath, "before.one");
		string newPath = Path.Combine(fixture.FolderPath, "after.two");

		await File.WriteAllTextAsync(oldPath, "content").ConfigureAwait(false);

		fixture.Activate();
		File.Move(oldPath, newPath);

		Assert.IsTrue(await fixture.WaitForChangeAsync(oldPath, FileChangeKind.Deleted).ConfigureAwait(false));
		Assert.IsTrue(await fixture.WaitForChangeAsync(newPath, FileChangeKind.Created).ConfigureAwait(false));
	}
}
