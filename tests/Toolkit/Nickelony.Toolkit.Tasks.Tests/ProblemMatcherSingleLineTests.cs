using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>Covers a matcher whose problem is one line of the output.</summary>
[TestClass]
public sealed partial class ProblemMatcherSingleLineTests
{
	[TestMethod]
	public void HandleLine_NamedGroups_ReadEveryField()
	{
		using var directory = new TemporaryFolder("tasks-");
		ProblemMatchSession session = TestMatchers.Flat().CreateSession(directory.Path);

		ProblemMatch? problem = session.HandleLine("src/a.cs(12,5): error CS0103: The name 'x' does not exist");

		Assert.IsNotNull(problem);
		Assert.AreEqual(ProblemSeverity.Error, problem.Severity);
		Assert.AreEqual("The name 'x' does not exist", problem.Message);
		Assert.AreEqual("CS0103", problem.Code);
		Assert.AreEqual(12, problem.LineNumber);
		Assert.AreEqual(5, problem.ColumnNumber);
		Assert.IsNull(problem.EndLineNumber);
		Assert.IsNull(problem.EndColumnNumber);
		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "src", "a.cs")), problem.FilePath);
	}

	[TestMethod]
	public void HandleLine_NumberedGroups_ReadTheFieldsTheReferencesName()
	{
		var matcher = new ProblemMatcher
		{
			Patterns =
			[
				new ProblemPattern
				{
					Regex = PositionalFields(),
					SeverityGroup = "1",
					LineGroup = "2",
					ColumnGroup = "3",
					MessageGroup = "4",
				},
			],
		};

		ProblemMatch? problem = matcher.CreateSession().HandleLine("warning at 8:2 - unused value");

		Assert.IsNotNull(problem);
		Assert.AreEqual(ProblemSeverity.Warning, problem.Severity);
		Assert.AreEqual(8, problem.LineNumber);
		Assert.AreEqual(2, problem.ColumnNumber);
		Assert.AreEqual("unused value", problem.Message);
		Assert.IsNull(problem.FilePath);
	}

	[TestMethod]
	public void HandleLine_AGroupWithAnotherName_ReadsTheFieldItIsMappedTo()
	{
		var matcher = new ProblemMatcher
		{
			Patterns =
			[
				new ProblemPattern
				{
					Regex = WhereAndWhat(),
					LineGroup = "where",
					MessageGroup = "what",
				},
			],
		};

		ProblemMatch? problem = matcher.CreateSession().HandleLine("4: stray comma");

		Assert.IsNotNull(problem);
		Assert.AreEqual(4, problem.LineNumber);
		Assert.AreEqual("stray comma", problem.Message);
	}

	[TestMethod]
	public void HandleLine_EndPositions_AreRead()
	{
		var matcher = new ProblemMatcher { Patterns = [new ProblemPattern { Regex = LineRange() }] };

		ProblemMatch? problem = matcher.CreateSession().HandleLine("3:4-5:6 spans lines");

		Assert.IsNotNull(problem);
		Assert.AreEqual(3, problem.LineNumber);
		Assert.AreEqual(4, problem.ColumnNumber);
		Assert.AreEqual(5, problem.EndLineNumber);
		Assert.AreEqual(6, problem.EndColumnNumber);
	}

	[TestMethod]
	public void HandleLine_ALineThatMatchesNoPattern_ReturnsNull()
	{
		ProblemMatchSession session = TestMatchers.Flat().CreateSession();

		Assert.IsNull(session.HandleLine("Compiling the project..."));
		Assert.IsNull(session.HandleLine(string.Empty));
	}

	[TestMethod]
	[DataRow("error", ProblemSeverity.Error)]
	[DataRow("Error", ProblemSeverity.Error)]
	[DataRow("FATAL ERROR", ProblemSeverity.Error)]
	[DataRow("warning", ProblemSeverity.Warning)]
	[DataRow("WARN", ProblemSeverity.Warning)]
	[DataRow("info", ProblemSeverity.Information)]
	[DataRow("note", ProblemSeverity.Information)]
	[DataRow("hint", ProblemSeverity.Information)]
	public void HandleLine_SeverityWord_MapsToTheSeverity(string word, ProblemSeverity expected)
	{
		var matcher = new ProblemMatcher
		{
			DefaultSeverity = expected == ProblemSeverity.Error ? ProblemSeverity.Information : ProblemSeverity.Error,
			Patterns = [new ProblemPattern { Regex = SeverityAndMessage() }],
		};

		ProblemMatch? problem = matcher.CreateSession().HandleLine($"{word}: text");

		Assert.IsNotNull(problem);
		Assert.AreEqual(expected, problem.Severity);
	}

	[TestMethod]
	public void HandleLine_AnUnknownSeverityWord_TakesTheDefaultSeverity()
	{
		var matcher = new ProblemMatcher
		{
			DefaultSeverity = ProblemSeverity.Warning,
			Patterns = [new ProblemPattern { Regex = SeverityWordAndMessage() }],
		};

		ProblemMatch? problem = matcher.CreateSession().HandleLine("spooky: text");

		Assert.IsNotNull(problem);
		Assert.AreEqual(ProblemSeverity.Warning, problem.Severity);
	}

	[TestMethod]
	public void HandleLine_NoSeverityGroup_TakesTheDefaultSeverity()
	{
		var matcher = new ProblemMatcher
		{
			DefaultSeverity = ProblemSeverity.Information,
			Patterns = [new ProblemPattern { Regex = WholeLineMessage() }],
		};

		Assert.AreEqual(ProblemSeverity.Information, matcher.CreateSession().HandleLine("anything")?.Severity);
	}

	[TestMethod]
	public void HandleLine_TheDefaultSeverity_IsError()
	{
		var matcher = new ProblemMatcher
		{
			Patterns = [new ProblemPattern { Regex = WholeLineMessage() }],
		};

		Assert.AreEqual(ProblemSeverity.Error, matcher.CreateSession().HandleLine("anything")?.Severity);
	}

	[TestMethod]
	[DataRow("0")]
	[DataRow("x")]
	[DataRow("99999999999")]
	public void HandleLine_ANumberThatIsNotAPositiveInteger_IsAbsent(string text)
	{
		var matcher = new ProblemMatcher
		{
			Patterns = [new ProblemPattern { Regex = LineTokenAndMessage() }],
		};

		ProblemMatch? problem = matcher.CreateSession().HandleLine($"{text} text");

		Assert.IsNotNull(problem);
		Assert.IsNull(problem.LineNumber);
	}

	[TestMethod]
	public void HandleLine_AGroupThatDidNotTakePart_SetsNothing()
	{
		var matcher = new ProblemMatcher
		{
			Patterns = [new ProblemPattern { Regex = OptionalCodeAndMessage() }],
		};

		ProblemMatchSession session = matcher.CreateSession();

		Assert.IsNull(session.HandleLine("plain message")?.Code);
		Assert.AreEqual("E7", session.HandleLine("[E7] coded message")?.Code);
	}

	[TestMethod]
	public void HandleLine_CapturedText_IsTrimmed()
	{
		var matcher = new ProblemMatcher
		{
			Patterns = [new ProblemPattern { Regex = new Regex(@"^:(?<message>.*):$", RegexOptions.CultureInvariant) }],
		};

		Assert.AreEqual("padded", matcher.CreateSession().HandleLine(":  padded  :")?.Message);
	}

	[TestMethod]
	public void HandleLine_ALineWithNoMessageText_ReturnsNull()
	{
		var matcher = new ProblemMatcher
		{
			Patterns = [new ProblemPattern { Regex = new Regex(@"^(?<line>\d+):(?<message>.*)$", RegexOptions.CultureInvariant) }],
		};

		Assert.IsNull(matcher.CreateSession().HandleLine("4:   "));
	}

	[TestMethod]
	public void HandleLine_AMatchThatExceedsTheTimeout_IsNoMatch()
	{
		var matcher = new ProblemMatcher
		{
			Patterns =
			[
				new ProblemPattern { Regex = new Regex(@"^(?<message>(a+)+)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(5)) },
			],
		};

		ProblemMatchSession session = matcher.CreateSession();

		Assert.IsNull(session.HandleLine(new string('a', 40) + "!"));
		Assert.AreEqual("aaa", session.HandleLine("aaa")?.Message);
	}

	[TestMethod]
	public void FindProblems_AnOutput_ReturnsTheProblemsInTheOrderOfTheLines()
	{
		string[] output = ["Compiling...", "a.cs(1,2): warning W1: first", "b.cs(3,4): error E2: second", "Done."];

		IReadOnlyList<ProblemMatch> problems = TestMatchers.Flat().FindProblems(output);

		Assert.HasCount(2, problems);
		Assert.AreEqual("first", problems[0].Message);
		Assert.AreEqual("second", problems[1].Message);
	}

	[TestMethod]
	public void HandleLine_ANullLine_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => TestMatchers.Flat().CreateSession().HandleLine(null!));

	[TestMethod]
	public void FindProblems_NullLines_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => TestMatchers.Flat().FindProblems(null!));

	[GeneratedRegex(@"^(\w+) at (\d+):(\d+) - (.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex PositionalFields();

	[GeneratedRegex(@"^(?<where>\d+): (?<what>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex WhereAndWhat();

	[GeneratedRegex(@"^(?<line>\d+):(?<column>\d+)-(?<endLine>\d+):(?<endColumn>\d+) (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex LineRange();

	[GeneratedRegex(@"^(?<severity>[\w ]+): (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex SeverityAndMessage();

	[GeneratedRegex(@"^(?<severity>\w+): (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex SeverityWordAndMessage();

	[GeneratedRegex(@"^(?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex WholeLineMessage();

	[GeneratedRegex(@"^(?<line>\S+) (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex LineTokenAndMessage();

	[GeneratedRegex(@"^(?:\[(?<code>\w+)\] )?(?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex OptionalCodeAndMessage();
}
