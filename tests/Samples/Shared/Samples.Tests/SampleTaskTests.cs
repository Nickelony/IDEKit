using System.IO;
using Nickelony.Toolkit.Commands;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the tasks of the Run menu against the real tool: its problems reach the Problems tab as rows that navigate,
/// and a watch task replaces them.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.Integration)]
public sealed class SampleTaskTests
{
	private const int ProcessWaitMilliseconds = 30_000;

	private static Task RunAsync(SampleWorkbench workbench, string commandId) => workbench.Commands.Runner.RunAsync(new CommandRunRequest(commandId));

	// The Problems tab lists the problems of the language providers too, so a test reads the rows that carry the name of its task.
	private static SampleLocation[] TaskRows(SampleWorkbench workbench, string task)
	{
		return
		[
			.. workbench.Panels.Problems.Where(row =>
				row.Text.Contains($"[{task} ", StringComparison.Ordinal) || row.Text.EndsWith($"[{task}]", StringComparison.Ordinal)
			),
		];
	}

	private static (int Line, int Column) Find(string path, string text)
	{
		string[] lines = File.ReadAllLines(path);

		for (int index = 0; index < lines.Length; index++)
		{
			int column = lines[index].IndexOf(text, StringComparison.Ordinal);

			if (column >= 0)
				return (index + 1, column + 1);
		}

		throw new InvalidOperationException($"{text} is not in {path}.");
	}

	[TestMethod]
	public async Task Check_RunsTheToolAndListsItsProblemsAsRowsThatNavigateToTheirPlace()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await RunAsync(workbench, SampleCommandIds.TaskCheck);

				(int todoLine, int todoColumn) = Find(workbench.Files.LuaPath, "TODO");
				(int typoLine, int typoColumn) = Find(workbench.Files.LuaPath, "prnt(");

				Assert.AreSequenceEqual(
					[
						$"Error  sample.lua:{typoLine}:{typoColumn}  'prnt' is not defined, did you mean 'print'?  [check CHK0003]",
						$"Warning  sample.lua:{todoLine}:{todoColumn}  TODO left in the code  [check CHK0002]",
					],

					[.. TaskRows(workbench, "check").Select(row => row.Text).Order()]
				);

