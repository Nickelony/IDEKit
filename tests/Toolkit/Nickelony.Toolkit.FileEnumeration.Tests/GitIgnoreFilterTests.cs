using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>
/// Covers the pattern format of the <c>.gitignore</c> files that the filter reads, and how a deeper file overrides a shallower one.
/// </summary>
[TestClass]
public sealed class GitIgnoreFilterTests
{
	private static readonly string s_root = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "git-ignore-root"));

	private static FakeFileTree TreeOf(string rootPatterns, params string[] files)
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", rootPatterns);

		foreach (string file in files)
			tree.AddFile(file);

		return tree;
	}

	private static GitIgnoreFilter FilterOf(FakeFileTree tree, bool ignoresCase = false) =>
		new(tree.Root, tree, new(ignoresCase));

	private static bool FileIsExcluded(string patterns, string file, bool ignoresCase = false)
	{
		FakeFileTree tree = TreeOf(patterns, file);
		return FilterOf(tree, ignoresCase).Excludes(tree.PathOf(file), isDirectory: false);
	}

	[TestMethod]
	[DataRow("*.log", "debug.log", true)]
	[DataRow("*.log", "src/deep/debug.log", true)]
	[DataRow("*.log", "debug.txt", false)]
	[DataRow("debug.log", "src/debug.log", true)]
	[DataRow("/debug.log", "debug.log", true)]
	[DataRow("/debug.log", "src/debug.log", false)]
	[DataRow("src/debug.log", "src/debug.log", true)]
	[DataRow("src/debug.log", "other/src/debug.log", false)]
	[DataRow("d?bug.log", "debug.log", true)]
	[DataRow("d?bug.log", "dbug.log", false)]
	[DataRow("[ab]*.txt", "alpha.txt", true)]
	[DataRow("[ab]*.txt", "gamma.txt", false)]
	[DataRow("[!ab]*.txt", "gamma.txt", true)]
	[DataRow("[a-c]x.txt", "bx.txt", true)]
	[DataRow("[a-c]x.txt", "dx.txt", false)]
	[DataRow("**/generated.cs", "generated.cs", true)]
	[DataRow("**/generated.cs", "a/b/generated.cs", true)]
	[DataRow("a/**/z.txt", "a/z.txt", true)]
	[DataRow("a/**/z.txt", "a/b/c/z.txt", true)]
	[DataRow("a/**/z.txt", "b/z.txt", false)]
	[DataRow("out/**", "out/a.txt", true)]
	[DataRow("out/**", "out/deep/a.txt", true)]
	[DataRow("\\#notes", "#notes", true)]
	[DataRow("#comment", "#comment", false)]
	[DataRow("\\!bang", "!bang", true)]
	[DataRow("trailing   ", "trailing", true)]
	public void Excludes_AFileAgainstAPattern_FollowsTheFormatOfGit(string pattern, string file, bool expected) =>
		Assert.AreEqual(expected, FileIsExcluded(pattern, file));

	[TestMethod]
	public void Excludes_BlankLinesAndCommentsAndWindowsLineEndings_AreSkipped()
	{
		FakeFileTree tree = TreeOf("\r\n# a comment\r\n\r\n*.log\r\n", "a.log", "a.txt");
		GitIgnoreFilter filter = FilterOf(tree);

		Assert.IsTrue(filter.Excludes(tree.PathOf("a.log"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("a.txt"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_ADirectoryPattern_MatchesFoldersOnly()
	{
		FakeFileTree tree = TreeOf("build/", "build/out.dll", "src/build");
		GitIgnoreFilter filter = FilterOf(tree);

		Assert.IsTrue(filter.Excludes(tree.PathOf("build"), isDirectory: true));
		Assert.IsTrue(filter.Excludes(tree.PathOf("build/out.dll"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("src/build"), isDirectory: false));
		Assert.IsTrue(filter.Excludes(tree.PathOf("src/build"), isDirectory: true));
	}

	[TestMethod]
	public void Excludes_ANegatedPattern_IncludesWhatAnEarlierPatternExcluded()
	{
		FakeFileTree tree = TreeOf("*.log\n!keep.log\n", "a.log", "keep.log", "sub/keep.log");
		GitIgnoreFilter filter = FilterOf(tree);

		Assert.IsTrue(filter.Excludes(tree.PathOf("a.log"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("keep.log"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("sub/keep.log"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_ANegatedPatternBeforeTheExcludingOne_LosesToIt()
	{
		FakeFileTree tree = TreeOf("!keep.log\n*.log\n", "keep.log");
		Assert.IsTrue(FilterOf(tree).Excludes(tree.PathOf("keep.log"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_AFileBelowAnExcludedFolder_StaysExcludedWhateverAPatternIncludes()
	{
		FakeFileTree tree = TreeOf("build/\n!build/keep.txt\n", "build/keep.txt");
		Assert.IsTrue(FilterOf(tree).Excludes(tree.PathOf("build/keep.txt"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_ANestedFile_AppliesBelowItsFolderAndOverridesTheRoot()
	{
		FakeFileTree tree = TreeOf("*.log\n/data.txt\n", "a.log", "pkg/a.log", "pkg/b.tmp", "pkg/data.txt", "data.txt");

		tree.AddFile("pkg/.gitignore", "!a.log\n*.tmp\n/data.txt\n");

		GitIgnoreFilter filter = FilterOf(tree);

		Assert.IsTrue(filter.Excludes(tree.PathOf("a.log"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("pkg/a.log"), isDirectory: false));
		Assert.IsTrue(filter.Excludes(tree.PathOf("pkg/b.tmp"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("b.tmp"), isDirectory: false));
		Assert.IsTrue(filter.Excludes(tree.PathOf("data.txt"), isDirectory: false));
		Assert.IsTrue(filter.Excludes(tree.PathOf("pkg/data.txt"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_AnAnchoredPatternOfANestedFile_IsRelativeToItsFolder()
	{
		FakeFileTree tree = TreeOf("", "pkg/gen/a.cs", "gen/a.cs");

		tree.AddFile("pkg/.gitignore", "/gen\n");

		GitIgnoreFilter filter = FilterOf(tree);

		Assert.IsTrue(filter.Excludes(tree.PathOf("pkg/gen/a.cs"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("gen/a.cs"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_CasingFollowsThePathComparison()
	{
		Assert.IsTrue(FileIsExcluded("*.LOG", "debug.log", ignoresCase: true));
		Assert.IsFalse(FileIsExcluded("*.LOG", "debug.log", ignoresCase: false));
		Assert.IsTrue(FileIsExcluded("[A-C]x.txt", "bx.txt", ignoresCase: true));
	}

	[TestMethod]
	public void Excludes_TheGitFolderAndWhatIsBelowIt_IsExcludedWithoutAPatternAndNoPatternIncludesIt()
	{
		FakeFileTree tree = TreeOf("!.git\n!.git/**\n", ".git/HEAD", ".git/objects/ab/cdef", "sub/.git/config", "src/a.cs");
		GitIgnoreFilter filter = FilterOf(tree);

		Assert.IsTrue(filter.Excludes(tree.PathOf(".git"), isDirectory: true));
		Assert.IsTrue(filter.Excludes(tree.PathOf(".git/HEAD"), isDirectory: false));
		Assert.IsTrue(filter.Excludes(tree.PathOf(".git/objects/ab/cdef"), isDirectory: false));
		Assert.IsTrue(filter.Excludes(tree.PathOf("sub/.git"), isDirectory: true));
		Assert.IsTrue(filter.Excludes(tree.PathOf("sub/.git/config"), isDirectory: false));
		Assert.IsFalse(filter.Excludes(tree.PathOf("src/a.cs"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_AGitFileOfASubmoduleOrWorktree_IsExcluded()
	{
		FakeFileTree tree = TreeOf("", "module/.git");
		Assert.IsTrue(FilterOf(tree).Excludes(tree.PathOf("module/.git"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_TheGitFolderWithOtherCasing_FollowsThePathComparison()
	{
		FakeFileTree tree = TreeOf("", ".GIT/HEAD");

		Assert.IsTrue(FilterOf(tree, ignoresCase: true).Excludes(tree.PathOf(".GIT/HEAD"), isDirectory: false));
		Assert.IsFalse(FilterOf(tree, ignoresCase: false).Excludes(tree.PathOf(".GIT/HEAD"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_APosixCharacterClass_IsNotSupportedAndMatchesNoLetter()
	{
		Assert.IsFalse(FileIsExcluded("[[:alpha:]]x.txt", "ax.txt"));
		Assert.IsFalse(FileIsExcluded("[[:alpha:]]x.txt", "bx.txt"));
	}

	[TestMethod]
	public void Excludes_ThePathOfTheRootOrOutsideIt_IsNeverExcluded()
	{
		FakeFileTree tree = TreeOf("*\n");
		GitIgnoreFilter filter = FilterOf(tree);

		Assert.IsFalse(filter.Excludes(tree.Root, isDirectory: true));
		Assert.IsFalse(filter.Excludes(Path.Combine(Path.GetTempPath(), "elsewhere", "a.txt"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_AFolderWithoutAGitIgnoreFile_AddsNoPatterns()
	{
		FakeFileTree tree = new(s_root);

		tree.AddFile("a/b/c.txt");

		Assert.IsFalse(FilterOf(tree).Excludes(tree.PathOf("a/b/c.txt"), isDirectory: false));
	}

	[TestMethod]
	public void Excludes_AskedAgain_ReadsEachGitIgnoreOnce()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", "*.log");
		tree.AddFile("a/b.log");
		tree.AddFile("a/c.log");

		GitIgnoreFilter filter = FilterOf(tree);

		filter.Excludes(tree.PathOf("a/b.log"), isDirectory: false);
		filter.Excludes(tree.PathOf("a/c.log"), isDirectory: false);

		Assert.AreEqual(1, tree.TextReads.Count(path => path == tree.PathOf(".gitignore")));
		Assert.AreEqual(1, tree.TextReads.Count(path => path == tree.PathOf("a/.gitignore")));
	}

	[TestMethod]
	public async Task Excludes_CalledFromManyThreadsAtOnce_AnswersEveryPathAndReadsEachGitIgnoreOnce()
	{
		const int folderCount = 40;
		const int threadCount = 16;

		var tree = new FakeFileTree(s_root);
		tree.AddFile(".gitignore", "*.tmp\n");

		var queries = new List<(string Path, bool IsDirectory, bool Expected)>();

		for (int index = 0; index < folderCount; index++)
		{
			string folder = $"pkg{index}";
			string secret = $"secret{index}.txt";
			string neighbour = $"secret{(index + 1) % folderCount}.txt";

			tree.AddFile($"{folder}/.gitignore", $"{secret}\n");

			queries.Add((tree.AddFile($"{folder}/a.txt"), IsDirectory: false, Expected: false));
			queries.Add((tree.AddFile($"{folder}/{secret}"), IsDirectory: false, Expected: true));
			queries.Add((tree.PathOf($"{folder}/nested"), IsDirectory: true, Expected: false));
			queries.Add((tree.AddFile($"{folder}/nested/{secret}"), IsDirectory: false, Expected: true));
			queries.Add((tree.AddFile($"{folder}/nested/{neighbour}"), IsDirectory: false, Expected: false));
			queries.Add((tree.AddFile($"{folder}/nested/scratch.tmp"), IsDirectory: false, Expected: true));
		}

		GitIgnoreFilter filter = FilterOf(tree);
		bool[][] answers = new bool[threadCount][];
		Task[] threads = new Task[threadCount];

		using var start = new ManualResetEventSlim();

		// Each thread begins at another query, so the threads reach the folders that no thread has read yet at the same time.
		void AskEveryQuery(int first)
		{
			start.Wait();

			for (int step = 0; step < queries.Count; step++)
			{
				int index = (first + step) % queries.Count;
				answers[first][index] = filter.Excludes(queries[index].Path, queries[index].IsDirectory);
			}
		}

		for (int thread = 0; thread < threadCount; thread++)
		{
			int first = thread;
			answers[first] = new bool[queries.Count];

			threads[first] = Task.Factory.StartNew(
				action: () => AskEveryQuery(first),
				cancellationToken: CancellationToken.None,
				creationOptions: TaskCreationOptions.LongRunning,
				scheduler: TaskScheduler.Default
			);
		}

		start.Set();
		await Task.WhenAll(threads);

		var wrongAnswers = new List<string>();

		for (int thread = 0; thread < threadCount; thread++)
		{
			for (int index = 0; index < queries.Count; index++)
			{
				if (answers[thread][index] != queries[index].Expected)
					wrongAnswers.Add($"thread {thread} asked about {queries[index].Path}");
			}
		}

		Assert.IsEmpty(wrongAnswers);

		Dictionary<string, int> reads = tree.TextReads.GroupBy(path => path, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

		Assert.IsEmpty(reads.Where(pair => pair.Value > 1).Select(pair => pair.Key));
		Assert.AreEqual(1, reads.GetValueOrDefault(tree.PathOf(".gitignore")));

		for (int index = 0; index < folderCount; index++)
			Assert.AreEqual(1, reads.GetValueOrDefault(tree.PathOf($"pkg{index}/.gitignore")));
	}

	[TestMethod]
	public void Constructor_NullArguments_Throw()
	{
		var tree = new FakeFileTree(s_root);

		Assert.ThrowsExactly<ArgumentNullException>(() => new GitIgnoreFilter(null!, tree, LocalPathComparisonPolicy.ForCurrentPlatform));
		Assert.ThrowsExactly<ArgumentNullException>(() => new GitIgnoreFilter(s_root, null!, LocalPathComparisonPolicy.ForCurrentPlatform));
		Assert.ThrowsExactly<ArgumentNullException>(() => FilterOf(tree).Excludes(null!, isDirectory: false));
	}
}
