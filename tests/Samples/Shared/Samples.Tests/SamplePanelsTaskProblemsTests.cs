using System.IO;
using Nickelony.Toolkit.Tasks;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the rows that the problems list shows for the problems of a task, which replace the ones the task
/// listed before.
/// </summary>
[TestClass]
public sealed class SamplePanelsTaskProblemsTests
{
	private const string Text = "local a = 1\nlocal unused = 2\n";

	private static ProblemMatch Problem(string? path, string message, int line = 2, int column = 7, string? code = "CHK2")
	{
		return new(ProblemSeverity.Warning, message)
		{
			FilePath = path,
			LineNumber = line,
			ColumnNumber = column,
			Code = code,
		};
	}

	[TestMethod]
	public void ShowTaskProblems_ListsEachProblemWithItsPlaceItsOffsetAndItsTask()
	{
		using var directory = new TemporaryDirectory("sample-");

		string path = Path.Combine(directory.Path, "other.lua");
		var panels = new SamplePanels(directory.Path);
		int changes = 0;

		panels.ProblemsChanged += (_, _) => changes++;

		panels.ShowTaskProblems(new TaskProblemSet("check", [Problem(path, "Unused local.")]), readText: _ => Text);

		SampleLocation row = Assert.ContainsSingle(panels.Problems);

		Assert.AreEqual(1, changes);
		Assert.AreEqual("Warning  other.lua:2:7  Unused local.  [check CHK2]", row.Text);
		Assert.AreEqual(Text.IndexOf("unused", StringComparison.Ordinal), row.Range.Offset);
		Assert.AreEqual("Problems (0 errors, 1 warning)", panels.ProblemsTitle);
	}

	[TestMethod]
	public void ShowTaskProblems_ANewSetOfTheTask_ReplacesTheRowsOfTheEarlierOne()
	{
		using var directory = new TemporaryDirectory("sample-");

		string first = Path.Combine(directory.Path, "first.lua");
		string second = Path.Combine(directory.Path, "second.lua");

		var panels = new SamplePanels(directory.Path);

		panels.ShowTaskProblems(
			new TaskProblemSet("check", [Problem(first, "In the first."), Problem(second, "In the second.")]),
			readText: _ => Text
		);

		panels.ShowTaskProblems(new TaskProblemSet("check", [Problem(second, "Still in the second.")]), readText: _ => Text);

		Assert.Contains("Still in the second.", Assert.ContainsSingle(panels.Problems).Text);

		panels.ShowTaskProblems(new TaskProblemSet("check", []), readText: _ => Text);

		Assert.IsEmpty(panels.Problems);
		Assert.AreEqual("Problems", panels.ProblemsTitle);
	}

	[TestMethod]
	public void ShowTaskProblems_TwoTasks_KeepTheirOwnRows()
	{
		using var directory = new TemporaryDirectory("sample-");

		string path = Path.Combine(directory.Path, "other.lua");
		var panels = new SamplePanels(directory.Path);

		panels.ShowTaskProblems(new TaskProblemSet("check", [Problem(path, "From check.")]), readText: _ => Text);
		panels.ShowTaskProblems(new TaskProblemSet("lint", [Problem(path, "From lint.", code: "no-print")]), readText: _ => Text);
		panels.ShowTaskProblems(new TaskProblemSet("check", []), readText: _ => Text);

		Assert.Contains("[lint no-print]", Assert.ContainsSingle(panels.Problems).Text);
	}

	[TestMethod]
	public void ShowTaskProblems_AFileThatCannotBeReadAndAProblemWithNoFile_CountInTheTitleAndHaveNoRow()
	{
		using var directory = new TemporaryDirectory("sample-");

		string missing = Path.Combine(directory.Path, "missing.lua");
		string present = Path.Combine(directory.Path, "present.lua");

		var panels = new SamplePanels(directory.Path);

		panels.ShowTaskProblems(
			new TaskProblemSet("check", [Problem(missing, "Unreadable."), Problem(null, "About the run."), Problem(present, "Listed.")]),
			readText: path => path == missing ? null : Text
		);

		Assert.Contains("Listed.", Assert.ContainsSingle(panels.Problems).Text);
		Assert.AreEqual("Problems (0 errors, 3 warnings)", panels.ProblemsTitle);
	}

	[TestMethod]
	public void ShowTaskProblems_APlaceBeyondTheText_HasNoRowAsAnyOtherProblemOfThatKind()
	{
		using var directory = new TemporaryDirectory("sample-");

		var panels = new SamplePanels(directory.Path);

		panels.ShowTaskProblems(
			new TaskProblemSet("check", [Problem(Path.Combine(directory.Path, "other.lua"), "Past the end.", line: 50)]),
			readText: _ => Text
		);

		Assert.AreEqual(1, panels.Problems.Count);
	}

	[TestMethod]
	public void ProblemFilterText_CutsTheRowsOfATask()
	{
		using var directory = new TemporaryDirectory("sample-");

		string path = Path.Combine(directory.Path, "other.lua");
		var panels = new SamplePanels(directory.Path);

		panels.ShowTaskProblems(
			new TaskProblemSet("check", [Problem(path, "Unused local."), Problem(path, "Shadowed name.", code: "CHK3")]),
			readText: _ => Text
		);

		panels.ProblemFilterText = "chk3";

		Assert.Contains("Shadowed name.", Assert.ContainsSingle(panels.Problems).Text);
	}
}
