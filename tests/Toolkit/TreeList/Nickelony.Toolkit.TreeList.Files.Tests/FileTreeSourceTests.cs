namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreeSourceTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly FakeTimeProvider _clock = new();

	private FileTreeSource CreateSource(FileTreeSourceOptions? options = null) =>
		new(rootFolderPath: _tree.Root, fileSystem: _tree, options, timeProvider: _clock);

	private FileTreeSource CreateWatchedSource(RecordingFileWatcherFactory factory)
	{
		return new(
			rootFolderPath: _tree.Root,
			fileSystem: _tree,

			options: FileTreeSourceOptions.Default with
			{
				CompactFolders = false,
			},

			timeProvider: _clock,
			watcherFactory: factory.Factory
		);
	}

	private static string[] Names(IEnumerable<FileTreeItem> items) => [.. items.Select(item => item.Name)];

	[TestMethod]
	public void GetRoots_ListsFoldersFirstThenFilesByName()
	{
		_ = _tree.AddFile("zeta.txt");
		_ = _tree.AddFile("Alpha.txt");

		_ = _tree.AddFolder("src");
		_ = _tree.AddFolder("docs");

		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });

		Assert.AreSequenceEqual(["docs", "src", "Alpha.txt", "zeta.txt"], Names(source.GetRoots()));
	}

	[TestMethod]
	public void GetRoots_WithTheRootShown_IsTheRootItemAlone()
	{
		_ = _tree.AddFile("a.txt");

		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { ShowRoot = true });

		Assert.HasCount(1, source.GetRoots());
		Assert.AreEqual(source.RootFolderPath, source.GetRoots()[0].FilePath);
		Assert.IsTrue(source.GetRoots()[0].IsDirectory);
	}

	[TestMethod]
	public void GetRoots_OfAMissingRoot_IsEmptyAndDoesNotThrow()
	{
		using FileTreeSource source = new(_tree.PathOf("missing"), _tree, timeProvider: _clock);
		Assert.IsEmpty(source.GetRoots());
	}

	[TestMethod]
	public async Task GetChildrenAsync_ListsTheContentOfAFolder()
	{
		string folder = _tree.AddFolder("src");

		_ = _tree.AddFile("src/b.cs");
		_ = _tree.AddFile("src/a.cs");

		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });

		IReadOnlyList<FileTreeItem> children = await source.GetChildrenAsync(new FileTreeItem(folder, "src", true), CancellationToken.None);

		Assert.AreSequenceEqual(["a.cs", "b.cs"], Names(children));
	}

	[TestMethod]
	public async Task GetChildrenAsync_OfAVanishedFolder_IsEmpty_BecauseItsParentDropsTheItem()
	{
		using FileTreeSource source = CreateSource();

		IReadOnlyList<FileTreeItem> children = await source.GetChildrenAsync(
			new FileTreeItem(_tree.PathOf("gone"), "gone", true),
			CancellationToken.None
		);

		Assert.IsEmpty(children);
	}

	[TestMethod]
	public void CompactFolders_FoldAChainOfSingleFoldersIntoOneRow()
	{
		_ = _tree.AddFile("src/main/java/App.java");
		_ = _tree.AddFile("src/main/java/Util.java");

		using FileTreeSource source = CreateSource();

		FileTreeItem row = source.GetRoots().Single();

		Assert.AreEqual("java", row.Name);
		Assert.AreEqual(_tree.PathOf("src/main/java"), row.FilePath);

		Assert.AreSequenceEqual(["src", "main", "java"], [.. row.SegmentNames]);
		Assert.AreSequenceEqual([_tree.PathOf("src"), _tree.PathOf("src/main"), _tree.PathOf("src/main/java")], [.. row.SegmentPaths]);

		Assert.AreEqual("src/main/java", row.Describe().Label);
	}

	[TestMethod]
	public void CompactFolders_StopAtAFolderWithSeveralItemsOrAFile()
	{
		_ = _tree.AddFile("a/b/one.txt");
		_ = _tree.AddFolder("c/d");
		_ = _tree.AddFile("c/readme.md");
		using FileTreeSource source = CreateSource();

		FileTreeItem[] rows = [.. source.GetRoots()];

		Assert.AreEqual(_tree.PathOf("a/b"), rows[0].FilePath);
		Assert.AreEqual(_tree.PathOf("c"), rows[1].FilePath);
		Assert.IsEmpty(rows[1].SegmentNames);
	}

	[TestMethod]
	public void CompactFolders_CanBeTurnedOff()
	{
		_ = _tree.AddFile("a/b/one.txt");
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });

		Assert.AreEqual(_tree.PathOf("a"), source.GetRoots().Single().FilePath);
	}

	[TestMethod]
	public void TheExcludeGlobs_LeaveOutTheMatchingEntries()
	{
		_ = _tree.AddFolder(".git");

		_ = _tree.AddFile("keep.txt");
		_ = _tree.AddFile("skip.tmp");

		using FileTreeSource source = CreateSource(
			FileTreeSourceOptions.Default with
			{
				ExcludeGlobs = [".git", "*.tmp"],
				PathComparison = LocalPathComparisonPolicy.CaseInsensitive,
			}
		);

		Assert.AreSequenceEqual(["keep.txt"], Names(source.GetRoots()));
	}

	[TestMethod]
	public void TheOptions_ListEverythingByDefault_AndRefuseABadGlob()
	{
		Assert.IsEmpty(FileTreeSourceOptions.Default.ExcludeGlobs);
		Assert.IsFalse(FileTreeSourceOptions.Default.HonorGitIgnore);

		Assert.ThrowsExactly<ArgumentNullException>(() => FileTreeSourceOptions.Default with { ExcludeGlobs = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FileTreeSourceOptions.Default with { ExcludeGlobs = [null!] });
		Assert.ThrowsExactly<ArgumentException>(() => FileTreeSourceOptions.Default with { ExcludeGlobs = [" "] });
	}

	[TestMethod]
	public void GetAncestorKeys_ListsTheFoldersFromTheTopDown()
	{
		using FileTreeSource source = CreateSource();

		Assert.AreSequenceEqual([_tree.PathOf("a"), _tree.PathOf("a/b")], [.. source.GetAncestorKeys(_tree.PathOf("a/b/c.txt"))]);
		Assert.IsEmpty(source.GetAncestorKeys(_tree.PathOf("c.txt")));
	}

	[TestMethod]
	public void GetAncestorKeys_WithTheRootShown_StartsAtTheRoot()
	{
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { ShowRoot = true });
		Assert.AreSequenceEqual([_tree.Root, _tree.PathOf("a")], [.. source.GetAncestorKeys(_tree.PathOf("a/c.txt"))]);
	}

	[TestMethod]
	public void HandleFoldersChanged_InsideACompactChain_ReloadsTheFolderAndTheListingAboveTheChain()
	{
		_ = _tree.AddFile("a/b/c.txt");

		using FileTreeSource source = CreateSource();
		List<ItemsChangedEventArgs<string>> changes = [];

		source.ItemsChanged += (_, e) => changes.Add(e);
		source.HandleFoldersChanged([_tree.PathOf("a/b")], [_tree.PathOf("a/b/c.txt")], []);

		Assert.AreSequenceEqual(
			[_tree.PathOf("a/b")],
			[.. changes.Where(change => change.Kind == TreeListChangeKind.Invalidated).Select(change => change.Key)]
		);

		Assert.IsTrue(
			changes.Any(change => change.Kind == TreeListChangeKind.Reset),
			"The chain starts at the top level, so the root listing reloads."
		);
	}

	[TestMethod]
	public void HandleFoldersChanged_DeepInATreeThatIsNotCompact_ReloadsTheFolderAndItsParentOnly()
	{
		_ = _tree.AddFile("src/main/java/App.java");

		_ = _tree.AddFolder("src/main/res");
		_ = _tree.AddFolder("src/test");
		_ = _tree.AddFolder("docs");

		using FileTreeSource source = CreateSource();
		List<string> reloaded = [];

		source.ItemsChanged += (_, e) => reloaded.Add(e.Kind == TreeListChangeKind.Reset ? "<root>" : e.Key);
		source.HandleFoldersChanged([_tree.PathOf("src/main/java")], [_tree.PathOf("src/main/java/Util.java")], []);

		Assert.AreSequenceEqual(
			[_tree.PathOf("src/main/java"), _tree.PathOf("src/main")],
			reloaded,
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public void HandleFoldersChanged_OfTheTopLevel_ReadsTheRootListingBeforeTheResetSoTheControllerReadsNothing()
	{
		_ = _tree.AddFile("a/b/c.txt");

		using FileTreeSource source = CreateSource();

		IReadOnlyList<FileTreeItem> first = source.GetRoots();
		IReadOnlyList<FileTreeItem>? listedByReset = null;

		int readsDuringReset = -1;

		source.ItemsChanged += (_, _) =>
		{
			int before = _tree.ReadCount;

			listedByReset = source.GetRoots();

			readsDuringReset = _tree.ReadCount - before;
		};

		_ = _tree.AddFile("z.txt");
		source.HandleFoldersChanged([_tree.Root], [_tree.PathOf("z.txt")], []);

		Assert.AreEqual(0, readsDuringReset);
		Assert.AreEqual(2, listedByReset?.Count);
		Assert.HasCount(1, first);
	}

	[TestMethod]
	public void GetRoots_AfterRefresh_ListsWhatTheDiskHoldsNow()
	{
		_ = _tree.AddFile("a.txt");

		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });
		Assert.HasCount(1, source.GetRoots());

		_ = _tree.AddFile("b.txt");
		source.Refresh();

		Assert.HasCount(2, source.GetRoots());
	}

	[TestMethod]
	public void HandleFoldersChanged_WithoutCompactFolders_ReloadsOnlyTheFolder()
	{
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });
		List<ItemsChangedEventArgs<string>> changes = [];
		source.ItemsChanged += (_, e) => changes.Add(e);

		source.HandleFoldersChanged([_tree.PathOf("a/b")], [], []);

		Assert.HasCount(1, changes);
		Assert.AreEqual(_tree.PathOf("a/b"), changes[0].Key);
	}

	[TestMethod]
	public void HandleFoldersChanged_OfAFolderOutsideTheRoot_IsIgnored()
	{
		using FileTreeSource source = CreateSource();
		int raised = 0;
		source.ItemsChanged += (_, _) => raised++;

		source.HandleFoldersChanged([TestPaths.SecondaryRoot], [], []);

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public async Task HandleBatchAsync_ReloadsTheParentsOfCreatedAndDeletedPathsButNotOfChangedOnes()
	{
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });
		List<string> reloaded = [];
		source.ItemsChanged += (_, e) => reloaded.Add(e.Kind == TreeListChangeKind.Reset ? "<root>" : e.Key);

		await source.HandleBatchAsync(
			new FileChangeBatch([
				new FileChange(_tree.PathOf("a/new.txt"), FileChangeKind.Created),
				new FileChange(_tree.PathOf("a/old.txt"), FileChangeKind.Deleted),
				new FileChange(_tree.PathOf("b/edited.txt"), FileChangeKind.Changed),
				new FileChange(_tree.PathOf("top.txt"), FileChangeKind.Created),
			]),

			CancellationToken.None
		);

		Assert.AreSequenceEqual([_tree.PathOf("a"), "<root>"], reloaded, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task HandleBatchAsync_SkipsTheEchoOfAChangeTheTreeMadeItself_UntilTheWindowEnds()
	{
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });
		int raised = 0;
		source.HandleFoldersChanged([], [_tree.PathOf("a/new.txt")], []);
		source.ItemsChanged += (_, _) => raised++;
		FileChangeBatch batch = new([new FileChange(_tree.PathOf("a/new.txt"), FileChangeKind.Created)]);

		await source.HandleBatchAsync(batch, CancellationToken.None);
		Assert.AreEqual(0, raised);

		_clock.Advance(TimeSpan.FromSeconds(2));
		source.HandleFoldersChanged([], [_tree.PathOf("a/new.txt")], []);
		_clock.Advance(TimeSpan.FromSeconds(2));
		await source.HandleBatchAsync(batch, CancellationToken.None);

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task HandleBatchAsync_ReloadsAnOutsideChangeInsideTheWindowOfTheTreesOwnChange()
	{
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });

		List<string> reloaded = [];
		string file = _tree.PathOf("sub/f.txt");

		source.HandleFoldersChanged([_tree.PathOf("sub")], [file], []);
		source.ItemsChanged += (_, e) => reloaded.Add(e.Key);

		// The creation the tree made is the echo; the deletion that follows inside the window is someone else's, and so is a second creation.
		await source.HandleBatchAsync(new FileChangeBatch([new FileChange(file, FileChangeKind.Created)]), CancellationToken.None);
		Assert.IsEmpty(reloaded);

		await source.HandleBatchAsync(new FileChangeBatch([new FileChange(file, FileChangeKind.Deleted)]), CancellationToken.None);
		await source.HandleBatchAsync(new FileChangeBatch([new FileChange(file, FileChangeKind.Created)]), CancellationToken.None);

		Assert.AreSequenceEqual([_tree.PathOf("sub"), _tree.PathOf("sub")], reloaded);
	}

	[TestMethod]
	public async Task HandleBatchAsync_ExpectsTheDeletionOfAMovedSourceButNotOfACopiedOne()
	{
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });
		FileOperationService service = new(_tree, FileNamePolicy.Windows);
		using IDisposable follow = source.Follow(service);

		string moved = _tree.AddFile("src/moved.txt");
		string copied = _tree.AddFile("src/copied.txt");
		string target = _tree.AddFolder("dst");

		_ = await service.TransferAsync(
			sourcePaths: [moved],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: CancellationToken.None
		);

		_ = await service.TransferAsync(
			sourcePaths: [copied],
			destinationFolderPath: target,
			mode: FileTransferMode.Copy,
			cancellationToken: CancellationToken.None
		);

		List<string> reloaded = [];
		source.ItemsChanged += (_, e) => reloaded.Add(e.Key);

		await source.HandleBatchAsync(new FileChangeBatch([new FileChange(moved, FileChangeKind.Deleted)]), CancellationToken.None);
		Assert.IsEmpty(reloaded);

		await source.HandleBatchAsync(new FileChangeBatch([new FileChange(copied, FileChangeKind.Deleted)]), CancellationToken.None);

		Assert.AreSequenceEqual([_tree.PathOf("src")], reloaded);
	}

	[TestMethod]
	public void Follow_ReloadsTheFoldersOfEveryOperationUntilTheHandleIsDisposed()
	{
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });

		FileOperationService service = new(_tree, FileNamePolicy.Windows);
		int raised = 0;

		source.ItemsChanged += (_, _) => raised++;
		IDisposable follow = source.Follow(service);

		_ = service
			.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None)
			.GetAwaiter()
			.GetResult();

		int whileFollowing = raised;
		follow.Dispose();

		_ = service
			.CreateAsync(parentFolderPath: _tree.Root, rawInput: "b.txt", isFolder: false, cancellationToken: CancellationToken.None)
			.GetAwaiter()
			.GetResult();

		Assert.AreEqual(1, whileFollowing);
		Assert.AreEqual(whileFollowing, raised);
	}

	[TestMethod]
	public void Refresh_OfTheWholeTree_ReportsAReset()
	{
		using FileTreeSource source = CreateSource();
		TreeListChangeKind? kind = null;
		source.ItemsChanged += (_, e) => kind = e.Kind;

		source.Refresh();

		Assert.AreEqual(TreeListChangeKind.Reset, kind);
	}

	[TestMethod]
	public void TheKeyComparer_FollowsThePathComparison()
	{
		using FileTreeSource insensitive = CreateSource(
			FileTreeSourceOptions.Default with
			{
				PathComparison = LocalPathComparisonPolicy.CaseInsensitive,
			}
		);

		using FileTreeSource sensitive = CreateSource(
			FileTreeSourceOptions.Default with
			{
				PathComparison = LocalPathComparisonPolicy.CaseSensitive,
			}
		);

		Assert.IsTrue(insensitive.KeyComparer.Equals("C:\\A", "c:\\a"));
		Assert.IsFalse(sensitive.KeyComparer.Equals("C:\\A", "c:\\a"));
	}

	[TestMethod]
	public async Task AWatcherThatFailsWhileRunning_IsReplacedAfterAPauseAndTheTreeReloads()
	{
		RecordingFileWatcherFactory factory = new();
		using FileTreeSource source = CreateWatchedSource(factory);

		Assert.AreEqual(FileWatcherStartOutcome.Started, source.StartWatching());

		StubFileWatcher first = factory.GetActiveWatcher(_tree.Root)!;
		List<TreeListChangeKind> changes = [];
		FileWatchFailedEventArgs? failure = null;

		source.ItemsChanged += (_, e) => changes.Add(e.Kind);
		source.FileWatchFailed += (_, e) => failure = e;

		factory.Fail(first, new IOException("buffer overflow"));

		await TestPolling.UntilAsync(() => _clock.ArmedTimerCount > 0, TestPolling.DefaultTimeout);
		Assert.HasCount(1, factory.CreationsFor(_tree.Root));

		_clock.Advance(TimeSpan.FromSeconds(2));
		await TestPolling.UntilAsync(() => failure is not null, TestPolling.DefaultTimeout);

		Assert.AreEqual("buffer overflow", failure!.Error.Message);
		Assert.AreEqual(FileWatcherStartOutcome.Started, failure.RestartOutcome);
		Assert.HasCount(2, factory.CreationsFor(_tree.Root));
		Assert.IsTrue(first.IsDisposed);
		Assert.IsNotNull(factory.GetActiveWatcher(_tree.Root));
		Assert.Contains(TreeListChangeKind.Reset, changes);
		Assert.AreEqual(FileWatcherStartOutcome.AlreadyRunning, source.StartWatching());
	}

	[TestMethod]
	public async Task AWatcherThatKeepsFailing_IsReplacedThreeTimesWithinAMinuteAndThenNotAgain()
	{
		RecordingFileWatcherFactory factory = new();
		using FileTreeSource source = CreateWatchedSource(factory);
		List<FileWatchFailedEventArgs> failures = [];

		source.FileWatchFailed += (_, e) => failures.Add(e);

		Assert.AreEqual(FileWatcherStartOutcome.Started, source.StartWatching());

		for (int failure = 1; failure <= 4; failure++)
		{
			factory.Fail(factory.GetActiveWatcher(_tree.Root)!, new IOException($"lost {failure}"));

			await TestPolling.UntilAsync(() => _clock.ArmedTimerCount > 0, TestPolling.DefaultTimeout);

			_clock.Advance(TimeSpan.FromSeconds(2));

			await TestPolling.UntilAsync(() => failures.Count == failure, TestPolling.DefaultTimeout);
		}

		Assert.AreSequenceEqual(
			[FileWatcherStartOutcome.Started, FileWatcherStartOutcome.Started, FileWatcherStartOutcome.Started, null],
			[.. failures.Select(failed => failed.RestartOutcome)]
		);

		Assert.HasCount(4, factory.CreationsFor(_tree.Root), "The first watcher and three replacements.");
		Assert.IsNull(factory.GetActiveWatcher(_tree.Root), "The fourth failure left the tree without a watcher.");
		Assert.AreEqual("lost 4", failures[3].Error.Message);
		Assert.AreEqual(FileWatcherStartOutcome.Started, source.StartWatching(), "A host starts the watcher again by hand.");
	}

	[TestMethod]
	public async Task AWatcherThatFailsAfterTheMinuteOfAnEarlierRestart_IsReplacedAgain()
	{
		RecordingFileWatcherFactory factory = new();
		using FileTreeSource source = CreateWatchedSource(factory);
		List<FileWatchFailedEventArgs> failures = [];

		source.FileWatchFailed += (_, e) => failures.Add(e);

		_ = source.StartWatching();

		for (int failure = 1; failure <= 5; failure++)
		{
			factory.Fail(factory.GetActiveWatcher(_tree.Root)!, new IOException($"lost {failure}"));

			await TestPolling.UntilAsync(() => _clock.ArmedTimerCount > 0, TestPolling.DefaultTimeout);

			// The third failure comes two minutes after the first two restarts, which leave the window, so the budget starts over.
			_clock.Advance(failure == 3 ? TimeSpan.FromMinutes(2) : TimeSpan.FromSeconds(2));

			await TestPolling.UntilAsync(() => failures.Count == failure, TestPolling.DefaultTimeout);
		}

		Assert.IsTrue(failures.All(failed => failed.RestartOutcome == FileWatcherStartOutcome.Started));
		Assert.HasCount(6, factory.CreationsFor(_tree.Root));
	}

	[TestMethod]
	public async Task AReplacementThatCannotStart_IsReportedWithItsOutcome()
	{
		RecordingFileWatcherFactory factory = new();
		StubFileWatcher first = factory.Enqueue(_tree.Root, new StubFileWatcher());
		_ = factory.Enqueue(_tree.Root, StubFileWatcher.FailingAtStart(factory.Fail));

		using FileTreeSource source = CreateWatchedSource(factory);
		FileWatchFailedEventArgs? failure = null;

		source.FileWatchFailed += (_, e) => failure = e;

		_ = source.StartWatching();

		factory.Fail(first, new IOException("lost"));

		await TestPolling.UntilAsync(() => _clock.ArmedTimerCount > 0, TestPolling.DefaultTimeout);

		_clock.Advance(TimeSpan.FromSeconds(2));
		await TestPolling.UntilAsync(() => failure is not null, TestPolling.DefaultTimeout);

		Assert.AreEqual(FileWatcherStartOutcome.Failed, failure!.RestartOutcome);
		Assert.IsNull(factory.GetActiveWatcher(_tree.Root));
	}

	[TestMethod]
	public async Task AWatcherThatFailsWhileStarting_IsDroppedWithoutARestartAndALaterStartTriesAgain()
	{
		RecordingFileWatcherFactory factory = new();
		_ = factory.Enqueue(_tree.Root, StubFileWatcher.FailingAtStart(factory.Fail));

		using FileTreeSource source = CreateWatchedSource(factory);
		int failures = 0;

		source.FileWatchFailed += (_, _) => failures++;

		Assert.AreEqual(FileWatcherStartOutcome.Failed, source.StartWatching());

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.HasCount(1, factory.CreationsFor(_tree.Root));
		Assert.AreEqual(0, _clock.ArmedTimerCount);
		Assert.AreEqual(0, failures);
		Assert.AreEqual(FileWatcherStartOutcome.Started, source.StartWatching());
		Assert.HasCount(2, factory.CreationsFor(_tree.Root));
	}

	[TestMethod]
	public async Task AWatcherThatFailsAfterItActivatedButBeforeItsStartReturned_IsReplacedLikeOneThatFailsWhileRunning()
	{
		RecordingFileWatcherFactory factory = new();
		StubFileWatcher stub = new();

		stub.OnStart = () => factory.Fail(stub, new IOException("lost during the start"));
		_ = factory.Enqueue(_tree.Root, stub);

		using FileTreeSource source = CreateWatchedSource(factory);
		FileWatchFailedEventArgs? failure = null;

		source.FileWatchFailed += (_, e) => failure = e;

		Assert.AreEqual(FileWatcherStartOutcome.Started, source.StartWatching());

		await TestPolling.UntilAsync(() => _clock.ArmedTimerCount > 0, TestPolling.DefaultTimeout);

		_clock.Advance(TimeSpan.FromSeconds(2));
		await TestPolling.UntilAsync(() => failure is not null, TestPolling.DefaultTimeout);

		Assert.AreEqual("lost during the start", failure!.Error.Message);
		Assert.HasCount(2, factory.CreationsFor(_tree.Root));
		Assert.IsTrue(stub.IsDisposed);
	}

	[TestMethod]
	public async Task ADisposedSource_DoesNotRestartTheWatcherThatFailedBeforeItsDisposal()
	{
		RecordingFileWatcherFactory factory = new();
		FileTreeSource source = CreateWatchedSource(factory);
		int failures = 0;

		source.FileWatchFailed += (_, _) => failures++;
		_ = source.StartWatching();

		factory.Fail(factory.GetActiveWatcher(_tree.Root)!, new IOException("lost"));
		await TestPolling.UntilAsync(() => _clock.ArmedTimerCount > 0, TestPolling.DefaultTimeout);

		source.Dispose();
		_clock.Advance(TimeSpan.FromSeconds(2));
		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.HasCount(1, factory.CreationsFor(_tree.Root));
		Assert.AreEqual(0, failures);
		Assert.AreEqual(FileWatcherStartOutcome.Disposed, source.StartWatching());
	}

	[TestMethod]
	public void StartWatching_OnARealFolder_StartsAWatcherThatDisposeStops()
	{
		using TemporaryFolder directory = new("treesource-");
		using FileTreeSource source = new(directory.Path, LocalFileTreeFileSystem.Instance);

		FileWatcherStartOutcome first = source.StartWatching();
		FileWatcherStartOutcome second = source.StartWatching();

		Assert.AreEqual(FileWatcherStartOutcome.Started, first);
		Assert.AreEqual(FileWatcherStartOutcome.AlreadyRunning, second);
	}

	[TestMethod]
	public async Task HandleBatchAsync_ReloadsTheParentsOfBothPathsOfARename()
	{
		// The stock watcher reports no rename, but a watcher that the host supplies can.
		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });
		List<string> reloaded = [];
		source.ItemsChanged += (_, e) => reloaded.Add(e.Kind == TreeListChangeKind.Reset ? "<root>" : e.Key);

		await source.HandleBatchAsync(
			new FileChangeBatch([new FileChange(_tree.PathOf("b/moved.txt"), FileChangeKind.Renamed, _tree.PathOf("a/moved.txt"))]),
			CancellationToken.None
		);

		Assert.AreSequenceEqual([_tree.PathOf("a"), _tree.PathOf("b")], reloaded, Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
	}
}
