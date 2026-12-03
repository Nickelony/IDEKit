using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Problems;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Tasks;

namespace Nickelony.CodeKit.Editor.Tasks.Tests;

[TestClass]
public sealed partial class ProblemTrackerTaskExtensionsTests
{
	private static readonly string s_first = Path.Combine(Path.GetTempPath(), "tasks", "first.lua");
	private static readonly string s_second = Path.Combine(Path.GetTempPath(), "tasks", "second.lua");

	private static ProblemTracker Tracker() => new(new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Source, ProblemGroupKind.Document] });

	private static ProblemEntry[] Entries(ProblemTracker tracker) =>
		[.. tracker.Groups.SelectMany(source => source.Children).SelectMany(file => file.Entries)];

	private static ProblemEntry Single(ProblemMatch problem)
	{
		ProblemTracker tracker = Tracker();

		tracker.SetTaskProblems(new TaskProblemSet("check", [problem]));

		return Entries(tracker).Single();
	}

	[TestMethod]
	public void SetTaskProblems_AProblemWithEveryField_BecomesTheEntryWithZeroBasedPositions()
	{
		ProblemEntry entry = Single(
			new ProblemMatch(ProblemSeverity.Warning, "unused value")
			{
				FilePath = s_first,
				LineNumber = 12,
				ColumnNumber = 5,
				EndLineNumber = 13,
				EndColumnNumber = 8,
				Code = "LUA7",
			}
		);

		Assert.AreEqual(DocumentUri.FromLocalPath(s_first), entry.DocumentUri);
		Assert.AreEqual(DiagnosticSeverity.Warning, entry.Severity);
		Assert.AreEqual("unused value", entry.Message);
		Assert.AreEqual("LUA7", entry.Code);
		Assert.AreEqual("check", entry.Source);
		Assert.IsNull(entry.Project);
		Assert.AreEqual(new TextPositionRange(new TextPosition(11, 4), new TextPosition(12, 7)), entry.Range);
	}

	[TestMethod]
	[DataRow(ProblemSeverity.Error, DiagnosticSeverity.Error)]
	[DataRow(ProblemSeverity.Warning, DiagnosticSeverity.Warning)]
	[DataRow(ProblemSeverity.Information, DiagnosticSeverity.Information)]
	public void SetTaskProblems_Severity_MapsToTheSeverityOfTheEntry(ProblemSeverity severity, DiagnosticSeverity expected) =>
		Assert.AreEqual(expected, Single(new ProblemMatch(severity, "m") { FilePath = s_first }).Severity);

	[TestMethod]
	public void SetTaskProblems_AProblemWithNoPlace_StartsAtTheTopOfTheFile()
	{
		ProblemEntry entry = Single(new ProblemMatch(ProblemSeverity.Error, "m") { FilePath = s_first });
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), entry.Range);
	}

	[TestMethod]
	public void SetTaskProblems_AProblemWithAStartAndNoEnd_IsAnEmptyRangeAtItsStart()
	{
		ProblemEntry entry = Single(
			new ProblemMatch(ProblemSeverity.Error, "m")
			{
				FilePath = s_first,
				LineNumber = 3,
				ColumnNumber = 9,
			}
		);

		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 8), new TextPosition(2, 8)), entry.Range);
	}

	[TestMethod]
	public void SetTaskProblems_AnEndColumnWithNoEndLine_EndsOnTheLineOfTheStart()
	{
		ProblemEntry entry = Single(
			new ProblemMatch(ProblemSeverity.Error, "m")
			{
				FilePath = s_first,
				LineNumber = 3,
				ColumnNumber = 2,
				EndColumnNumber = 6,
			}
		);

		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 1), new TextPosition(2, 5)), entry.Range);
	}

	[TestMethod]
	public void SetTaskProblems_AnEndLineWithNoEndColumn_EndsAtTheStartOfThatLine()
	{
		ProblemEntry entry = Single(
			new ProblemMatch(ProblemSeverity.Error, "m")
			{
				FilePath = s_first,
				LineNumber = 3,
				ColumnNumber = 2,
				EndLineNumber = 5,
			}
		);

		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 1), new TextPosition(4, 0)), entry.Range);
	}

	[TestMethod]
	public void SetTaskProblems_AnEndBeforeTheStart_IsAnEmptyRangeAtTheStart()
	{
		ProblemEntry entry = Single(
			new ProblemMatch(ProblemSeverity.Error, "m")
			{
				FilePath = s_first,
				LineNumber = 3,
				ColumnNumber = 9,
				EndColumnNumber = 2,
			}
		);

		Assert.AreEqual(new TextPositionRange(new TextPosition(2, 8), new TextPosition(2, 8)), entry.Range);
	}

	[TestMethod]
	public void SetTaskProblems_AProblemWithNoFile_ListsUnderTheNameOfTheTask()
	{
		ProblemTracker tracker = Tracker();

		tracker.SetTaskProblems(new TaskProblemSet("check", [new ProblemMatch(ProblemSeverity.Error, "the tool failed")]));

		ProblemGroup file = tracker.Groups.Single().Children.Single();

		Assert.AreEqual("check", file.Label);
		Assert.AreEqual(DocumentUri.Untitled("check"), file.Entries.Single().DocumentUri);
	}

	[TestMethod]
	public void SetTaskProblems_ASecondSetOfTheTask_ReplacesTheFirstAsAWhole()
	{
		ProblemTracker tracker = Tracker();

		tracker.SetTaskProblems(
			new TaskProblemSet(
				"check",

				[
					new ProblemMatch(ProblemSeverity.Error, "old one") { FilePath = s_first },
					new ProblemMatch(ProblemSeverity.Error, "old two") { FilePath = s_second },
				]
			)
		);

		tracker.SetTaskProblems(new TaskProblemSet("check", [new ProblemMatch(ProblemSeverity.Warning, "new") { FilePath = s_first }]));

		ProblemEntry entry = Entries(tracker).Single();

		Assert.AreEqual("new", entry.Message);
		Assert.AreEqual(1, tracker.TotalCounts.Total);
	}

	[TestMethod]
	public void SetTaskProblems_AnEmptySet_ClearsTheTask()
	{
		ProblemTracker tracker = Tracker();

		tracker.SetTaskProblems(new TaskProblemSet("check", [new ProblemMatch(ProblemSeverity.Error, "m") { FilePath = s_first }]));
		tracker.SetTaskProblems(new TaskProblemSet("check", []));

		Assert.IsEmpty(tracker.Groups);
	}

	[TestMethod]
	public void SetTaskProblems_TwoTasks_KeepTheirOwnProblems()
	{
		ProblemTracker tracker = Tracker();

		tracker.SetTaskProblems(new TaskProblemSet("build", [new ProblemMatch(ProblemSeverity.Error, "from build") { FilePath = s_first }]));
		tracker.SetTaskProblems(new TaskProblemSet("lint", [new ProblemMatch(ProblemSeverity.Warning, "from lint") { FilePath = s_first }]));
		tracker.SetTaskProblems(new TaskProblemSet("build", []));

		Assert.AreEqual("from lint", Entries(tracker).Single().Message);
		Assert.AreEqual("lint", tracker.Groups.Single().Label);
	}

	[TestMethod]
	public void SetTaskProblems_BesideTheProblemsOfADocument_ReplacesNoneOfThem()
	{
		ProblemTracker tracker = Tracker();
		var first = DocumentUri.FromLocalPath(s_first);

		tracker.SetDocumentProblems(
			first,

			[
				new ProblemEntry(
					DocumentUri: first,
					Severity: DiagnosticSeverity.Error,
					Message: "from the server",
					Range: new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1))
				)
				{
					Source = "lua",
				},
			]
		);

		tracker.SetTaskProblems(new TaskProblemSet("check", [new ProblemMatch(ProblemSeverity.Error, "from the task") { FilePath = s_first }]));
		tracker.SetTaskProblems(new TaskProblemSet("check", []));

		Assert.AreEqual("from the server", Entries(tracker).Single().Message);
	}

	[TestMethod]
	public void SetTaskProblems_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ProblemTrackerTaskExtensions.SetTaskProblems(null!, new TaskProblemSet("check", [])));
		Assert.ThrowsExactly<ArgumentNullException>(() => Tracker().SetTaskProblems(null!));
	}

	[TestMethod]
	public async Task ProblemsPublished_ARunThatFindsFewerProblemsTheSecondTime_LeavesOnlyTheNewOnes()
	{
		var process = new ScriptedProcessRunner();

		var matcher = new ProblemMatcher
		{
			BaseDirectory = Path.GetDirectoryName(s_first),
			Patterns = [new ProblemPattern { Regex = BuildDiagnostic() }],
		};

		var task = new TaskDefinition
		{
			Name = "check",
			Command = "tool",
			Matchers = [matcher],
		};

		var runner = new TaskRunner(process);

		ProblemTracker tracker = Tracker();

		process.Print("first.lua(1,1): error E1: one", "second.lua(2,2): warning W2: two");
		process.Print("second.lua(2,2): warning W2: two");

		_ = await runner.RunAsync(new TaskRunRequest { Definition = task, ProblemsPublished = tracker.SetTaskProblems }, TestContext.CancellationToken);

		Assert.AreEqual(2, tracker.TotalCounts.Total);

		_ = await runner.RunAsync(new TaskRunRequest { Definition = task, ProblemsPublished = tracker.SetTaskProblems }, TestContext.CancellationToken);

		ProblemEntry remaining = Entries(tracker).Single();

		Assert.AreEqual("two", remaining.Message);
		Assert.AreEqual("W2", remaining.Code);
		Assert.AreEqual(new TextPosition(1, 1), remaining.Range.Start);
	}

	public required TestContext TestContext { get; set; }

	[GeneratedRegex(@"^(?<file>.+)\((?<line>\d+),(?<column>\d+)\): (?<severity>\w+) (?<code>\w+): (?<message>.+)$")]
	private static partial Regex BuildDiagnostic();
}
