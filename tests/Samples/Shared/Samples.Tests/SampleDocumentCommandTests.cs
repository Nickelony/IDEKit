using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.QuickPick;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers what the commands that act on a document answer and refuse, run through the command runner
/// with no window open, so a caller that sees no status line learns what each command did.
/// </summary>
[STATestClass]
public sealed class SampleDocumentCommandTests
{
	private const string Script = "local function greet(name)\n    return name\nend\n\nlocal count = 1\nprint(greet(count))";

	private static Task<CommandRunResult> RunAsync<TArguments>(SampleWorkbench workbench, string id, TArguments arguments) =>
		workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(id, arguments));

	private static Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id) =>
		workbench.Commands.Runner.RunAsync(new CommandRunRequest(id));

	private static TAnswer Read<TAnswer>(CommandRunResult result)
	{
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		return result.ReadValue<TAnswer>() ?? throw new AssertFailedException("The command answered nothing.");
	}

	private static void AssertUnavailable(CommandRunResult result, string reason)
	{
		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
		Assert.Contains(reason, result.Message!);
	}

	[TestMethod]
	public async Task FindInFiles_AnswersTheMatchesOfEveryFile_ReadingAnOpenDocumentFromItsEditor()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.LuaPane().Editor.Document.Insert(0, "-- shout here too\n");

				LocationsReading reading = Read<LocationsReading>(
					await RunAsync(
						workbench,
						SampleCommandIds.FindInFiles,
						new FindInFilesArguments(new SampleSearchOptions("shout", MatchCase: true))
					)
				);

				LocationReading first = reading.Locations.First(location => location.Path == workbench.LuaPane().FilePath);

				Assert.AreEqual(2, reading.FileCount);
				Assert.AreEqual(reading.Locations.Count, reading.Total);
				Assert.IsFalse(reading.Truncated);

				Assert.AreSequenceEqual(
					["lib/util.lua", "sample.lua"],

					reading
						.Locations.Select(location => Path.GetRelativePath(directory.Path, location.Path).Replace('\\', '/'))
						.Distinct()
						.Order(StringComparer.Ordinal)
				);

				Assert.AreEqual(3, first.Offset);
				Assert.AreEqual("shout".Length, first.Length);
				Assert.AreEqual(new SamplePosition(0, 3), first.Start);
				Assert.AreEqual(new SamplePosition(0, 8), first.End);
				Assert.AreEqual("-- shout here too", first.Line);
				Assert.HasCount(reading.Total, workbench.Panels.SearchResults);
			}
		);
	}

	[TestMethod]
	public async Task ReadLocations_AfterTheTextChanged_ReportsThePositionsOfTheTextThatTheSearchRead()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "total\nx total";
				workbench.Tabs.ActivePane = pane;
				workbench.FindAndReplace.Search = new SampleSearchOptions("total");

				workbench.FindAndReplace.FindAll();

				LocationsReading before = SampleQueries.ReadLocations(
					workbench.Panels.SearchResults,
					workbench.Panels.SearchResultLines,
					maxCount: 10
				);

				pane.Editor.Text = "a\n\nb\nc\n";

				LocationsReading after = SampleQueries.ReadLocations(
					workbench.Panels.SearchResults,
					workbench.Panels.SearchResultLines,
					maxCount: 10
				);

				Assert.AreEqual(2, after.Total);
				Assert.AreSequenceEqual(before.Locations, after.Locations);
				Assert.AreSequenceEqual(["total", "x total"], after.Locations.Select(location => location.Line));
				Assert.AreEqual(new SamplePosition(1, 2), after.Locations[1].Start);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task FindInFiles_WithNoSearch_TakesTheSearchOfTheFindAndReplaceWindow()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.FindAndReplace.Search = new SampleSearchOptions("shout", MatchCase: true);

				LocationsReading reading = Read<LocationsReading>(await RunAsync(workbench, SampleCommandIds.FindInFiles));

				Assert.AreEqual(2, reading.FileCount);
			}
		);
	}

	[TestMethod]
	public async Task EveryFindCommand_WithNothingToFind_IsUnavailableAndSaysHowToGiveIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				foreach (
					string id in new[]
					{
						SampleCommandIds.FindNext,
						SampleCommandIds.FindPrevious,
						SampleCommandIds.FindAll,
						SampleCommandIds.FindInFiles,
						SampleCommandIds.ReplaceAll,
						SampleCommandIds.ReplaceInFiles,
					}
				)
				{
					AssertUnavailable(await RunAsync(workbench, id), "search.findText");
				}
			}
		);
	}

	[TestMethod]
	public async Task FindAll_OfADocumentThatIsNotActive_AnswersItsMatchesCutToTheRequestedCount()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "total total total";
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				LocationsReading reading = Read<LocationsReading>(
					await RunAsync(
						workbench,
						SampleCommandIds.FindAll,
						new FindAllArguments(new SampleSearchOptions("total"), pane.FilePath, MaxCount: 2)
					)
				);

				Assert.AreEqual(3, reading.Total);
				Assert.AreEqual(1, reading.FileCount);
				Assert.IsTrue(reading.Truncated);
				Assert.AreSequenceEqual([0, 6], reading.Locations.Select(location => location.Offset));
				Assert.AreEqual("total total total", reading.Locations[0].Line);
				Assert.HasCount(3, workbench.Panels.SearchResults);
			}
		);
	}

	[TestMethod]
	public async Task FindNextAndFindPrevious_SelectTheMatchAndAnswerTheSelection_AndNoMatchIsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				var alpha = new FindArguments(new SampleSearchOptions("alpha"));

				pane.Editor.Text = "alpha beta alpha";
				pane.Editor.CaretOffset = 0;

				SelectionReading first = Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.FindNext, alpha));

				Assert.AreEqual((0, 5), (first.Offset, first.Length));
				Assert.AreEqual("alpha", pane.Editor.SelectedText);

				SelectionReading second = Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.FindNext, alpha));

				Assert.AreEqual(11, second.Offset);

				SelectionReading previous = Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.FindPrevious, alpha));

				Assert.AreEqual(0, previous.Offset);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.FindNext, new FindArguments(new SampleSearchOptions("absent"))),
					"No match for 'absent'"
				);

				Assert.AreEqual(0, pane.Editor.SelectionStart);
			}
		);
	}

	[TestMethod]
	public async Task FindAll_WithAPatternThatBacktracksPastTheTimeout_IsUnavailableAndNotAFailure()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.LuaPane().Editor.Text = new string('a', 60) + "!";

				CommandRunResult result = await RunAsync(
					workbench,
					SampleCommandIds.FindAll,
					new FindAllArguments(new SampleSearchOptions("(a+)+$", UseRegex: true))
				);

				AssertUnavailable(result, "too long");
			}
		);
	}

	[TestMethod]
	public async Task ReplaceAll_ReplacesEveryMatchAsOneUndoStep_AndAnswersTheCountAndTheDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				string onDisk = File.ReadAllText(pane.FilePath);

				pane.Editor.Text = "one two one";
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				ReplacedText replaced = Read<ReplacedText>(
					await RunAsync(
						workbench,
						SampleCommandIds.ReplaceAll,
						new ReplaceAllArguments(new SampleSearchOptions("one"), "1", pane.FilePath)
					)
				);

				Assert.AreEqual("1 two 1", pane.Editor.Text);
				Assert.AreEqual(2, replaced.Replacements);
				Assert.AreEqual(pane.Editor.Text.Length, replaced.TextLength);
				Assert.IsNotNull(replaced.Version);
				Assert.AreEqual(onDisk, File.ReadAllText(pane.FilePath));

				pane.Editor.Undo();

				Assert.AreEqual("one two one", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceAll_WithNoReplacement_TakesTheReplaceTextOfTheWindow_AndNoMatchReplacesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				workbench.FindAndReplace.ReplaceText = "X";
				pane.Editor.Text = "one two one";

				Assert.AreEqual(
					2,

					Read<ReplacedText>(
						await RunAsync(workbench, SampleCommandIds.ReplaceAll, new ReplaceAllArguments(new SampleSearchOptions("one")))
					).Replacements
				);

				Assert.AreEqual("X two X", pane.Editor.Text);

				ReplacedText none = Read<ReplacedText>(
					await RunAsync(workbench, SampleCommandIds.ReplaceAll, new ReplaceAllArguments(new SampleSearchOptions("absent")))
				);

				Assert.AreEqual(0, none.Replacements);
				Assert.AreEqual("X two X", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task TrimWhitespace_OfADocumentThatIsNotActive_AnswersTheDocumentAfterTheChange()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "a  \nb \n";
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				ChangedDocument changed = Read<ChangedDocument>(
					await RunAsync(workbench, SampleCommandIds.TrimWhitespace, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual("a\nb\n", pane.Editor.Text);
				Assert.AreEqual(pane.FilePath, changed.Path);
				Assert.AreEqual(4, changed.TextLength);
				Assert.IsNotNull(changed.Version);
			}
		);
	}

	[TestMethod]
	public async Task Format_WithoutAProvider_TrimsTheTrailingWhitespaceAndAnswersTheDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "print(1)   ";

				ChangedDocument changed = Read<ChangedDocument>(
					await RunAsync(workbench, SampleCommandIds.Format, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual("print(1)", pane.Editor.Text);
				Assert.AreEqual(8, changed.TextLength);
			}
		);
	}

	[TestMethod]
	public async Task Format_WithAProvider_AppliesItsEditsAndAnswersTheDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Session.ReplaceLanguage(
					SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
					{
						Formatting = new FakeFormattingProvider(),
					}
				);

				pane.Editor.Text = "print(1)   \nprint(2)  ";

				ChangedDocument changed = Read<ChangedDocument>(
					await RunAsync(workbench, SampleCommandIds.Format, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual("print(1)\nprint(2)", pane.Editor.Text);
				Assert.AreEqual(pane.Editor.Text.Length, changed.TextLength);
			}
		);
	}

	[TestMethod]
	public async Task OpenLink_OpensTheFileTheRequireNames_AndAtACaretOutsideALinkIsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				SampleDocumentLinks links = pane.Session.Language.Links ?? throw new InvalidOperationException("The Lua pane shows no links.");

				workbench.Tabs.ActivePane = pane;

				string text = pane.Editor.Text;
				int module = text.IndexOf("lib.util", StringComparison.Ordinal);
				string util = Path.Combine(Path.GetDirectoryName(pane.FilePath)!, "lib", "util.lua");

				await SampleTestHost.WaitUntilAsync(() => links.Current.Count == 1, "The links of the require did not arrive.");

				pane.Editor.CaretOffset = 0;

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.OpenLink, new DocumentArguments(pane.FilePath)),
					"No link that can be opened"
				);

				pane.Editor.CaretOffset = module + 2;

				SelectionReading reading = Read<SelectionReading>(
					await RunAsync(workbench, SampleCommandIds.OpenLink, new DocumentArguments(pane.FilePath))
				);

				Assert.IsTrue(SampleDocuments.PathComparer.Equals(util, reading.Path), reading.Path);
				Assert.AreSame(workbench.Tabs.Panes.Find(util), workbench.Tabs.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task CallHierarchy_ListsOneLevelPerRequest_FromTheFirstCallersDownToTheMainChunk()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "local function leaf() end\nlocal function mid()\n  leaf()\nend\nlocal function top()\n  mid()\nend\ntop()";
				pane.Editor.CaretOffset = pane.Editor.Text.IndexOf("leaf", StringComparison.Ordinal);

				HierarchyReading opened = Read<HierarchyReading>(
					await RunAsync(workbench, SampleCommandIds.IncomingCalls, new DocumentArguments(pane.FilePath))
				);

				// The root opens with the callers of the function, and nothing below them is asked for yet.
				Assert.AreSequenceEqual(["leaf", "mid"], [.. opened.Rows.Select(row => row.Name)]);
				Assert.AreSequenceEqual(["expanded", "collapsed"], [.. opened.Rows.Select(row => row.State)]);

				Assert.AreEqual(2, opened.Rows[1].Start.LineIndex, "A caller opens at its first call.");
				Assert.AreEqual(2, workbench.Panels.Hierarchy.Count);
				Assert.StartsWith("   [+] mid", workbench.Panels.Hierarchy[1].Text);

				HierarchyReading second = Read<HierarchyReading>(
					await RunAsync(workbench, SampleCommandIds.ToggleHierarchyRow, new ToggleHierarchyArguments(1))
				);

				Assert.AreSequenceEqual(["leaf", "mid", "top"], [.. second.Rows.Select(row => row.Name)]);
				Assert.AreSequenceEqual([0, 1, 2], [.. second.Rows.Select(row => row.Depth)]);

				HierarchyReading third = Read<HierarchyReading>(
					await RunAsync(workbench, SampleCommandIds.ToggleHierarchyRow, new ToggleHierarchyArguments(2))
				);

				Assert.AreEqual("(main chunk)", third.Rows[3].Name);

				Assert.AreEqual(
					"collapsed",
					third.Rows[3].State,
					"The main chunk is listed, and its own callers are asked for only when a person expands it."
				);

				HierarchyReading collapsed = Read<HierarchyReading>(
					await RunAsync(workbench, SampleCommandIds.ToggleHierarchyRow, new ToggleHierarchyArguments(1))
				);

				Assert.AreSequenceEqual(["leaf", "mid"], [.. collapsed.Rows.Select(row => row.Name)]);
				Assert.AreSequenceEqual(["expanded", "collapsed"], [.. collapsed.Rows.Select(row => row.State)]);
			}
		);
	}

	[TestMethod]
	public async Task OutgoingCalls_ListTheCalleesOfTheFunction_AndRefuseACaretOutsideAFunctionAndARowThatDoesNotExist()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "local function leaf() end\nlocal function mid()\n  leaf()\nend\nprint(1)";

				pane.Editor.CaretOffset = pane.Editor.Text.Length;

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.OutgoingCalls, new DocumentArguments(pane.FilePath)),
					"No function was found"
				);

				pane.Editor.CaretOffset = pane.Editor.Text.IndexOf("mid", StringComparison.Ordinal);

				HierarchyReading opened = Read<HierarchyReading>(
					await RunAsync(workbench, SampleCommandIds.OutgoingCalls, new DocumentArguments(pane.FilePath))
				);

				Assert.AreSequenceEqual(["mid", "leaf"], [.. opened.Rows.Select(row => row.Name)]);
				Assert.AreEqual(2, opened.Rows[1].Start.LineIndex);

				AssertUnavailable(await RunAsync(workbench, SampleCommandIds.ToggleHierarchyRow, new ToggleHierarchyArguments(9)), "no row 9");
			}
		);
	}

	[TestMethod]
	public async Task ChangeColor_ListsTheWaysToWriteTheColorAtTheCaretInTheQuickPick_AndWritesTheOneTheUserAccepts()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "local c = \"#ff8000\"\nprint(c)";

				SampleColors colors = pane.Session.Language.Colors ?? throw new InvalidOperationException("The Lua pane shows no colors.");

				await SampleTestHost.WaitUntilAsync(() => colors.Current is [{ Range.Offset: 11 }], "The color of the string did not arrive.");

				pane.Editor.CaretOffset = 0;

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ChangeColor, new ChangeColorArguments(pane.FilePath)),
					"is not in a color"
				);

				pane.Editor.CaretOffset = 13;

				ColorReading opened = Read<ColorReading>(
					await RunAsync(workbench, SampleCommandIds.ChangeColor, new ChangeColorArguments(pane.FilePath))
				);

				Assert.AreEqual("#ff8000", opened.Text);
				Assert.AreEqual(11, opened.Offset);
				Assert.IsFalse(opened.Applied);
				Assert.AreSequenceEqual(["#ff8000", "rgb(255, 128, 0)"], opened.Presentations);

				QuickPickController quickPick = workbench.Commands.QuickPick.Controller;

				Assert.AreEqual("~", quickPick.State.Text);

				int row = quickPick.State.Rows.ToList().FindIndex(candidate => candidate.Item is QuickPickItem { Label: "rgb(255, 128, 0)" });

				Assert.IsTrue(quickPick.SetActiveRow(row));
				Assert.IsTrue(await quickPick.AcceptAsync());

				Assert.AreEqual("local c = \"rgb(255, 128, 0)\"\nprint(c)", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ChangeColor_WithAPresentationIndex_WritesItAsOneUndoStep_AndRefusesAnIndexThatDoesNotExist()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "local c = \"#ff8800cc\"\nprint(c)";

				SampleColors colors = pane.Session.Language.Colors ?? throw new InvalidOperationException("The Lua pane shows no colors.");

				await SampleTestHost.WaitUntilAsync(() => colors.Current is [{ Range.Offset: 11 }], "The color of the string did not arrive.");

				pane.Editor.CaretOffset = 12;

				Assert.AreEqual(
					CommandRunOutcome.InvalidArguments,
					(await RunAsync(workbench, SampleCommandIds.ChangeColor, new ChangeColorArguments(pane.FilePath, Presentation: 9))).Outcome
				);

				pane.Editor.CaretOffset = 12;

				ColorReading written = Read<ColorReading>(
					await RunAsync(workbench, SampleCommandIds.ChangeColor, new ChangeColorArguments(pane.FilePath, Presentation: 1))
				);

				Assert.IsTrue(written.Applied);
				Assert.AreEqual("local c = \"rgba(255, 136, 0, 0.80)\"\nprint(c)", pane.Editor.Text);

				pane.Editor.Undo();

				Assert.AreEqual("local c = \"#ff8800cc\"\nprint(c)", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ChangeColor_ForADocumentWithoutAColorProvider_IsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Session.ReplaceLanguage(SampleLanguageFeatures.None);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ChangeColor, new ChangeColorArguments(pane.FilePath)),
					"No language provider answers colors"
				);
			}
		);
	}

	[TestMethod]
	public async Task ToggleHierarchyRow_WithoutAnOpenHierarchy_IsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ToggleHierarchyRow, new ToggleHierarchyArguments(0)),
					"No hierarchy is open"
				)
		);
	}

	[TestMethod]
	public async Task ExpandSelection_GrowsAlongTheRangesOfTheProvider_ShrinkGoesBack_AndWithoutAProviderBothAreUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = Script;
				pane.Editor.CaretOffset = Script.IndexOf("count", StringComparison.Ordinal) + 2;

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ExpandSelection, new DocumentArguments(pane.FilePath)),
					"No language server answers selection ranges"
				);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ShrinkSelection, new DocumentArguments(pane.FilePath)),
					"No language server answers selection ranges"
				);

				int word = Script.IndexOf("count", StringComparison.Ordinal);
				int line = Script.IndexOf("local count", StringComparison.Ordinal);

				pane.Session.ReplaceLanguage(
					SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
					{
						SelectionRanges = new FakeSelectionRangeProvider(new TextRange(word, 5), new TextRange(line, "local count = 1".Length)),
					}
				);

				pane.Editor.CaretOffset = word + 2;

				SelectionReading grown = Read<SelectionReading>(
					await RunAsync(workbench, SampleCommandIds.ExpandSelection, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual(word, pane.Editor.SelectionStart);
				Assert.AreEqual(5, pane.Editor.SelectionLength);
				Assert.AreEqual(pane.FilePath, grown.Path);

				Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.ExpandSelection, new DocumentArguments(pane.FilePath)));
				Assert.AreEqual("local count = 1".Length, pane.Editor.SelectionLength);

				Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.ShrinkSelection, new DocumentArguments(pane.FilePath)));
				Assert.AreEqual(5, pane.Editor.SelectionLength);

				Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.ShrinkSelection, new DocumentArguments(pane.FilePath)));
				Assert.AreEqual(0, pane.Editor.SelectionLength);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ShrinkSelection, new DocumentArguments(pane.FilePath)),
					"no expansion to undo"
				);
			}
		);
	}

	[TestMethod]
	public async Task FormatSelection_WithAProviderAndASelection_FormatsOnlyTheSelectedLines()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				// Without a language server the command is unavailable.
				pane.Editor.Text = "print(1)   \nprint(2)  \nprint(3)   ";
				pane.Editor.Select(0, 3);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.FormatSelection, new DocumentArguments(pane.FilePath)),
					"No language server formats a range"
				);

				var provider = new FakePartialFormattingProvider();

				pane.Session.ReplaceLanguage(SampleLanguageFeatures.CreateLua(openDocuments: () => []) with { RangeFormatting = provider });

				// Nothing selected is unavailable too.
				pane.Editor.Select(5, 0);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.FormatSelection, new DocumentArguments(pane.FilePath)),
					"Select the text"
				);

				// The selection spans the second line only.
				pane.Editor.Select(12, 5);

				ChangedDocument changed = Read<ChangedDocument>(
					await RunAsync(workbench, SampleCommandIds.FormatSelection, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual("print(1)   \nprint(2)\nprint(3)   ", pane.Editor.Text);
				Assert.AreEqual(pane.Editor.Text.Length, changed.TextLength);
				Assert.AreEqual(new TextRange(12, 5), provider.LastRangeRequest?.Range);
			}
		);
	}

	[TestMethod]
	public async Task Format_WhoseEditsOverlap_IsUnavailableAndLeavesTheText()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				var overlapping = new WorkspaceEdit([
					new TextDocumentEdit(
						TestDocumentUris.Of(pane.FilePath),
						[new TextEdit(new(new(0, 0), new(0, 5)), "a"), new TextEdit(new(new(0, 3), new(0, 8)), "b")]
					),
				]);

				pane.Session.ReplaceLanguage(
					SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
					{
						Formatting = new StubFormattingProvider(overlapping),
					}
				);

				pane.Editor.Text = "print(1)   ";

				AssertUnavailable(await RunAsync(workbench, SampleCommandIds.Format, new DocumentArguments(pane.FilePath)), "none was applied");
				Assert.AreEqual("print(1)   ", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ToggleComment_AnswersTheDocument_AndADocumentWithoutLineCommentsIsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "print(1)";
				pane.Editor.CaretOffset = 0;

				ChangedDocument changed = Read<ChangedDocument>(
					await RunAsync(workbench, SampleCommandIds.ToggleComment, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual("-- print(1)", pane.Editor.Text);
				Assert.AreEqual(pane.Editor.Text.Length, changed.TextLength);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ToggleComment, new DocumentArguments(workbench.SettingsPane().FilePath)),
					"has no line comments"
				);
			}
		);
	}

	[TestMethod]
	public async Task ToggleBlockComment_WrapsTheSelectionInTheBlockCommentOfTheLanguage()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "print(1)";
				pane.Editor.Select(0, pane.Editor.Text.Length);

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.ToggleBlockComment, new DocumentArguments(pane.FilePath)));

				Assert.AreEqual("--[[ print(1) ]]", pane.Editor.Text);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.ToggleBlockComment, new DocumentArguments(workbench.SettingsPane().FilePath)),
					"has no line comments"
				);
			}
		);
	}

	[TestMethod]
	public async Task AQuote_ClosesInCode_AndStaysOpenInAComment()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "x = ";
				pane.Editor.CaretOffset = pane.Editor.Text.Length;

				pane.Editor.TextArea.PerformTextInput("'");

				Assert.AreEqual("x = ''", pane.Editor.Text);

				pane.Editor.Text = "-- a ";
				pane.Editor.CaretOffset = pane.Editor.Text.Length;

				pane.Editor.TextArea.PerformTextInput("'");

				Assert.AreEqual("-- a '", pane.Editor.Text);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task EnterAfterACommentLine_ContinuesTheComment()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "-- note";
				pane.Editor.CaretOffset = pane.Editor.Text.Length;

				pane.Editor.TextArea.PerformTextInput("\n");

				Assert.EndsWith(Environment.NewLine + "-- ", pane.Editor.Text);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheLineCommands_ChangeTheLinesOfTheCaretAndAnswerTheDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				var arguments = new DocumentArguments(pane.FilePath);

				pane.Editor.Text = "a\nb\nc";
				pane.Editor.CaretOffset = 2;

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.MoveLinesDown, arguments));
				Assert.AreEqual("a\nc\nb", pane.Editor.Text);

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.MoveLinesUp, arguments));
				Assert.AreEqual("a\nb\nc", pane.Editor.Text);

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.DuplicateLinesDown, arguments));
				Assert.AreEqual("a\nb\nb\nc", pane.Editor.Text);

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.DuplicateLinesUp, arguments));
				Assert.AreEqual("a\nb\nb\nb\nc", pane.Editor.Text);

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.DeleteLines, arguments));
				Assert.AreEqual("a\nb\nb\nc", pane.Editor.Text);

				pane.Editor.CaretOffset = 0;

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.JoinLines, arguments));
				Assert.AreEqual("a b\nb\nc", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ConvertIndentationToTabs_AnswersTheDocumentAfterTheChange()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "function f()\n    x()\nend\n";

				ChangedDocument changed = Read<ChangedDocument>(
					await RunAsync(workbench, SampleCommandIds.ConvertIndentationToTabs, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual("function f()\n\tx()\nend\n", pane.Editor.Text);
				Assert.AreEqual(pane.Editor.Text.Length, changed.TextLength);
			}
		);
	}

	[TestMethod]
	public async Task Revert_DropsTheUnsavedChangesAndAnswersTheDocumentAsItIsOnDisk()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				string onDisk = File.ReadAllText(pane.FilePath);

				pane.Editor.Text = "typed";
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				ChangedDocument changed = Read<ChangedDocument>(
					await RunAsync(workbench, SampleCommandIds.Revert, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual(onDisk, pane.Editor.Text);
				Assert.AreEqual(onDisk.Length, changed.TextLength);
				Assert.IsFalse(pane.View.IsDirty);
			}
		);
	}

	[TestMethod]
	public async Task CloseTab_OfACleanTab_ClosesItAndAnswersTheTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.SettingsPane();

				ClosedFile closed = Read<ClosedFile>(await RunAsync(workbench, SampleCommandIds.CloseTab, new DocumentArguments(pane.FilePath)));

				Assert.AreEqual(pane.FilePath, closed.Path);
				Assert.AreEqual("settings.json", closed.Title);
				Assert.DoesNotContain(pane, workbench.Tabs.Panes);
			}
		);
	}

	[TestMethod]
	public async Task CloseTab_WhoseQuestionIsCanceled_IsUnavailableAndKeepsTheTabAndItsChanges()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "typed";
				workbench.Persister.DecideSaveAsync = _ => Task.FromResult(SampleSaveDecision.Cancel);

				AssertUnavailable(await RunAsync(workbench, SampleCommandIds.CloseTab, new DocumentArguments(pane.FilePath)), "stays open");

				Assert.Contains(pane, workbench.Tabs.Panes);
				Assert.AreEqual("typed", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task CloseTab_WhoseSaveFails_IsUnavailableWithTheFailureAndKeepsTheTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "typed";
				workbench.Persister.DecideSaveAsync = _ => Task.FromResult(SampleSaveDecision.Save);

				File.SetAttributes(pane.FilePath, FileAttributes.ReadOnly);

				try
				{
					AssertUnavailable(await RunAsync(workbench, SampleCommandIds.CloseTab, new DocumentArguments(pane.FilePath)), "Could not save");
					Assert.Contains(pane, workbench.Tabs.Panes);
				}
				finally
				{
					File.SetAttributes(pane.FilePath, FileAttributes.Normal);
				}
			}
		);
	}

	[TestMethod]
	public async Task GoToDefinition_InThisDocument_AnswersTheSelectionWhereTheCaretIs_AndNoDefinitionIsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = Script;
				pane.Editor.CaretOffset = Script.LastIndexOf("greet", StringComparison.Ordinal) + 2;
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				SelectionReading moved = Read<SelectionReading>(
					await RunAsync(workbench, SampleCommandIds.GoToDefinition, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual(pane.FilePath, moved.Path);
				Assert.AreEqual(Script.IndexOf("greet", StringComparison.Ordinal), moved.CaretOffset);

				pane.Editor.CaretOffset = Script.IndexOf("print", StringComparison.Ordinal) + 1;

				AssertUnavailable(await RunAsync(workbench, SampleCommandIds.GoToDefinition, new DocumentArguments(pane.FilePath)), "No definition");
			}
		);
	}

	[TestMethod]
	public async Task GoToTypeDefinition_AndGoToDeclaration_MoveTheCaret_AndWithoutAProviderAreUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				pane.Editor.Text = Script;

				// The in-process provider of the sample language answers neither request.
				pane.Editor.CaretOffset = Script.LastIndexOf("greet", StringComparison.Ordinal) + 2;

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.GoToTypeDefinition, new DocumentArguments(pane.FilePath)),
					"No type definition"
				);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.GoToDeclaration, new DocumentArguments(pane.FilePath)),
					"No declaration"
				);

				// A location of line 5, column 7 (one-based) is where `count` is declared.
				var location = new DefinitionLocation(new(new(4, 6), new(4, 11)));

				pane.Session.ReplaceLanguage(
					SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
					{
						TypeDefinitions = new StubRelatedDefinitionProvider(single: location),
						Declarations = new StubRelatedDefinitionProvider(single: location),
					}
				);

				workbench.Tabs.ActivePane = pane;

				SelectionReading moved = Read<SelectionReading>(
					await RunAsync(workbench, SampleCommandIds.GoToTypeDefinition, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual(Script.IndexOf("count", StringComparison.Ordinal), moved.CaretOffset);

				pane.Editor.CaretOffset = 0;

				moved = Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.GoToDeclaration, new DocumentArguments(pane.FilePath)));

				Assert.AreEqual(Script.IndexOf("count", StringComparison.Ordinal), moved.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task GoToImplementation_OneLocationMovesTheCaret_SeveralFillTheReferencesPanel_NoneIsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = Script;
				pane.Editor.CaretOffset = 0;

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.GoToImplementation, new FindReferencesArguments(pane.FilePath)),
					"No implementation"
				);

				var first = new DefinitionLocation(new(new(4, 6), new(4, 11)));
				var second = new DefinitionLocation(new(new(5, 6), new(5, 11)));

				pane.Session.ReplaceLanguage(
					SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
					{
						Implementations = new StubRelatedDefinitionProvider(many: [first]),
					}
				);

				workbench.Tabs.ActivePane = pane;

				LocationsReading one = Read<LocationsReading>(
					await RunAsync(workbench, SampleCommandIds.GoToImplementation, new FindReferencesArguments(pane.FilePath))
				);

				Assert.AreEqual(1, one.Total);
				Assert.AreEqual(Script.IndexOf("count", StringComparison.Ordinal), pane.Editor.CaretOffset);

				pane.Editor.CaretOffset = 0;

				pane.Session.ReplaceLanguage(
					SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
					{
						Implementations = new StubRelatedDefinitionProvider(many: [first, second]),
					}
				);

				LocationsReading both = Read<LocationsReading>(
					await RunAsync(workbench, SampleCommandIds.GoToImplementation, new FindReferencesArguments(pane.FilePath))
				);

				Assert.AreEqual(2, both.Total);
				Assert.AreEqual(0, pane.Editor.CaretOffset, "Several implementations leave the caret where it is.");
			}
		);
	}

	[TestMethod]
	public async Task GoToDefinition_IntoAnotherDocument_AnswersTheSelectionOfThatDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");

				var location = new DefinitionLocation(new(new(1, 6), new(1, 10)), documentUri: TestDocumentUris.Of(utilPath));

				await workbench.Tabs.OpenAsync(utilPath, activate: false);

				pane.Session.ReplaceLanguage(
					SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
					{
						Definitions = new StubDefinitionProvider(location),
					}
				);

				workbench.Tabs.ActivePane = pane;

				SelectionReading moved = Read<SelectionReading>(
					await RunAsync(workbench, SampleCommandIds.GoToDefinition, new DocumentArguments(pane.FilePath))
				);

				SamplePane util = workbench.Tabs.Panes.Single(candidate => candidate.FilePath == utilPath);

				Assert.AreEqual(utilPath, moved.Path);
				Assert.AreEqual(util.Editor.CaretOffset, moved.CaretOffset);
				Assert.AreSame(util, workbench.Tabs.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task FindReferences_AnswersEveryReferenceWithItsPositionAndLine()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = Script;
				pane.Editor.CaretOffset = Script.IndexOf("count", StringComparison.Ordinal);

				LocationsReading all = Read<LocationsReading>(
					await RunAsync(workbench, SampleCommandIds.FindReferences, new FindReferencesArguments(pane.FilePath))
				);

				Assert.AreEqual(2, all.Total);
				Assert.AreEqual(1, all.FileCount);
				Assert.AreEqual(new SamplePosition(5, 12), all.Locations[1].Start);
				Assert.AreEqual("print(greet(count))", all.Locations[1].Line);
				Assert.HasCount(2, workbench.Panels.References);

				LocationsReading cut = Read<LocationsReading>(
					await RunAsync(workbench, SampleCommandIds.FindReferences, new FindReferencesArguments(pane.FilePath, MaxCount: 1))
				);

				Assert.AreEqual(2, cut.Total);
				Assert.IsTrue(cut.Truncated);
				Assert.HasCount(1, cut.Locations);
			}
		);
	}

	[TestMethod]
	public async Task FindReferences_LeavesOutTheMentionsOfTheNameInCommentsAndStrings()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				const string text = "function greet(name) return name end\n-- greet is called below\nprint(greet(\"greet\"))\n";

				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = text;
				pane.Editor.CaretOffset = text.IndexOf("greet", StringComparison.Ordinal);

				LocationsReading all = Read<LocationsReading>(
					await RunAsync(workbench, SampleCommandIds.FindReferences, new FindReferencesArguments(pane.FilePath))
				);

				// The declaration and the call are references; the comment and the string only repeat the word.
				Assert.AreEqual(2, all.Total);
			}
		);
	}

	[TestMethod]
	public async Task NextProblem_SelectsTheProblemsInTurnAndAnswersTheSelection_AndADocumentWithoutProblemsIsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "-- TODO first\nprnt(1)";
				pane.Editor.CaretOffset = 0;
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				await SampleTestHost.WaitUntilAsync(
					() => pane.Session.Language.Diagnostics?.Current.Any(diagnostic => diagnostic.Range.Offset == 14) == true,
					"The diagnostics did not arrive."
				);

				SelectionReading first = Read<SelectionReading>(
					await RunAsync(workbench, SampleCommandIds.NextProblem, new DocumentArguments(pane.FilePath))
				);

				SelectionReading second = Read<SelectionReading>(
					await RunAsync(workbench, SampleCommandIds.NextProblem, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual("TODO", first.Text);
				Assert.AreEqual("prnt", second.Text);
				Assert.AreEqual(14, second.Offset);

				string plain = Path.Combine(directory.Path, "plain.txt");

				await File.WriteAllTextAsync(plain, "nothing to report\n");
				await workbench.Tabs.OpenAsync(plain);

				AssertUnavailable(await RunAsync(workbench, SampleCommandIds.NextProblem, new DocumentArguments(plain)), "has no problems");
			}
		);
	}

	[TestMethod]
	public async Task Split_OfADocumentThatIsNotActive_AnswersTheNewTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = workbench.SettingsPane();

				OpenedFile opened = Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.Split, new DocumentArguments(pane.FilePath)));

				Assert.AreEqual(pane.FilePath, opened.Path);
				Assert.AreEqual("sample.lua (2)", opened.Title);
				Assert.AreEqual(opened.Title, workbench.Tabs.ActivePane?.Title);
			}
		);
	}

	[TestMethod]
	public async Task Preview_OfAMarkdownDocument_AnswersTheTab_AndAnyOtherDocumentIsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane readme = await workbench.Tabs.OpenAsync(workbench.Files.ReadmePath);

				OpenedFile opened = Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.Preview, new DocumentArguments(readme.FilePath)));

				Assert.AreEqual(readme.FilePath, opened.Path);
				Assert.AreEqual("Preview README.md", opened.Title);
				Assert.HasCount(1, workbench.Tabs.Previews);

				AssertUnavailable(
					await RunAsync(workbench, SampleCommandIds.Preview, new DocumentArguments(workbench.LuaPane().FilePath)),
					"only a Markdown file has a preview"
				);

				Assert.HasCount(1, workbench.Tabs.Previews);
			}
		);
	}

	[TestMethod]
	public async Task EveryCommandOfADocument_WithNoTabOpen_IsUnavailableWithTheReason()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				foreach (SamplePane pane in workbench.Tabs.Panes.ToArray())
					await workbench.Persister.CloseAsync(pane);

				var search = new SampleSearchOptions("x");
				var onTheActiveDocument = new DocumentArguments();

				(string Id, Task<CommandRunResult> Run)[] runs =
				[
					(SampleCommandIds.Revert, RunAsync(workbench, SampleCommandIds.Revert, onTheActiveDocument)),
					(SampleCommandIds.CloseTab, RunAsync(workbench, SampleCommandIds.CloseTab, onTheActiveDocument)),
					(SampleCommandIds.ToggleComment, RunAsync(workbench, SampleCommandIds.ToggleComment, onTheActiveDocument)),
					(SampleCommandIds.TrimWhitespace, RunAsync(workbench, SampleCommandIds.TrimWhitespace, onTheActiveDocument)),
					(SampleCommandIds.Format, RunAsync(workbench, SampleCommandIds.Format, onTheActiveDocument)),

					(
						SampleCommandIds.ConvertIndentationToSpaces,
						RunAsync(workbench, SampleCommandIds.ConvertIndentationToSpaces, onTheActiveDocument)
					),

					(SampleCommandIds.ConvertIndentationToTabs, RunAsync(workbench, SampleCommandIds.ConvertIndentationToTabs, onTheActiveDocument)),
					(SampleCommandIds.ReindentSpaces, RunAsync(workbench, SampleCommandIds.ReindentSpaces, onTheActiveDocument)),
					(SampleCommandIds.FindNext, RunAsync(workbench, SampleCommandIds.FindNext, new FindArguments(search))),
					(SampleCommandIds.FindPrevious, RunAsync(workbench, SampleCommandIds.FindPrevious, new FindArguments(search))),
					(SampleCommandIds.FindAll, RunAsync(workbench, SampleCommandIds.FindAll, new FindAllArguments(search))),
					(SampleCommandIds.ReplaceAll, RunAsync(workbench, SampleCommandIds.ReplaceAll, new ReplaceAllArguments(search, "y"))),
					(SampleCommandIds.GoToDefinition, RunAsync(workbench, SampleCommandIds.GoToDefinition, onTheActiveDocument)),
					(SampleCommandIds.FindReferences, RunAsync(workbench, SampleCommandIds.FindReferences, new FindReferencesArguments())),
					(SampleCommandIds.NextProblem, RunAsync(workbench, SampleCommandIds.NextProblem, onTheActiveDocument)),
					(SampleCommandIds.Split, RunAsync(workbench, SampleCommandIds.Split, onTheActiveDocument)),
					(SampleCommandIds.Preview, RunAsync(workbench, SampleCommandIds.Preview, onTheActiveDocument)),
				];

				foreach ((string id, Task<CommandRunResult> run) in runs)
				{
					CommandRunResult result = await run;

					Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, id);
					Assert.AreEqual("Open a document first.", result.Message, id);
				}
			}
		);
	}
}
