using System.IO;
using Nickelony.Toolkit.FuzzyMatching;
using Nickelony.Toolkit.TreeList;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers what the explorer shows of the sample folder: the entries the sample owns, the rest hidden or dimmed,
/// and the fuzzy filter.
/// </summary>
[STATestClass]
public sealed class SampleExplorerVisibilityTests
{
	[TestMethod]
	public async Task ShowAllFiles_ShowsTheEntriesTheSampleDoesNotOwnDimmed_AndTheSwitchBackHidesThemAgain()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleExplorer explorer = workbench.Explorer;

				string readme = Path.Combine(directory.Path, SampleFiles.ReadmeFileName);
				string log = Path.Combine(directory.Path, "notes.log");
				string hidden = Path.Combine(directory.Path, ".cache");

				File.WriteAllText(log, "text");
				Directory.CreateDirectory(hidden);
				explorer.Refresh();

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The explorer did not list the file.");

				Assert.AreEqual(-1, explorer.Controller.FindRowIndex(log));
				Assert.AreEqual(-1, explorer.Controller.FindRowIndex(hidden));

				workbench.Commands.RunCommand(SampleCommandIds.ToggleShowAllFiles);

				await SampleTestHost.WaitUntilAsync(
					() => explorer.Controller.FindRowIndex(log) >= 0,
					"The explorer did not show the file that the sample does not own."
				);

				TreeListRow[] rows = [.. explorer.Controller.GetRows(0, explorer.Controller.RowCount)];

				Assert.AreEqual(TreeListDecorationKind.Dimmed, rows[explorer.Controller.FindRowIndex(log)].Decoration?.Kind);
				Assert.AreEqual(TreeListDecorationKind.Dimmed, rows[explorer.Controller.FindRowIndex(hidden)].Decoration?.Kind);
				Assert.IsNull(rows[explorer.Controller.FindRowIndex(readme)].Decoration);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleShowAllFiles);

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(log) < 0, "The explorer did not hide the file again.");
			}
		);
	}

	[TestMethod]
	public async Task ShowAllFiles_KeepsTheOpenFoldersAndTheSelectionOfTheExplorer()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleExplorer explorer = workbench.Explorer;

				string lib = Path.Combine(directory.Path, "lib");
				string util = Path.Combine(lib, "util.lua");

				File.WriteAllText(Path.Combine(lib, "scratch.log"), "text");
				explorer.Refresh();

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(lib) >= 0, "The explorer did not list the folder.");
				await explorer.Controller.ExpandAsync(lib);
				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(util) >= 0, "The explorer did not list the file.");

				explorer.Controller.SelectKeys([util]);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleShowAllFiles);

				await SampleTestHost.WaitUntilAsync(
					() => explorer.Controller.FindRowIndex(Path.Combine(lib, "scratch.log")) >= 0,
					"The explorer did not show the file that the sample does not own."
				);

				Assert.IsTrue(explorer.Controller.GetRowSnapshot(explorer.Controller.FindRowIndex(lib))!.IsExpanded);
				Assert.AreSequenceEqual([util], [.. explorer.Controller.SelectedKeys]);
			}
		);
	}

	[TestMethod]
	public async Task FuzzyFilter_TypedOneCharacterAtATime_KeepsTheFileThatHoldsThemInOrder()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleExplorer explorer = workbench.Explorer;

				string readme = Path.Combine(directory.Path, SampleFiles.ReadmeFileName);

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The explorer did not list the file.");

				workbench.Commands.RunCommand(SampleCommandIds.ToggleFuzzyFilter);
				explorer.Controller.BeginFilter();

				foreach (string text in new[] { "r", "rd", "rdm" })
				{
					explorer.Controller.SetFilterText(text);
					await Task.Delay(300);
				}

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The fuzzy filter did not keep the file.");

				Assert.IsGreaterThan(0, explorer.Controller.RowCount);
			}
		);
	}

	[TestMethod]
	public async Task FuzzyFilter_KeepsTheRowsWhoseNameHoldsTheCharactersInOrder_AndMarksThem()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleExplorer explorer = workbench.Explorer;
				string readme = Path.Combine(directory.Path, SampleFiles.ReadmeFileName);

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The explorer did not list the file.");

				Assert.IsFalse(explorer.UsesFuzzyFilter);

				explorer.Controller.SetFilterText("rdm");

				Assert.AreEqual(-1, explorer.Controller.FindRowIndex(readme));

				workbench.Commands.RunCommand(SampleCommandIds.ToggleFuzzyFilter);

				Assert.IsTrue(explorer.UsesFuzzyFilter);

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The fuzzy filter did not keep the file.");

				TreeListRow row = explorer.Controller.GetRows(explorer.Controller.FindRowIndex(readme), 1)[0];

				Assert.IsGreaterThan(0, row.MatchRanges.Count);
				Assert.AreEqual(new MatchRange(0, 1), row.MatchRanges[0]);
			}
		);
	}
}
