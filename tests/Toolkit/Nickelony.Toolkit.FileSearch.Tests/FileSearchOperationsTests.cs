using System.Text;
using System.Text.RegularExpressions;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileSearch.Tests;

/// <summary>
/// Covers the search of a folder (what it reads, what it leaves out, how it streams and where it stops) and the plan
/// of a replacement (which ranges it names and what it writes).
/// </summary>
[TestClass]
public sealed partial class FileSearchOperationsTests
{
	[TestMethod]
	public async Task StartSearch_ALiteral_ReportsTheLineAndTheCharacterOfEachMatch()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "first\nsecond total\n  total again total\n");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("total"));

		FileSearchFileMatch file = run.Files.Single();

		Assert.AreSequenceEqual(
			[(1, 7, 1, 12), (2, 2, 2, 7), (2, 14, 2, 19)],
			[.. file.Matches.Select(match => (match.Line, match.Character, match.EndLine, match.EndCharacter))]
		);

		Assert.AreSequenceEqual([(13, 5), (21, 5), (33, 5)], [.. file.Matches.Select(match => (match.Offset, match.Length))]);
		Assert.AreEqual(3, run.Summary.Progress.Matches);
		Assert.AreEqual(1, run.Summary.Progress.MatchedFiles);
		Assert.IsFalse(run.Summary.Truncated);
	}

	[TestMethod]
	public async Task StartSearch_APreview_DropsTheWhiteSpaceBeforeTheMatch()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "\t\t  call(total);\n");

		FileSearchMatch match = (await host.SearchAsync(new FileSearchQuery("total"))).Files.Single().Matches.Single();

		Assert.AreEqual("call(total);", match.Preview);
		Assert.AreEqual("total", match.Preview.Substring(match.PreviewMatchStart, match.PreviewMatchLength));
	}

	[TestMethod]
	public async Task StartSearch_ALongLine_CutsThePreviewToAWindowAroundTheMatch()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", new string('x', 500) + "needle" + new string('y', 500));

		FileSearchMatch match = (await host.SearchAsync(new FileSearchQuery("needle"))).Files.Single().Matches.Single();

		Assert.IsLessThanOrEqualTo(200, match.Preview.Length);
		Assert.AreEqual("needle", match.Preview.Substring(match.PreviewMatchStart, match.PreviewMatchLength));
		Assert.AreEqual(500, match.Character);
	}

	[TestMethod]
	public async Task StartSearch_ByDefault_IgnoresCase()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "Total total TOTAL");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("total"));

		Assert.AreEqual(3, run.Summary.Progress.Matches);
	}

	[TestMethod]
	public async Task StartSearch_MatchingCase_LeavesOutTheOtherCases()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "Total total TOTAL");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("total") { MatchCase = true });

		Assert.AreEqual(1, run.Summary.Progress.Matches);
		Assert.AreEqual(6, run.Files.Single().Matches.Single().Character);
	}

	[TestMethod]
	public async Task StartSearch_MatchingWholeWords_LeavesOutAMatchInsideAWord()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "sum summary sum_2 sum");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("sum") { MatchWholeWord = true });

		Assert.AreSequenceEqual([0, 18], [.. run.Files.Single().Matches.Select(match => match.Character)]);
	}

	[TestMethod]
	public async Task StartSearch_ARegularExpression_FindsTheMatchesOfThePattern()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "id1 id22\nid333");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery(@"id\d+") { UseRegex = true });

		Assert.AreSequenceEqual([(0, 0), (0, 4), (1, 0)], [.. run.Files.Single().Matches.Select(match => (match.Line, match.Character))]);
	}

	[TestMethod]
	public async Task StartSearch_ARegularExpressionOverLines_ReportsTheEndOnTheLastLine()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "begin\r\nmiddle\r\nend");

		FileSearchMatch match = (await host.SearchAsync(new FileSearchQuery(@"(?s)begin.*?end") { UseRegex = true })).Files.Single().Matches.Single();

		Assert.AreEqual(0, match.Line);
		Assert.AreEqual(2, match.EndLine);
		Assert.AreEqual(3, match.EndCharacter);
		Assert.AreEqual("begin", match.Preview.Substring(match.PreviewMatchStart, match.PreviewMatchLength));
	}

	[TestMethod]
	public async Task StartSearch_ADollarAnchorOverACrlfFile_FindsEveryLineAndEndsBeforeTheLineBreak()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "foo\r\nbar foo\r\nfoo\r\n");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("foo$") { UseRegex = true });

		Assert.AreSequenceEqual(
			[(0, 0, 0, 3), (1, 4, 1, 7), (2, 0, 2, 3)],
			[.. run.Files.Single().Matches.Select(match => (match.Line, match.Character, match.EndLine, match.EndCharacter))]
		);
	}

	[TestMethod]
	public async Task StartSearch_AMatchOfNoCharacters_IsNotAResult()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "a\nb\n");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("^") { UseRegex = true });

		Assert.IsEmpty(run.Files);
	}

	[TestMethod]
	public async Task StartSearch_CarriageReturnsAndLineFeeds_CountEachLineBreakOnce()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "x\r\ny\rz\nneedle");

		FileSearchMatch match = (await host.SearchAsync(new FileSearchQuery("needle"))).Files.Single().Matches.Single();

		Assert.AreEqual(3, match.Line);
		Assert.AreEqual(0, match.Character);
	}

	[TestMethod]
	public async Task StartSearch_AnOpenDocument_IsSearchedByItsUnsavedTextInPlaceOfTheDisk()
	{
		using var host = new SearchTestHost();

		string open = host.Write("open.txt", "on disk: alpha");
		host.Write("closed.txt", "on disk: alpha");

		var options = new FileSearchOptions { GetUnsavedText = path => path == open ? "typed: alpha\nbeta alpha" : null };

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("alpha"), options);

		FileSearchFileMatch openResult = run.Files.Single(file => file.FilePath == open);
		FileSearchFileMatch closedResult = run.Files.Single(file => file.FilePath != open);

		Assert.IsTrue(openResult.FromUnsavedText);
		Assert.AreSequenceEqual([(0, 7), (1, 5)], [.. openResult.Matches.Select(match => (match.Line, match.Character))]);
		Assert.IsFalse(closedResult.FromUnsavedText);
		Assert.AreEqual(9, closedResult.Matches.Single().Character);
	}

	[TestMethod]
	public async Task StartSearch_AnOpenDocumentWhoseUnsavedTextHasNoMatch_ReportsNoMatchForItsFile()
	{
		using var host = new SearchTestHost();

		host.Write("open.txt", "alpha on disk");

		SearchTestHost.SearchRun run = await host.SearchAsync(
			new FileSearchQuery("alpha"),
			new FileSearchOptions { GetUnsavedText = _ => "typed over it" }
		);

		Assert.IsEmpty(run.Files);
	}

	[TestMethod]
	public async Task StartSearch_AnExcludedFolder_IsNotEntered()
	{
		using var host = new SearchTestHost();

		host.Write("src/a.cs", "needle");
		host.Write("bin/b.cs", "needle");
		host.Write("src/obj/c.cs", "needle");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("needle") { ExcludeGlobs = ["bin", "obj"] });

		Assert.AreSequenceEqual(["src/a.cs"], run.RelativePaths(host.Root));
	}

	[TestMethod]
	public async Task StartSearch_ByDefault_LeavesOutTheGitFolder()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "needle");
		host.Write(".git/config", "needle");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("needle"));

		Assert.AreSequenceEqual(["a.txt"], run.RelativePaths(host.Root));
	}

	[TestMethod]
	public async Task StartSearch_IncludeGlobs_KeepOnlyTheFilesThatMatchThem()
	{
		using var host = new SearchTestHost();

		host.Write("a.cs", "needle");
		host.Write("sub/b.cs", "needle");
		host.Write("sub/c.txt", "needle");
		host.Write("docs/d.md", "needle");

		SearchTestHost.SearchRun byExtension = await host.SearchAsync(new FileSearchQuery("needle") { IncludeGlobs = ["*.cs"] });
		SearchTestHost.SearchRun byFolder = await host.SearchAsync(new FileSearchQuery("needle") { IncludeGlobs = ["docs"] });

		Assert.AreSequenceEqual(["a.cs", "sub/b.cs"], byExtension.RelativePaths(host.Root));
		Assert.AreSequenceEqual(["docs/d.md"], byFolder.RelativePaths(host.Root));
	}

	[TestMethod]
	public async Task StartSearch_AnExcludeGlob_BeatsAnIncludeGlob()
	{
		using var host = new SearchTestHost();

		host.Write("a.cs", "needle");
		host.Write("gen/b.cs", "needle");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("needle") { IncludeGlobs = ["*.cs"], ExcludeGlobs = ["gen"] });

		Assert.AreSequenceEqual(["a.cs"], run.RelativePaths(host.Root));
	}

	[TestMethod]
	public async Task StartSearch_TheGitIgnoreFilesOfTheRoot_LeaveOutTheFilesTheyName()
	{
		using var host = new SearchTestHost();

		host.Write(".gitignore", "*.log\nbuild/\n");
		host.Write("a.txt", "needle");
		host.Write("a.log", "needle");
		host.Write("build/b.txt", "needle");

		SearchTestHost.SearchRun ignoring = await host.SearchAsync(new FileSearchQuery("needle"));
		SearchTestHost.SearchRun reading = await host.SearchAsync(new FileSearchQuery("needle") { HonorGitIgnore = false });

		Assert.AreSequenceEqual(["a.txt"], ignoring.RelativePaths(host.Root));
		Assert.AreSequenceEqual(["a.log", "a.txt", "build/b.txt"], reading.RelativePaths(host.Root));
	}

	[TestMethod]
	public async Task StartSearch_ABinaryFile_IsSkippedAndCounted()
	{
		using var host = new SearchTestHost();

		host.WriteBytes("image.bin", [.. "needle"u8.ToArray(), 0, 1, 2, .. "needle"u8.ToArray()]);
		host.Write("a.txt", "needle");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("needle"));

		Assert.AreSequenceEqual(["a.txt"], run.RelativePaths(host.Root));
		Assert.AreEqual(1, run.Summary.Progress.FilesSkipped);
		Assert.AreEqual(1, run.Summary.Progress.FilesSearched);
	}

	[TestMethod]
	public async Task StartSearch_AUtf16FileWithAByteOrderMark_IsSearchedAsText()
	{
		using var host = new SearchTestHost();

		host.WriteBytes("wide.txt", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("a needle")]);

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("needle"));

		Assert.AreEqual(2, run.Files.Single().Matches.Single().Character);
	}

	[TestMethod]
	public async Task StartSearch_AFileLargerThanTheLimit_IsSkipped()
	{
		using var host = new SearchTestHost();

		host.Write("big.txt", "needle" + new string('x', 100));
		host.Write("small.txt", "needle");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("needle") { MaxFileBytes = 50 });

		Assert.AreSequenceEqual(["small.txt"], run.RelativePaths(host.Root));
		Assert.AreEqual(1, run.Summary.Progress.FilesSkipped);
	}

	[TestMethod]
	public async Task StartSearch_AFileInNoCandidateEncoding_IsSkipped()
	{
		using var host = new SearchTestHost();

		host.WriteBytes("latin.txt", [.. "needle "u8.ToArray(), 0xE9]);

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("needle"));

		Assert.IsEmpty(run.Files);
		Assert.AreEqual(1, run.Summary.Progress.FilesSkipped);
	}

	[TestMethod]
	public async Task StartSearch_MoreMatchesThanTheLimit_StopsAndReportsTruncation()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "x x x x x x");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("x") { MaxMatches = 4 });

		Assert.AreEqual(4, run.Files.Single().Matches.Count);
		Assert.IsTrue(run.Summary.Truncated);
	}

	[TestMethod]
	public async Task StartSearch_ExactlyTheLimit_IsNotTruncated()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "x x x");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("x") { MaxMatches = 3 });

		Assert.AreEqual(3, run.Summary.Progress.Matches);
		Assert.IsFalse(run.Summary.Truncated);
	}

	[TestMethod]
	public async Task StartSearch_MoreFilesThanTheLimit_StopsAndReportsTruncation()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "x");
		host.Write("b.txt", "x");
		host.Write("c.txt", "x");

		SearchTestHost.SearchRun run = await host.SearchAsync(new FileSearchQuery("x") { MaxMatchedFiles = 2 });

		Assert.HasCount(2, run.Files);
		Assert.IsTrue(run.Summary.Truncated);
	}

	[TestMethod]
	public async Task StartSearch_CanceledAfterTheSecondFile_KeepsTheFilesFoundAndEndsWithACancellation()
	{
		using var host = new SearchTestHost();

		for (int index = 0; index < 20; index++)
			host.Write($"f{index:D2}.txt", "needle");

		using var cancellation = new CancellationTokenSource();
		int reads = 0;

		// The search calls the hook once per file on its own thread, and still finishes the file it is on after the cancel.
		var options = new FileSearchOptions
		{
			GetUnsavedText = _ =>
			{
				if (Interlocked.Increment(ref reads) == 2)
					cancellation.Cancel();

				return null;
			},
		};

		FileSearchHandle search = FileSearchOperations.StartSearch(
			rootFolderPath: host.Root,
			query: new FileSearchQuery("needle"),
			options,
			cancellationToken: cancellation.Token
		);

		List<FileSearchFileMatch> files = [];

		await Assert.ThrowsAsync<OperationCanceledException>(async () =>
		{
			await foreach (FileSearchFileMatch file in search.Files)
				files.Add(file);
		});

		await Assert.ThrowsAsync<OperationCanceledException>(() => search.Completion);

		Assert.HasCount(2, files);
		Assert.IsTrue(search.Completion.IsCanceled);
	}

	[TestMethod]
	public async Task StartSearch_ATokenCanceledBeforeTheStart_ReadsNothing()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "needle");

		FileSearchHandle search = FileSearchOperations.StartSearch(
			host.Root,
			new FileSearchQuery("needle"),
			cancellationToken: new CancellationToken(canceled: true)
		);

		List<FileSearchFileMatch> files = [];

		await Assert.ThrowsAsync<OperationCanceledException>(async () =>
		{
			await foreach (FileSearchFileMatch file in search.Files)
				files.Add(file);
		});

		await Assert.ThrowsAsync<OperationCanceledException>(() => search.Completion);

		Assert.IsEmpty(files);
	}

	[TestMethod]
	public async Task StartSearch_Files_ArriveInTheOrderOfTheWalkAndAllBeforeTheEnumerationEnds()
	{
		using var host = new SearchTestHost();

		for (int index = 0; index < 30; index++)
			host.Write($"f{index:D2}.txt", "needle");

		// The search offers each path to the hook in walk order, on its own thread.
		List<string> walked = [];

		var options = new FileSearchOptions
		{
			GetUnsavedText = path =>
			{
				lock (walked)
					walked.Add(path);

				return null;
			},
		};

		FileSearchHandle search = FileSearchOperations.StartSearch(host.Root, new FileSearchQuery("needle"), options);
		List<string> received = [];

		await foreach (FileSearchFileMatch file in search.Files)
			received.Add(file.FilePath);

		FileSearchResult summary = await search.Completion;

		Assert.HasCount(30, received);
		Assert.AreEqual(30, summary.Progress.MatchedFiles);
		Assert.AreSequenceEqual(walked, received);
	}

	[TestMethod]
	public async Task StartSearch_AfterItEnds_ReportsTheTotalsOfTheSummaryAsItsProgress()
	{
		using var host = new SearchTestHost();

		host.Write("a.txt", "needle");
		host.Write("b.txt", "nothing");

		FileSearchHandle search = FileSearchOperations.StartSearch(host.Root, new FileSearchQuery("needle"));
		SearchTestHost.SearchRun run = await SearchTestHost.CollectAsync(search);

		FileSearchProgress totals = search.Progress;

		Assert.AreEqual(run.Summary.Progress, totals);
		Assert.AreEqual(2, run.Summary.Progress.FilesSearched);
	}

	[TestMethod]
	public async Task StartSearch_AFileThatTimesOut_IsCountedAsTimedOutAndNotAsSkipped()
	{
		using var host = new SearchTestHost();

		host.Write("slow.txt", new string('a', 64) + "!");
		host.Write("fast.txt", "ab");

		var query = new FileSearchQuery("(a+)+b") { UseRegex = true };
		var regex = new Regex(query.Text, RegexOptions.None, TimeSpan.FromMilliseconds(50));

		FileSearchHandle search = FileSearchOperations.StartSearch(
			rootFolderPath: LocalPath.Normalize(host.Root),
			query,
			regex,
			options: FileSearchOptions.Default,
			cancellationToken: CancellationToken.None
		);

		SearchTestHost.SearchRun run = await SearchTestHost.CollectAsync(search);

		Assert.AreSequenceEqual(["fast.txt"], run.RelativePaths(host.Root));
		Assert.AreEqual(1, run.Summary.Progress.FilesTimedOut);
		Assert.AreEqual(0, run.Summary.Progress.FilesSkipped);
		Assert.AreEqual(1, run.Summary.Progress.FilesSearched);
	}

	[TestMethod]
	public void StartSearch_AnUnusableQuery_ThrowsBeforeItStarts()
	{
		using var host = new SearchTestHost();

		Assert.Throws<ArgumentException>(() => FileSearchOperations.StartSearch(host.Root, new FileSearchQuery(string.Empty)));
		Assert.Throws<ArgumentException>(() => FileSearchOperations.StartSearch(host.Root, new FileSearchQuery("(") { UseRegex = true }));
		Assert.Throws<ArgumentException>(() => FileSearchOperations.StartSearch("relative", new FileSearchQuery("x")));
	}

	[TestMethod]
	public void StartSearch_ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => FileSearchOperations.StartSearch(null!, new FileSearchQuery("x")));
		Assert.ThrowsExactly<ArgumentNullException>(() => FileSearchOperations.StartSearch("root", null!));
	}
}
