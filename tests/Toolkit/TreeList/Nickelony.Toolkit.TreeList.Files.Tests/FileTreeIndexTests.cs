namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreeIndexTests
{
	private static readonly FileNestingPolicy s_nesting = new(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive);

	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private List<FileTreeEntry>? Read(string folder)
	{
		try
		{
			return
			[
				.. _tree.ReadDirectory(folder).OrderBy(entry => !entry.IsDirectory).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase),
			];
		}
		catch (DirectoryNotFoundException)
		{
			return null;
		}
	}

	private async Task<FileTreeIndex> CreateAsync(FileNestingPolicy? nesting = null, Func<string, List<FileTreeEntry>?>? read = null)
	{
		FileTreeIndex index = new(
			rootFolderPath: _tree.Root,
			readDirectory: read ?? Read,
			pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
			nesting,
			cancellationToken: CancellationToken.None
		);

		await index.Ready;

		return index;
	}

	private string[] Find(FileTreeIndex index, string text, int limit = 100, TreeListFilterMode mode = TreeListFilterMode.Substring)
	{
		return
		[
			.. index
				.Find(new TreeListFilterQuery(text, mode), limit, CancellationToken.None)
				.Select(match => Path.GetRelativePath(_tree.Root, match.Path).Replace('\\', '/')),
		];
	}

	[TestMethod]
	public async Task Find_InTheFuzzyMode_FindsTheNamesWhoseCharactersAppearInOrder()
	{
		_ = _tree.AddFile("src/FileTreeSource.cs");
		_ = _tree.AddFile("src/FileTreeIndex.cs");
		_ = _tree.AddFile("docs/readme.md");

		using FileTreeIndex index = await CreateAsync();

		Assert.AreSequenceEqual(["src/FileTreeSource.cs"], Find(index, "ftsrc", mode: TreeListFilterMode.Fuzzy));
		Assert.IsEmpty(Find(index, "ftsrc"));
	}

	[TestMethod]
	public async Task Find_InTheFuzzyMode_ReturnsTheBestScoreFirstAndTheTreeOrderForEqualScores()
	{
		_ = _tree.AddFile("a-format.txt");
		_ = _tree.AddFile("format.txt");
		_ = _tree.AddFile("z/format.txt");

		using FileTreeIndex index = await CreateAsync();

		Assert.AreSequenceEqual(["z/format.txt", "format.txt", "a-format.txt"], Find(index, text: "format", mode: TreeListFilterMode.Fuzzy));
		Assert.AreSequenceEqual(["z/format.txt", "format.txt"], Find(index, text: "format", limit: 2, mode: TreeListFilterMode.Fuzzy));
	}

	[TestMethod]
	public async Task Find_FindsANameInEveryFolderBelowTheRoot()
	{
		_ = _tree.AddFile("a/b/c/target.txt");
		_ = _tree.AddFile("x/target.md");
		_ = _tree.AddFile("other.txt");

		using FileTreeIndex index = await CreateAsync();

		Assert.AreSequenceEqual(["a/b/c/target.txt", "x/target.md"], Find(index, "target"));
	}

	[TestMethod]
	public async Task Find_IgnoresCase_AndFindsFoldersToo()
	{
		_ = _tree.AddFile("Docs/Readme.MD");

		using FileTreeIndex index = await CreateAsync();

		Assert.AreSequenceEqual(["Docs", "Docs/Readme.MD"], Find(index, "D"));
		Assert.AreSequenceEqual(["Docs/Readme.MD"], Find(index, "readme"));
	}

	[TestMethod]
	public async Task Find_PutsTheNamesThatStartWithTheTextFirst_EachKindInTheOrderOfTheTree()
	{
		_ = _tree.AddFile("a/xtest.txt");
		_ = _tree.AddFile("b/test.txt");
		_ = _tree.AddFile("test2.txt");
		_ = _tree.AddFile("zz-test.txt");

		using FileTreeIndex index = await CreateAsync();

		Assert.AreSequenceEqual(["b/test.txt", "test2.txt", "a/xtest.txt", "zz-test.txt"], Find(index, "test"));
	}

	[TestMethod]
	public async Task Find_FollowsTheOrderOfTheTree_FoldersBeforeFilesAndAFolderBeforeItsFiles()
	{
		_ = _tree.AddFile("m.txt");
		_ = _tree.AddFile("sub/m.txt");
		_ = _tree.AddFile("sub/deeper/m.txt");
		_ = _tree.AddFile("a-m.txt");

		using FileTreeIndex index = await CreateAsync();

		Assert.AreSequenceEqual(["sub/deeper/m.txt", "sub/m.txt", "m.txt", "a-m.txt"], Find(index, "m.txt"));
	}

	[TestMethod]
	public async Task Find_StopsAtTheLimit_AndKeepsTheNamesThatStartWithTheText()
	{
		_ = _tree.AddFile("a-x.txt");
		_ = _tree.AddFile("b-x.txt");
		_ = _tree.AddFile("x1.txt");
		_ = _tree.AddFile("x2.txt");
		_ = _tree.AddFile("x3.txt");

		using FileTreeIndex index = await CreateAsync();

		Assert.AreSequenceEqual(["x1.txt", "x2.txt"], Find(index, "x", limit: 2));
		Assert.AreSequenceEqual(["x1.txt", "x2.txt", "x3.txt", "a-x.txt"], Find(index, "x", limit: 4));
	}

	[TestMethod]
	public async Task Find_OfATextThatNoNameHolds_IsEmpty()
	{
		_ = _tree.AddFile("a.txt");

		using FileTreeIndex index = await CreateAsync();

		Assert.IsEmpty(Find(index, "zzz"));
	}

	[TestMethod]
	public async Task Find_OfAFileThatNestsUnderAnother_NamesItsParent()
	{
		_ = _tree.AddFile("pages/Counter.razor");
		_ = _tree.AddFile("pages/Counter.razor.cs");

		using FileTreeIndex index = await CreateAsync(s_nesting);

		FileTreeIndexMatch nested = index
			.Find(new TreeListFilterQuery("razor.cs", TreeListFilterMode.Substring), 10, CancellationToken.None)
			.Single();

		FileTreeIndexMatch parent = index.Find(new TreeListFilterQuery("Counter.razor", TreeListFilterMode.Substring), 10, CancellationToken.None)[0];

		Assert.AreEqual(_tree.PathOf("pages/Counter.razor"), nested.NestingParentPath);
		Assert.IsNull(parent.NestingParentPath);
	}

	[TestMethod]
	public async Task Find_WithoutANestingPolicy_NamesNoParent()
	{
		_ = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		using FileTreeIndex index = await CreateAsync();

		Assert.IsTrue(
			index
				.Find(new TreeListFilterQuery("razor", TreeListFilterMode.Substring), 10, CancellationToken.None)
				.All(match => match.NestingParentPath is null)
		);
	}

	[TestMethod]
	public async Task Find_CanBeCanceled()
	{
		_ = _tree.AddFile("a.txt");

		using FileTreeIndex index = await CreateAsync();
		using CancellationTokenSource canceled = new();

		await canceled.CancelAsync();

		_ = Assert.ThrowsExactly<OperationCanceledException>(() =>
			index.Find(new TreeListFilterQuery("a", TreeListFilterMode.Substring), 10, canceled.Token)
		);
	}

	[TestMethod]
	public async Task TheIndexOfAMissingRoot_FindsNothing()
	{
		FakeWritableFileTree empty = new(TestPaths.SecondaryRoot, ignoreCase: true);

		FileTreeIndex index = new(
			rootFolderPath: empty.Root,
			readDirectory: folder => folder == empty.Root ? null : [],
			pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
			nesting: null,
			cancellationToken: CancellationToken.None
		);

		await index.Ready;

		Assert.IsEmpty(index.Find(new TreeListFilterQuery("a", TreeListFilterMode.Substring), 10, CancellationToken.None));

		index.Dispose();
	}

	[TestMethod]
	public async Task Refresh_AddsAFileThatAppeared_AndForgetsOneThatWentAway()
	{
		string old = _tree.AddFile("src/old.txt");

		using FileTreeIndex index = await CreateAsync();

		_ = _tree.AddFile("src/new.txt");
		_tree.Delete(old, onlyIfEmpty: false);

		index.Refresh(_tree.PathOf("src"));

		Assert.AreSequenceEqual(["src/new.txt"], Find(index, ".txt"));
	}

	[TestMethod]
	public async Task Refresh_ReadsANewFolderWithItsContent()
	{
		_ = _tree.AddFolder("src");

		using FileTreeIndex index = await CreateAsync();

		_ = _tree.AddFile("src/fresh/deep/file.txt");

		index.Refresh(_tree.PathOf("src"));

		Assert.AreSequenceEqual(["src/fresh/deep/file.txt"], Find(index, "file"));
	}

	[TestMethod]
	public async Task Refresh_ForgetsAFolderThatWentAwayWithItsContent()
	{
		_ = _tree.AddFile("src/gone/inner/file.txt");
		_ = _tree.AddFile("src/stay/file.txt");

		using FileTreeIndex index = await CreateAsync();

		_tree.Delete(_tree.PathOf("src/gone"), onlyIfEmpty: false);

		index.Refresh(_tree.PathOf("src"));

		Assert.AreSequenceEqual(["src/stay/file.txt"], Find(index, "file"));
	}

	[TestMethod]
	public async Task Refresh_OfAFolderThatWentAway_ForgetsItAndItsContent()
	{
		_ = _tree.AddFile("src/gone/file.txt");

		using FileTreeIndex index = await CreateAsync();

		_tree.Delete(_tree.PathOf("src/gone"), onlyIfEmpty: false);

		index.Refresh(_tree.PathOf("src/gone"));

		Assert.IsEmpty(Find(index, "file"));
	}

	[TestMethod]
	public async Task Refresh_OfAFolderThatTheIndexDoesNotKnow_ReadsNothing_BecauseItsParentBringsItIn()
	{
		using FileTreeIndex index = await CreateAsync();

		_ = _tree.AddFile("unknown/file.txt");

		int reads = _tree.ReadCount;

		index.Refresh(_tree.PathOf("unknown"));

		Assert.AreEqual(reads, _tree.ReadCount);
		Assert.IsEmpty(Find(index, "file"));

		index.Refresh(_tree.Root);

		Assert.AreSequenceEqual(["unknown/file.txt"], Find(index, "file"));
	}

	[TestMethod]
	public async Task Refresh_ThatArrivesWhileTheIndexReads_IsAppliedWhenTheReadEnds()
	{
		_ = _tree.AddFile("old.txt");

		using ManualResetEventSlim read = new();
		using ManualResetEventSlim release = new();

		List<FileTreeEntry>? ReadAndWait(string folder)
		{
			List<FileTreeEntry>? entries = Read(folder);

			read.Set();
			_ = release.Wait(TestPolling.DefaultTimeout);

			return entries;
		}

		FileTreeIndex index = new(
			rootFolderPath: _tree.Root,
			readDirectory: ReadAndWait,
			pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
			nesting: null,
			cancellationToken: CancellationToken.None
		);

		Assert.IsTrue(read.Wait(TestPolling.DefaultTimeout));

		_ = _tree.AddFile("late.txt");

		index.Refresh(_tree.Root);
		release.Set();

		await index.Ready;

		Assert.AreSequenceEqual(["late.txt", "old.txt"], Find(index, ".txt"));

		index.Dispose();
	}

	[TestMethod]
	public async Task TheFirstRead_StopsWhenItsTokenIsCanceled()
	{
		using CancellationTokenSource canceled = new();

		await canceled.CancelAsync();

		FileTreeIndex index = new(
			rootFolderPath: _tree.Root,
			readDirectory: Read,
			pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
			nesting: null,
			cancellationToken: canceled.Token
		);

		_ = await Assert.ThrowsAsync<OperationCanceledException>(() => index.Ready);

		index.Dispose();
	}

	[TestMethod]
	public async Task Refresh_AfterDispose_DoesNotThrow()
	{
		_ = _tree.AddFile("src/a.txt");

		FileTreeIndex index = await CreateAsync();

		index.Dispose();

		_ = _tree.AddFile("src/fresh/b.txt");

		index.Refresh(_tree.PathOf("src"));
	}
}
