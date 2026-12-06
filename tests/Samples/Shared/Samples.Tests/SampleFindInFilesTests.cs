using System.IO;
using Nickelony.Testing;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.FileSearch;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the search and the replacement over the files of the open folder: the rows of the panel,
/// the filters and the document store.
/// </summary>
[STATestClass]
public sealed class SampleFindInFilesTests
{
	private static string RelativeTo(TemporaryFolder directory, string path) => Path.GetRelativePath(directory.Path, path).Replace('\\', '/');

	private static async Task<TAnswer> RunAsync<TArguments, TAnswer>(SampleWorkbench workbench, string id, TArguments arguments)
	{
		CommandRunResult result = await workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(id, arguments));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);

		return result.ReadValue<TAnswer>() ?? throw new AssertFailedException("The command answered nothing.");
	}

	[TestMethod]
	public async Task FindInFiles_ListsAHeaderForEachFileWithItsMatchCountAboveItsMatches()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.FindAndReplace.Search = new SampleSearchOptions("shout", MatchCase: true);

				await workbench.FindAndReplace.FindInFilesAsync();

				string[] headers = [.. workbench.Panels.SearchRows.Where(row => !row.Text.StartsWith(' ')).Select(row => row.Text)];

				Assert.AreSequenceEqual(["lib/util.lua  (3)", "sample.lua  (1)"], headers);
				Assert.HasCount(4, workbench.Panels.SearchResults);

				// A header sits above its matches, and a click on either opens the file.
				Assert.AreEqual(6, workbench.Panels.SearchRows.Count);
				Assert.StartsWith("    ", workbench.Panels.SearchRows[1].Text);
				Assert.AreEqual(workbench.Panels.SearchRows[0].DocumentId, workbench.Panels.SearchRows[1].DocumentId);
			}
		);
	}

	[TestMethod]
	public async Task FindInFiles_AnIncludeGlob_SearchesOnlyTheFilesThatMatchIt()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				LocationsReading reading = await RunAsync<FindInFilesArguments, LocationsReading>(
					workbench,
					SampleCommandIds.FindInFiles,
					new FindInFilesArguments(new SampleSearchOptions("shout", MatchCase: true), Include: ["lib"])
				);

				Assert.AreSequenceEqual(["lib/util.lua"], reading.Locations.Select(location => RelativeTo(directory, location.Path)).Distinct());
			}
		);
	}

	[TestMethod]
	public async Task FindInFiles_AnExcludeGlobAndABinaryFile_StayOutOfTheResults()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				File.WriteAllBytes(Path.Combine(directory.Path, "image.dat"), [.. "shout"u8.ToArray(), 0, 1, 2]);

				LocationsReading reading = await RunAsync<FindInFilesArguments, LocationsReading>(
					workbench,
					SampleCommandIds.FindInFiles,
					new FindInFilesArguments(new SampleSearchOptions("shout", MatchCase: true), Exclude: ["lib"])
				);

				Assert.AreSequenceEqual(["sample.lua"], reading.Locations.Select(location => RelativeTo(directory, location.Path)).Distinct());
			}
		);
	}

	[TestMethod]
	public async Task FindInFiles_ARegularExpressionThatDoesNotParse_IsUnavailableWithTheReason()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				CommandRunResult result = await workbench.Commands.Runner.RunAsync(
					CommandRunRequest.Create(SampleCommandIds.FindInFiles, new FindInFilesArguments(new SampleSearchOptions("(", UseRegex: true)))
				);

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
				Assert.Contains("not valid", result.Message!);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceInFiles_AFileThatAMatchAttemptTimedOutIn_IsRefusedAndChangesNothing()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string slowPath = Path.Combine(directory.Path, "slow.txt");
				string closedPath = Path.Combine(directory.Path, "lib", "util.lua");
				string closedOriginal = File.ReadAllText(closedPath);

				// A pattern that backtracks without end on this text, so the match attempt runs past its time limit.
				File.WriteAllText(slowPath, new string('a', 40_000) + "!");

				CommandRunResult result = await workbench.Commands.Runner.RunAsync(
					CommandRunRequest.Create(
						SampleCommandIds.ReplaceInFiles,
						new ReplaceInFilesArguments(new SampleSearchOptions("(a+)+$", UseRegex: true), ReplacementText: "b", Include: ["slow.txt", "lib"])
					)
				);

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
				Assert.Contains("time limit", result.Message!);
				Assert.AreEqual(closedOriginal, File.ReadAllText(closedPath));
				Assert.StartsWith("aaaa", File.ReadAllText(slowPath));
			}
		);
	}

	[TestMethod]
	public async Task ReplaceInFiles_ChangesAnOpenDocumentInItsEditorAsOneUndoStepAndSavesAFileNoTabShows()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				string original = pane.Editor.Text;
				string closedPath = Path.Combine(directory.Path, "lib", "util.lua");
				string closedOriginal = File.ReadAllText(closedPath);

				ReplacedInFiles replaced = await RunAsync<ReplaceInFilesArguments, ReplacedInFiles>(
					workbench,
					SampleCommandIds.ReplaceInFiles,
					new ReplaceInFilesArguments(new SampleSearchOptions("shout", MatchCase: true), ReplacementText: "yell")
				);

				Assert.AreEqual(2, replaced.FileCount);
				Assert.AreEqual(4, replaced.Replacements);

				// The tab changed in its editor and stays unsaved, so the file on disk still holds the old text.
				Assert.DoesNotContain("shout", pane.Editor.Text);
				Assert.Contains("yell", pane.Editor.Text);
				Assert.AreEqual(original, File.ReadAllText(pane.FilePath));

				// No tab shows the other file, so the replacement saved it.
				Assert.AreEqual(closedOriginal.Replace("shout", "yell", StringComparison.Ordinal), File.ReadAllText(closedPath));

				// The step spans the saved file as well, and its check reads that file, so the gesture finishes after it returns.
				Assert.IsTrue(pane.Editor.Undo());

				await SampleTestHost.WaitUntilAsync(() => pane.Editor.Text == original, "The undo did not restore the text of the open document.");
			}
		);
	}

	[TestMethod]
	public async Task ReplaceInFiles_AUnsavedChangeOfAnOpenDocument_IsSearchedAndReplacedNotTheFile()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "typed shout\nonly in the editor shout";

				ReplacedInFiles replaced = await RunAsync<ReplaceInFilesArguments, ReplacedInFiles>(
					workbench,
					SampleCommandIds.ReplaceInFiles,
					new ReplaceInFilesArguments(new SampleSearchOptions("shout", MatchCase: true), ReplacementText: "yell", Include: ["sample.lua"])
				);

				Assert.AreEqual(1, replaced.FileCount);
				Assert.AreEqual(2, replaced.Replacements);
				Assert.AreEqual("typed yell\nonly in the editor yell", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceInFiles_FromTheFindBar_AsksFirstAndAnswerNoChangesNothing()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string closedPath = Path.Combine(directory.Path, "lib", "util.lua");
				string closedOriginal = File.ReadAllText(closedPath);

				(int Files, int Matches)? asked = null;

				workbench.FindAndReplace.Search = new SampleSearchOptions("shout", MatchCase: true);
				workbench.FindAndReplace.ReplaceText = "yell";

				workbench.FindAndReplace.ConfirmReplaceInFilesAsync = (files, matches) =>
				{
					asked = (files, matches);
					return Task.FromResult(false);
				};

				await workbench.FindAndReplace.ReplaceInFilesAsync();

				Assert.AreEqual((2, 4), asked);
				Assert.AreEqual(closedOriginal, File.ReadAllText(closedPath));
				Assert.Contains("shout", workbench.LuaPane().Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceInFiles_ASearchThatStoppedAtItsLimit_RefusesAndChangesNothing()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				// One match more than the default limit of a search, so the search stops before it has listed every match.
				string path = Path.Combine(directory.Path, "many.txt");
				string original = string.Concat(Enumerable.Repeat("x ", new FileSearchQuery("x").MaxMatches + 1));

				File.WriteAllText(path, original);

				CommandRunResult result = await workbench.Commands.Runner.RunAsync(
					CommandRunRequest.Create(
						SampleCommandIds.ReplaceInFiles,
						new ReplaceInFilesArguments(new SampleSearchOptions("x", MatchCase: true), ReplacementText: "y", Include: ["many.txt"])
					)
				);

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.Contains("stopped at its limit", result.Message ?? string.Empty);
				Assert.AreEqual(original, File.ReadAllText(path));
			}
		);
	}

	[TestMethod]
	public async Task ReplaceInFiles_ARegularExpression_ExpandsItsGroupsInEachFile()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "util.shout(a)\nutil.shout(b)";

				await RunAsync<ReplaceInFilesArguments, ReplacedInFiles>(
					workbench,
					SampleCommandIds.ReplaceInFiles,

					new ReplaceInFilesArguments(
						new SampleSearchOptions(@"util\.shout\((\w)\)", UseRegex: true),
						ReplacementText: "util.yell($1, $1)",
						Include: ["sample.lua"]
					)
				);

				Assert.AreEqual("util.yell(a, a)\nutil.yell(b, b)", pane.Editor.Text);
			}
		);
	}
}