				SampleLocation row = TaskRows(workbench, "check").Single(candidate => candidate.Text.Contains("TODO left", StringComparison.Ordinal));

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(row));

				SamplePane pane = workbench.Tabs.NavigatedPane ?? throw new InvalidOperationException("The navigation reached no pane.");

				Assert.AreEqual(workbench.Files.LuaPath, pane.FilePath);
				Assert.AreEqual(todoLine, pane.Editor.TextArea.Caret.Line);
				Assert.AreEqual(todoColumn, pane.Editor.TextArea.Caret.Column);
			}
		);
	}

	[TestMethod]
	public async Task Check_RunTwice_ReplacesTheProblemsOfTheFirstRunAsAWhole()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await RunAsync(workbench, SampleCommandIds.TaskCheck);

				Assert.HasCount(2, TaskRows(workbench, "check"));

				// The tool reads the file on disk, so the second run finds what the first run found minus the line that was removed.
				string text = await File.ReadAllTextAsync(workbench.Files.LuaPath);

				await File.WriteAllTextAsync(
					workbench.Files.LuaPath,
					text.Replace("prnt(\"this call has a typo\")", "print(\"fixed\")", StringComparison.Ordinal)
				);

				await RunAsync(workbench, SampleCommandIds.TaskCheck);

				Assert.Contains("TODO left in the code", Assert.ContainsSingle(TaskRows(workbench, "check")).Text);
			}
		);
	}

	[TestMethod]
	public async Task Lint_ReadsTheFileNameOnceAndEachIndentedLineBelowIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await RunAsync(workbench, SampleCommandIds.TaskLint);

				SampleLocation[] rows = TaskRows(workbench, "lint");
				SampleLocation[] prints = [.. rows.Where(row => row.Text.Contains("Avoid print in library code", StringComparison.Ordinal))];

				// The tool prints each file name once, so the problems below a name belong to its file.
				Assert.HasCount(3, prints);
				Assert.IsTrue(prints.All(row => row.DocumentId == workbench.Files.LuaPath));
				Assert.IsTrue(prints.All(row => row.Text.EndsWith("[lint no-print]", StringComparison.Ordinal)));

				SampleLocation tooLong = Assert.ContainsSingle(rows.Where(row => row.Text.Contains("over the limit", StringComparison.Ordinal)));

				Assert.AreEqual(Path.Combine(workbench.Files.Root, "lib", "util.lua"), tooLong.DocumentId);
				Assert.StartsWith("Warning  lib/util.lua:1:101  ", tooLong.Text);
			}
		);
	}

	[TestMethod]
	public async Task CheckFile_ReadsTheFileOfTheActiveTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.Tabs.ActivePane = workbench.LuaPane();

				await RunAsync(workbench, SampleCommandIds.TaskCheckFile);

				Assert.HasCount(2, TaskRows(workbench, "check file"));
			}
		);
	}

	[TestMethod]
	public async Task CheckFile_WithNoOpenFile_StartsNothingAndNamesTheVariable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await RunAsync(workbench, SampleCommandIds.CloseAllTabs);
				Assert.IsNull(workbench.Tabs.ActivePane);

				await RunAsync(workbench, SampleCommandIds.TaskCheckFile);

				Assert.Contains("${file}", workbench.StatusBar.Message);
				Assert.IsEmpty(TaskRows(workbench, "check file"));
			}
		);
	}

	[TestMethod]
	public async Task Watch_ReplacesTheProblemsOfEachPassAndStopsWithItsCommand()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string extra = Path.Combine(workbench.Files.Root, "extra.lua");
				await File.WriteAllTextAsync(extra, "-- FIXME: first pass\n");

				Assert.IsTrue(workbench.Commands.Runner.CanRun(SampleCommandIds.TaskWatch));
				Assert.IsFalse(workbench.Commands.Runner.CanRun(SampleCommandIds.TaskStopWatch));

				await RunAsync(workbench, SampleCommandIds.TaskWatch);

				Assert.IsTrue(workbench.Tasks.IsWatching);
				Assert.IsFalse(workbench.Commands.Runner.CanRun(SampleCommandIds.TaskWatch));
				Assert.IsTrue(workbench.Commands.Runner.CanRun(SampleCommandIds.TaskStopWatch));

				await SampleTestHost.WaitUntilAsync(
					() => TaskRows(workbench, "watch").Any(row => row.Text.Contains("FIXME must be resolved", StringComparison.Ordinal)),
					"The first pass did not list its problems.",
					ProcessWaitMilliseconds
				);

				Assert.HasCount(3, TaskRows(workbench, "watch"));

				// A write that makes the file longer starts the next pass, which finds no FIXME and replaces the problems of the first.
				await File.WriteAllTextAsync(extra, "-- nothing to fix here, and the file is longer than before\n");

				await SampleTestHost.WaitUntilAsync(
					() =>
						TaskRows(workbench, "watch").Length > 0
						&& TaskRows(workbench, "watch").All(row => !row.Text.Contains("FIXME must be resolved", StringComparison.Ordinal)),

					"The next pass did not replace the problems of the first.",
					ProcessWaitMilliseconds
				);

				Assert.HasCount(2, TaskRows(workbench, "watch"));

				await RunAsync(workbench, SampleCommandIds.TaskStopWatch);

				Assert.IsFalse(workbench.Tasks.IsWatching);
				Assert.HasCount(2, TaskRows(workbench, "watch"), "The problems of the last complete pass stay.");
			}
		);
	}

	[TestMethod]
	public async Task TheWindowClosing_StopsARunningWatchTask()
	{
		using var directory = new TemporaryDirectory("sample-");
		SampleTasks? tasks = null;

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				tasks = workbench.Tasks;

				await RunAsync(workbench, SampleCommandIds.TaskWatch);

				Assert.IsTrue(tasks.IsWatching);
			}
		);

		Assert.IsNotNull(tasks);
		Assert.IsFalse(tasks.IsWatching);
	}

	[TestMethod]
	public async Task TheRunMenu_ListsTheTaskCommandsWithAccessKeysThatDifferInTheMenu()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SampleCommand[] menu = [.. workbench.Commands.MenuCommands.Where(command => command.Menu == "_Run")];

				string[] tasks =
				[
					SampleCommandIds.TaskCheck,
					SampleCommandIds.TaskLint,
					SampleCommandIds.TaskCheckFile,
					SampleCommandIds.TaskWatch,
					SampleCommandIds.TaskStopWatch,
				];

				Assert.IsTrue(tasks.All(id => menu.Any(command => command.Id == id)));

				char[] keys =
				[
					.. menu.Select(command => char.ToLowerInvariant(command.Caption[command.Caption.IndexOf('_', StringComparison.Ordinal) + 1])),
				];

				Assert.HasCount(keys.Length, keys.Distinct());

				return Task.CompletedTask;
			}
		);
	}
}
