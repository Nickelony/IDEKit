using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>Covers a matcher whose problem spans consecutive lines of the output, with and without a loop.</summary>
[TestClass]
public sealed partial class ProblemMatcherMultiLineTests
{
	private static readonly string[] s_report =
	[
		"a.lua",
		"  3:5  error  Unexpected global  no-global",
		"  7:1  warning  Missing comment  comment",
		string.Empty,
		"b.lua",
		"  1:1  error  Empty file  empty",
		string.Empty,
		"3 problems",
	];

	[TestMethod]
	public void HandleLine_ALoopingPattern_ReportsEachProblemOfTheFileWithTheFileOfTheHeader()
	{
		using var directory = new TemporaryFolder("tasks-");

		IReadOnlyList<ProblemMatch> problems = TestMatchers.Report().FindProblems(s_report, directory.Path);

		Assert.HasCount(3, problems);
		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "a.lua")), problems[0].FilePath);
		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "a.lua")), problems[1].FilePath);
		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "b.lua")), problems[2].FilePath);
		Assert.AreEqual(3, problems[0].LineNumber);
		Assert.AreEqual("Missing comment", problems[1].Message);
		Assert.AreEqual(ProblemSeverity.Warning, problems[1].Severity);
		Assert.AreEqual("empty", problems[2].Code);
	}

	[TestMethod]
	public void HandleLine_TheHeaderLine_ReportsNothing()
	{
		ProblemMatchSession session = TestMatchers.Report().CreateSession();

		Assert.IsNull(session.HandleLine("a.lua"));
		Assert.IsNotNull(session.HandleLine("  3:5  error  Unexpected global  no-global"));
	}

	[TestMethod]
	public void HandleLine_ALineThatBreaksTheLoop_EndsTheFileAndLaterLinesNeedANewHeader()
	{
		ProblemMatchSession session = TestMatchers.Report().CreateSession();

		_ = session.HandleLine("a.lua");

		Assert.IsNotNull(session.HandleLine("  3:5  error  Unexpected global  no-global"));
		Assert.IsNull(session.HandleLine(string.Empty));

		// The blank line ended the file, so a problem line with no header before it has no file to belong to.
		Assert.IsNull(session.HandleLine("  9:9  error  Orphan  orphan"));
	}

	[TestMethod]
	public void HandleLine_AHeaderRightAfterTheProblemsOfAFile_StartsTheNextFile()
	{
		string[] output = ["a.lua", "  1:1  error  First  one", "b.lua", "  2:2  error  Second  two"];

		IReadOnlyList<ProblemMatch> problems = TestMatchers.Report().FindProblems(output);

		Assert.HasCount(2, problems);
		Assert.AreEqual("Second", problems[1].Message);
		Assert.IsNull(problems[1].FilePath, "No folder was given, so the relative name of b.lua names no file.");
	}

	[TestMethod]
	public void HandleLine_AHeaderWithNoProblemLines_ReportsNothing()
	{
		string[] output = ["a.lua", "b.lua", "  2:2  error  Second  two"];

		IReadOnlyList<ProblemMatch> problems = TestMatchers.Report().FindProblems(output, Path.GetTempPath());

		Assert.HasCount(1, problems);
		Assert.EndsWith("b.lua", problems[0].FilePath);
	}

	[TestMethod]
	public void HandleLine_ASequenceWithoutALoop_ReportsOneProblemForEachCompleteSequence()
	{
		var matcher = new ProblemMatcher
		{
			Patterns = [new ProblemPattern { Regex = FileLineAndSeverity() }, new ProblemPattern { Regex = IndentedMessage() }],
		};

		string[] output = ["a.c:3: error:", "    bad thing", "    not a header", "b.c:9: warning:", "    odd thing"];

		IReadOnlyList<ProblemMatch> problems = matcher.FindProblems(output);

		Assert.HasCount(2, problems);
		Assert.AreEqual("bad thing", problems[0].Message);
		Assert.AreEqual(ProblemSeverity.Error, problems[0].Severity);
		Assert.AreEqual(9, problems[1].LineNumber);
		Assert.AreEqual("odd thing", problems[1].Message);
	}

	[TestMethod]
	public void HandleLine_ALineThatBreaksASequence_IsTriedAsTheFirstPattern()
	{
		var matcher = new ProblemMatcher
		{
			Patterns = [new ProblemPattern { Regex = FileAndLine() }, new ProblemPattern { Regex = IndentedMessage() }],
		};

		// The second header breaks the sequence that the first one opened, and then starts its own.
		string[] output = ["a.c:1:", "b.c:2:", "    the message"];

		IReadOnlyList<ProblemMatch> problems = matcher.FindProblems(output);

		Assert.HasCount(1, problems);
		Assert.AreEqual(2, problems[0].LineNumber);
	}

	[TestMethod]
	public void HandleLine_ThreePatterns_ReadOneLineEach()
	{
		var matcher = new ProblemMatcher
		{
			Patterns =
			[
				new ProblemPattern { Regex = FileLabel() },
				new ProblemPattern { Regex = LineLabel() },
				new ProblemPattern { Regex = ReasonLabel() },
			],
		};

		string[] output = ["file: x.txt", "at: 4", "why: unreadable"];

		ProblemMatch problem = matcher.FindProblems(output).Single();

		Assert.AreEqual(4, problem.LineNumber);
		Assert.AreEqual("unreadable", problem.Message);
	}

	[TestMethod]
	public void HandleLine_ALaterPattern_ReplacesAFieldOfAnEarlierOne()
	{
		var matcher = new ProblemMatcher
		{
			Patterns =
			[
				new ProblemPattern { Regex = SeverityWordAndMessage() },
				new ProblemPattern { Regex = DetailLabel() },
			],
		};

		ProblemMatch problem = matcher.FindProblems(["warning: short", "detail: long"]).Single();

		Assert.AreEqual(ProblemSeverity.Warning, problem.Severity);
		Assert.AreEqual("long", problem.Message);
	}

	[TestMethod]
	public void HandleLine_TwoSessions_KeepTheirOwnState()
	{
		ProblemMatcher matcher = TestMatchers.Report();

		ProblemMatchSession first = matcher.CreateSession();
		ProblemMatchSession second = matcher.CreateSession();

		_ = first.HandleLine("a.lua");

		Assert.IsNull(second.HandleLine("  3:5  error  Orphan  orphan"));
		Assert.IsNotNull(first.HandleLine("  3:5  error  Unexpected global  no-global"));
	}

	[GeneratedRegex(@"^(?<file>\S+):(?<line>\d+): (?<severity>\w+):$", RegexOptions.CultureInvariant)]
	private static partial Regex FileLineAndSeverity();

	[GeneratedRegex(@"^\s+(?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex IndentedMessage();

	[GeneratedRegex(@"^(?<file>\S+):(?<line>\d+):$", RegexOptions.CultureInvariant)]
	private static partial Regex FileAndLine();

	[GeneratedRegex(@"^file: (?<file>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex FileLabel();

	[GeneratedRegex(@"^at: (?<line>\d+)$", RegexOptions.CultureInvariant)]
	private static partial Regex LineLabel();

	[GeneratedRegex(@"^why: (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex ReasonLabel();

	[GeneratedRegex(@"^(?<severity>\w+): (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex SeverityWordAndMessage();

	[GeneratedRegex(@"^detail: (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex DetailLabel();
}
