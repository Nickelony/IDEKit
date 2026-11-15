namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreeSourceFilterTests
{
	private static readonly FileNestingPolicy s_nesting = new(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive);

	private static readonly FileTreeSourceOptions s_flat = FileTreeSourceOptions.Default with { CompactFolders = false };

	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileTreeSource CreateSource(FileTreeSourceOptions? options = null) => new(_tree.Root, _tree, options ?? s_flat);

	private static TreeListFilterQuery Substring(string text) => new(text, TreeListFilterMode.Substring);

	private string Relative(string path) => Path.GetRelativePath(_tree.Root, path).Replace('\\', '/');

	[TestMethod]
	public async Task FindMatchesAsync_FindsAFileInAFolderThatWasNeverListed_WithTheFoldersAboveIt()
	{
		_ = _tree.AddFile("a/b/c/target.txt");
		_ = _tree.AddFile("other.txt");

		using FileTreeSource source = CreateSource();

		IReadOnlyList<TreeListFilterMatch<string>> matches = await source.FindMatchesAsync(Substring("target"), CancellationToken.None);

		TreeListFilterMatch<string> match = matches.Single();

		Assert.AreEqual(_tree.PathOf("a/b/c/target.txt"), match.Key);
		CollectionAssert.AreEqual(new[] { _tree.PathOf("a"), _tree.PathOf("a/b"), _tree.PathOf("a/b/c") }, match.AncestorKeys.ToArray());
	}

	[TestMethod]
	public async Task FindMatchesAsync_OfATopLevelFile_HasNoAncestors()
	{
		_ = _tree.AddFile("target.txt");

		using FileTreeSource source = CreateSource();

		Assert.IsEmpty((await source.FindMatchesAsync(Substring("target"), CancellationToken.None)).Single().AncestorKeys);
	}

	[TestMethod]
	public async Task FindMatchesAsync_WithTheRootShown_BeginsTheAncestorsWithTheRoot()
	{
		_ = _tree.AddFile("a/target.txt");

		using FileTreeSource source = CreateSource(s_flat with { ShowRoot = true });

		CollectionAssert.AreEqual(
			new[] { source.RootFolderPath, _tree.PathOf("a") },
			(await source.FindMatchesAsync(Substring("target"), CancellationToken.None)).Single().AncestorKeys.ToArray()
		);
	}

	[TestMethod]
	public async Task FindMatchesAsync_LeavesOutWhatThePathFilterExcludes()
	{
		_ = _tree.AddFile(".git/target.txt");
		_ = _tree.AddFile("src/target.txt");

		using FileTreeSource source = CreateSource(s_flat with { PathFilter = new PathGlobFilter([".*"], LocalPathComparisonPolicy.CaseInsensitive) });

		CollectionAssert.AreEqual(
			new[] { "src/target.txt" },
			(await source.FindMatchesAsync(Substring("target"), CancellationToken.None)).Select(match => Relative(match.Key)).ToArray()
		);
	}

	[TestMethod]
	public async Task FindMatchesAsync_StopsAtTheLimitOfTheOptions_AndKeepsTheNamesThatStartWithTheText()
	{
		_ = _tree.AddFile("a-x.txt");
		_ = _tree.AddFile("x1.txt");
		_ = _tree.AddFile("x2.txt");

		using FileTreeSource source = CreateSource(s_flat with { MaxFilterMatches = 2 });

		CollectionAssert.AreEqual(
			new[] { "x1.txt", "x2.txt" },
			(await source.FindMatchesAsync(Substring("x"), CancellationToken.None)).Select(match => Relative(match.Key)).ToArray()
		);
	}

	[TestMethod]
	public void MaxFilterMatches_MustBePositive()
	{
		_ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => s_flat with { MaxFilterMatches = 0 });
		Assert.AreEqual(500, FileTreeSourceOptions.Default.MaxFilterMatches);
	}

	[TestMethod]
	public async Task FindMatchesAsync_ReadsTheDiskOnceForTheIndex_AndNotAgainForALaterSearch()
	{
		_ = _tree.AddFile("a/b/one.txt");
		_ = _tree.AddFile("c/two.txt");

		using FileTreeSource source = CreateSource();

		_ = await source.FindMatchesAsync(Substring("one"), CancellationToken.None);

		int reads = _tree.ReadCount;

		_ = await source.FindMatchesAsync(Substring("two"), CancellationToken.None);

		Assert.AreEqual(reads, _tree.ReadCount);
	}

	[TestMethod]
	public async Task FindMatchesAsync_ReadsNoDiskBeforeTheFirstSearch()
	{
		_ = _tree.AddFile("a/one.txt");

		using FileTreeSource source = CreateSource();

		_ = source.GetRoots();

		int reads = _tree.ReadCount;

		source.NotifyFoldersChanged([_tree.PathOf("a")], [], []);

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(reads, _tree.ReadCount);
	}

	[TestMethod]
	public async Task FindMatchesAsync_FindsWhatAnOperationOfTheTreeCreated()
	{
		_ = _tree.AddFolder("src");

		using FileTreeSource source = CreateSource();

		_ = await source.FindMatchesAsync(Substring("anything"), CancellationToken.None);

		_ = _tree.AddFile("src/fresh.txt");

		source.NotifyFoldersChanged([_tree.PathOf("src")], [_tree.PathOf("src/fresh.txt")], []);

		Assert.HasCount(1, await source.FindMatchesAsync(Substring("fresh"), CancellationToken.None));
	}

	[TestMethod]
	public async Task FindMatchesAsync_ForgetsWhatAnOperationOfTheTreeDeleted()
	{
		string file = _tree.AddFile("src/old.txt");

		using FileTreeSource source = CreateSource();

		Assert.HasCount(1, await source.FindMatchesAsync(Substring("old"), CancellationToken.None));

		_tree.Delete(file, onlyIfEmpty: false);

		source.NotifyFoldersChanged([_tree.PathOf("src")], [], [file]);

		Assert.IsEmpty(await source.FindMatchesAsync(Substring("old"), CancellationToken.None));
	}

	[TestMethod]
	public async Task FindMatchesAsync_FindsWhatTheWatcherReported()
	{
		_ = _tree.AddFolder("src");

		using FileTreeSource source = CreateSource();

		_ = await source.FindMatchesAsync(Substring("anything"), CancellationToken.None);

		string file = _tree.AddFile("src/outside.txt");

		await source.HandleBatchAsync(new FileChangeBatch([new FileChange(file, FileChangeKind.Created)]), CancellationToken.None);

		Assert.HasCount(1, await source.FindMatchesAsync(Substring("outside"), CancellationToken.None));
	}

	[TestMethod]
	public async Task Refresh_OfTheWholeTree_ReadsTheFoldersAgainForTheNextSearch()
	{
		_ = _tree.AddFile("src/one.txt");

		using FileTreeSource source = CreateSource();

		_ = await source.FindMatchesAsync(Substring("one"), CancellationToken.None);

		_ = _tree.AddFile("src/two.txt");

		source.Refresh();

		Assert.HasCount(1, await source.FindMatchesAsync(Substring("two"), CancellationToken.None));
	}

	[TestMethod]
	public async Task FindMatchesAsync_OfAFileThatNestsUnderAnother_EndsTheAncestorsWithTheParentFile()
	{
		_ = _tree.AddFile("pages/Counter.razor");
		_ = _tree.AddFile("pages/Counter.razor.cs");

		using FileTreeSource source = CreateSource(s_flat with { Nesting = s_nesting });

		TreeListFilterMatch<string> match = (await source.FindMatchesAsync(Substring("razor.cs"), CancellationToken.None)).Single();

		CollectionAssert.AreEqual(new[] { _tree.PathOf("pages"), _tree.PathOf("pages/Counter.razor") }, match.AncestorKeys.ToArray());
	}

	[TestMethod]
	public async Task FindMatchesAsync_CanBeCanceled()
	{
		_ = _tree.AddFile("a.txt");

		using FileTreeSource source = CreateSource();
		using CancellationTokenSource canceled = new();

		await canceled.CancelAsync();

		_ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await source.FindMatchesAsync(Substring("a"), canceled.Token));
	}

	[TestMethod]
	public async Task FindMatchesAsync_AfterDispose_Throws()
	{
		FileTreeSource source = CreateSource();

		source.Dispose();

		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.FindMatchesAsync(Substring("a"), CancellationToken.None));
	}

	[TestMethod]
	public async Task FindMatchesAsync_OfNull_Throws()
	{
		using FileTreeSource source = CreateSource();
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await source.FindMatchesAsync(null!, CancellationToken.None));
	}

	[TestMethod]
	public async Task TheFilter_ShowsAFileInAFolderThatWasNeverOpened_AndClearingItShowsTheTreeAsBefore()
	{
		using FileTreeTestHost host = new();

		_ = host.Tree.AddFile("a/b/deep.txt");
		_ = host.Tree.AddFile("a/b/other.txt");
		_ = host.Tree.AddFile("c/skip.txt");
		_ = host.Tree.AddFile("top.txt");

		host.Source.Refresh();

		await host.WaitForRowsAsync("a", "c", "top.txt");

		host.Controller.SetFilterText("deep");

		await host.WaitForRowsAsync("a", "b", "deep.txt");

		host.Controller.ClearFilter();

		await host.WaitForRowsAsync("a", "c", "top.txt");

		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public async Task TheFilter_ShowsEveryMatchOfTheWholeFolder_NotOnlyTheOpenFolders()
	{
		using FileTreeTestHost host = new();

		_ = host.Tree.AddFile("a/note.md");
		_ = host.Tree.AddFile("b/inner/note.txt");
		_ = host.Tree.AddFile("note.cs");
		_ = host.Tree.AddFile("zzz.txt");

		host.Source.Refresh();

		await host.WaitForRowsAsync("a", "b", "note.cs", "zzz.txt");
		await host.Controller.ExpandAsync(host.Tree.PathOf("a"));
		await host.WaitForRowsAsync("a", "note.md", "b", "note.cs", "zzz.txt");

		host.Controller.SetFilterText("note");

		await host.WaitForRowsAsync("a", "note.md", "b", "inner", "note.txt", "note.cs");

		host.Controller.SetFilterText("note.t");

		await host.WaitForRowsAsync("b", "inner", "note.txt");
	}

	[TestMethod]
	public async Task TheFilter_FindsAFileThatNestsUnderAnotherThroughItsParentRow()
	{
		using FileTreeTestHost host = new(s_flat with { Nesting = s_nesting }, nesting: s_nesting);

		_ = host.Tree.AddFile("pages/Counter.razor");
		_ = host.Tree.AddFile("pages/Counter.razor.cs");

		host.Source.Refresh();

		await host.WaitForRowsAsync("pages");

		host.Controller.SetFilterText("razor.cs");

		await host.WaitForRowsAsync("pages", "Counter.razor", "Counter.razor.cs");
	}

	[TestMethod]
	public async Task TheFilter_FindsAFileThatTheTreeCreatedAfterTheFirstSearch()
	{
		using FileTreeTestHost host = new();

		_ = host.Tree.AddFolder("src");

		host.Source.Refresh();

		await host.WaitForRowsAsync("src");

		host.Controller.SetFilterText("zzz");

		await TestPolling.UntilAsync(() => host.Tree.ReadCount > 0, TestPolling.DefaultTimeout);

		FileOperationResult result = await host.Service.CreateAsync(parentFolder: host.Tree.Root, rawInput: "src/deep/fresh.txt", isFolder: false, cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);

		host.Controller.SetFilterText("fresh");

		await host.WaitForRowsAsync("src", "deep", "fresh.txt");
	}
}
