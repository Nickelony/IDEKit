using System.IO;
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Surface;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the tabs and groups of the editor area, run through the commands of the workbench: the pinned tabs,
/// the close rules, the splits, the order of use and the places of the navigation history across groups.
/// </summary>
[STATestClass]
public sealed class SampleTabGroupTests
{
	private static Task<CommandRunResult> RunAsync<TArguments>(SampleWorkbench workbench, string id, TArguments arguments) =>
		workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(id, arguments));

	private static Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id) =>
		workbench.Commands.Runner.RunAsync(new CommandRunRequest(id));

	private static TAnswer Read<TAnswer>(CommandRunResult result)
	{
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		return result.ReadValue<TAnswer>() ?? throw new AssertFailedException("The command answered nothing.");
	}

	private static string[] Titles(SampleWorkbench workbench) => [.. workbench.Tabs.OrderedPanes.Select(pane => pane.Title)];

	private static async Task<SamplePane> OpenDirtyAsync(SampleWorkbench workbench, TemporaryDirectory directory, string name)
	{
		string path = Path.Combine(directory.Path, name);

		await File.WriteAllTextAsync(path, "saved\n");

		SamplePane pane = await workbench.Tabs.OpenAsync(path);

		pane.Editor.Text = "typed\n";

		return pane;
	}

	[TestMethod]
	public async Task PinTab_MovesTheTabBeforeTheOthers_AndTheCloseRulesLeaveItOpen()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane readme = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				Assert.AreSequenceEqual(["sample.lua", "settings.json", "README.md"], Titles(workbench));

				OpenedFile pinned = Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.PinTab, new DocumentArguments(readme.FilePath)));

				Assert.AreEqual("README.md", pinned.Title);
				Assert.AreSequenceEqual(["README.md", "sample.lua", "settings.json"], Titles(workbench));

				ClosedFiles closed = Read<ClosedFiles>(await RunAsync(workbench, SampleCommandIds.CloseAllTabs));

				Assert.AreSequenceEqual(["sample.lua", "settings.json"], [.. closed.Files.Select(file => file.Title)]);
				Assert.AreSequenceEqual(["README.md"], Titles(workbench));
				Assert.AreSame(readme, workbench.Tabs.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task PinTab_AndUnpinTab_RefuseATabThatIsInThatStateAlready()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				Assert.AreEqual(CommandRunOutcome.Unavailable, (await RunAsync(workbench, SampleCommandIds.UnpinTab)).Outcome);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.PinTab, new DocumentArguments()));

				Assert.AreEqual(CommandRunOutcome.Unavailable, (await RunAsync(workbench, SampleCommandIds.PinTab)).Outcome);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.UnpinTab));

				Assert.IsFalse(workbench.Tabs.Layout.ActiveTab!.IsPinned);
			}
		);
	}

	[TestMethod]
	public async Task CloseOtherTabs_KeepsTheTabAndThePinnedTabs()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane readme = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));
				SamplePane util = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "lib", "util.lua"));

				workbench.Tabs.Layout.Pin(workbench.Tabs.TabOf(workbench.SettingsPane())!);

				ClosedFiles closed = Read<ClosedFiles>(
					await RunAsync(workbench, SampleCommandIds.CloseOtherTabs, new DocumentArguments(readme.FilePath))
				);

				Assert.AreSequenceEqual(["sample.lua", "util.lua"], [.. closed.Files.Select(file => file.Title)]);
				Assert.AreSequenceEqual(["settings.json", "README.md"], Titles(workbench));
				Assert.DoesNotContain(util, workbench.Tabs.Panes);
			}
		);
	}

	[TestMethod]
	public async Task CloseTabsToTheRight_ClosesTheTabsAfterTheOneNamed()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				ClosedFiles closed = Read<ClosedFiles>(
					await RunAsync(workbench, SampleCommandIds.CloseTabsToTheRight, new DocumentArguments(workbench.LuaPane().FilePath))
				);

				Assert.AreSequenceEqual(["settings.json", "README.md"], [.. closed.Files.Select(file => file.Title)]);
				Assert.AreSequenceEqual(["sample.lua"], Titles(workbench));
			}
		);
	}

	[TestMethod]
	public async Task CloseSavedTabs_LeavesTheTabsWithUnsavedChanges()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane dirty = await OpenDirtyAsync(workbench, directory, "notes.txt");

				ClosedFiles closed = Read<ClosedFiles>(await RunAsync(workbench, SampleCommandIds.CloseSavedTabs));

				Assert.AreSequenceEqual(["sample.lua", "settings.json"], [.. closed.Files.Select(file => file.Title)]);
				Assert.AreSequenceEqual(["notes.txt"], Titles(workbench));
				Assert.IsTrue(dirty.View.IsDirty);
			}
		);
	}

	[TestMethod]
	public async Task CloseAllTabs_AsksBeforeTheLastTabOfAnUnsavedDocumentGoes_AndAKeptTabEndsTheRunAsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane dirty = await OpenDirtyAsync(workbench, directory, "notes.txt");
				var asked = new List<SamplePane>();

				workbench.Persister.DecideSaveAsync = askedPane =>
				{
					asked.Add(askedPane);
					return Task.FromResult(SampleSaveDecision.Cancel);
				};

				CommandRunResult kept = await RunAsync(workbench, SampleCommandIds.CloseAllTabs);

				Assert.AreEqual(CommandRunOutcome.Unavailable, kept.Outcome, kept.Message);
				Assert.Contains("notes.txt stays open", kept.Message!);
				Assert.AreSame(dirty, asked.Single());
				Assert.AreSequenceEqual(["notes.txt"], Titles(workbench));

				workbench.Persister.DecideSaveAsync = _ => Task.FromResult(SampleSaveDecision.Discard);

				ClosedFiles closed = Read<ClosedFiles>(await RunAsync(workbench, SampleCommandIds.CloseAllTabs));

				Assert.AreSequenceEqual(["notes.txt"], [.. closed.Files.Select(file => file.Title)]);
				Assert.IsEmpty(workbench.Tabs.Panes);
				Assert.IsNull(workbench.Tabs.ActivePane);
				Assert.AreEqual("saved\n", await File.ReadAllTextAsync(dirty.FilePath));
			}
		);
	}

	[TestMethod]
	public async Task Split_RightAndDown_ArrangeTheGroupsAsColumnsAndRows()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane lua = workbench.LuaPane();

				OpenedFile right = Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.Split, new DocumentArguments(lua.FilePath)));
				OpenedFile down = Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.SplitDown, new DocumentArguments()));

				Assert.AreEqual("sample.lua (2)", right.Title);
				Assert.AreEqual("sample.lua (3)", down.Title);
				Assert.HasCount(3, workbench.Tabs.Layout.Groups);

				var root = Assert.IsInstanceOfType<EditorSplit>(workbench.Tabs.Layout.MainArea.Root);
				var nested = Assert.IsInstanceOfType<EditorSplit>(root.Children[1]);

				Assert.AreEqual(EditorSplitOrientation.Columns, root.Orientation);
				Assert.AreEqual(EditorSplitOrientation.Rows, nested.Orientation);
				Assert.AreEqual("sample.lua (3)", workbench.Tabs.ActivePane?.Title);
			}
		);
	}

	[TestMethod]
	public async Task ADocumentInTwoGroups_ClosesWithoutAskingWhileAnotherTabShowsIt_AndAsksForTheLastOne()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane first = await OpenDirtyAsync(workbench, directory, "notes.txt");

				await first.View.PublishPendingEditsAsync();

				SamplePane split = (await workbench.Tabs.SplitAsync(first))!;

				var asked = new List<SamplePane>();

				workbench.Persister.DecideSaveAsync = askedPane =>
				{
					asked.Add(askedPane);
					return Task.FromResult(SampleSaveDecision.Discard);
				};

				Assert.IsTrue(await workbench.Persister.CloseAsync(first));
				Assert.IsEmpty(asked);
				Assert.HasCount(1, workbench.Tabs.Layout.Groups.Where(group => group.Tabs.Any(tab => ReferenceEquals(tab.Tag, split))).ToList());

				Assert.IsTrue(await workbench.Persister.CloseAsync(split));
				Assert.AreSame(split, asked.Single());
			}
		);
	}

	[TestMethod]
	public async Task ClosingTheLastTabOfASplitGroup_RemovesTheGroup_AndTheOtherGroupTakesTheFocus()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane lua = workbench.LuaPane();
				SamplePane split = (await workbench.Tabs.SplitAsync(lua))!;

				Assert.HasCount(2, workbench.Tabs.Layout.Groups);
				Assert.IsTrue(await workbench.Persister.CloseAsync(split));

				EditorGroup only = Assert.ContainsSingle(workbench.Tabs.Layout.Groups);

				Assert.AreSame(only, workbench.Tabs.Layout.ActiveGroup);
				Assert.AreSame(lua, workbench.Tabs.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task NextRecentTab_ShowsTheTabShownBefore_AndPreviousRecentTabTheOneShownLeastRecently()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane readme = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				// The new tab is the one shown now, and the tabs that stood before it follow in the order they were shown.
				string[] recent = [.. workbench.Tabs.Layout.ActiveGroup.RecentTabs.Select(tab => SampleTabs.Describe(tab).Title)];

				Assert.HasCount(3, recent);
				Assert.AreEqual("README.md", recent[0]);
				Assert.AreSame(readme, workbench.Tabs.ActivePane);

				Assert.AreEqual(recent[1], Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.NextRecentTab)).Title);
				Assert.AreEqual(recent[1], workbench.Tabs.ActivePane?.Title);

				Assert.AreEqual("README.md", Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.NextRecentTab)).Title);
				Assert.AreSame(readme, workbench.Tabs.ActivePane);

				Assert.AreEqual(recent[2], Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.PreviousRecentTab)).Title);

				// A close shows the tab used most recently before it, which is the readme, and not the neighbor in the strip.
				SamplePane oldest = workbench.Tabs.ActivePane!;

				Assert.IsTrue(await workbench.Persister.CloseAsync(oldest));
				Assert.AreSame(readme, workbench.Tabs.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task NextRecentTab_WithOneTabInTheGroup_IsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				Assert.IsTrue(await workbench.Persister.CloseAsync(workbench.SettingsPane()));

				CommandRunResult result = await RunAsync(workbench, SampleCommandIds.NextRecentTab);

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
			}
		);
	}

	[TestMethod]
	public async Task NavigatingToADocumentThatAnotherGroupShows_ShowsThatTab_AndOpensNoSecondOne()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane lua = workbench.LuaPane();
				SamplePane settings = workbench.SettingsPane();

				// The settings stay in the first group, and the second group shows a split of the script.
				Assert.IsNotNull(await workbench.Tabs.SplitAsync(lua));

				int panes = workbench.Tabs.Panes.Count;

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, settings.FilePath, new TextRange(0, 0))));

				Assert.HasCount(panes, workbench.Tabs.Panes);
				Assert.AreSame(settings, workbench.Tabs.ActivePane);
				Assert.AreSame(workbench.Tabs.TabOf(settings)!.Group, workbench.Tabs.Layout.ActiveGroup);
			}
		);
	}

	[TestMethod]
	public async Task TheHistory_StepsBackToADocumentInTheOtherGroup()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane lua = workbench.LuaPane();
				SamplePane settings = workbench.SettingsPane();
				SamplePane split = (await workbench.Tabs.SplitAsync(settings))!;

				// The jump leaves the second group, which shows the settings, for the script in the first one.
				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, lua.FilePath, new TextRange(0, 0))));
				Assert.AreSame(lua, workbench.Tabs.ActivePane);

				int panes = workbench.Tabs.Panes.Count;

				CommandRunResult back = await RunAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreEqual(CommandRunOutcome.Completed, back.Outcome, back.Message);

				Assert.HasCount(panes, workbench.Tabs.Panes);
				Assert.AreEqual(settings.FilePath, workbench.Tabs.ActivePane?.FilePath);
				Assert.IsNotNull(split);
			}
		);
	}

	[TestMethod]
	public async Task ThePreviewOfADocument_TakesAGroupBesideItsEditor_AndALaterPreviewJoinsThatGroup()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane readme = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				OpenedFile first = Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.Preview, new DocumentArguments(readme.FilePath)));
				OpenedFile second = Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.Preview, new DocumentArguments(readme.FilePath)));

				Assert.AreEqual("Preview README.md", first.Title);
				Assert.AreEqual("Preview README.md", second.Title);
				Assert.HasCount(2, workbench.Tabs.Layout.Groups);
				Assert.HasCount(2, workbench.Tabs.Previews);
				Assert.HasCount(2, workbench.Tabs.Layout.Groups[1].Tabs);

				// A preview is no editor of the document, so closing the editor of unsaved text still asks.
				readme.Editor.Text = "typed\n";

				var asked = new List<SamplePane>();

				workbench.Persister.DecideSaveAsync = askedPane =>
				{
					asked.Add(askedPane);
					return Task.FromResult(SampleSaveDecision.Cancel);
				};

				Assert.IsFalse(await workbench.Persister.CloseAsync(readme));
				Assert.AreSame(readme, asked.Single());
			}
		);
	}

	[TestMethod]
	public async Task TheContextMenuOfATab_ListsTheCloseRulesTheSplitsAndThePins_AllOfThemInTheCatalog()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.Tabs.ActivePane = workbench.LuaPane();

				using SurfaceContextMenu menu = workbench.Commands.Surface.CreateContextMenu(workbench.Commands.TabContextMenu);

				string[] ids = [.. menu.Entries.OfType<SurfaceCommand>().Select(command => command.CommandId)];

				string[] expected =
				[
					SampleCommandIds.CloseTab,
					SampleCommandIds.CloseOtherTabs,
					SampleCommandIds.CloseTabsToTheRight,
					SampleCommandIds.CloseSavedTabs,
					SampleCommandIds.CloseAllTabs,
					SampleCommandIds.PinTab,
					SampleCommandIds.UnpinTab,
					SampleCommandIds.KeepTabOpen,
					SampleCommandIds.Split,
					SampleCommandIds.SplitDown,
					SampleCommandIds.Preview,
				];

				Assert.AreSequenceEqual(expected, ids);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task AFileOpenedAsAPreview_TakesThePreviewTab_AndTheNextPreviewReplacesIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string util = Path.Combine(directory.Path, "lib", "util.lua");

				OpenedFile first = Read<OpenedFile>(
					await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme, Preview: true))
				);

				SamplePane firstPane = workbench.Tabs.Panes.Find(readme)!;

				Assert.AreEqual("README.md", first.Title);
				Assert.IsTrue(workbench.Tabs.TabOf(firstPane)!.IsPreview);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(util, Preview: true)));

				Assert.IsNull(workbench.Tabs.TabOf(firstPane), "The next preview replaced the tab.");
				Assert.DoesNotContain(firstPane, workbench.Tabs.Panes, "The replaced tab released its pane.");
				Assert.AreSequenceEqual(["sample.lua", "settings.json", "util.lua"], Titles(workbench));
				Assert.IsTrue(workbench.Tabs.TabOf(workbench.Tabs.ActivePane!)!.IsPreview);
			}
		);
	}

	[TestMethod]
	public async Task AFileOpenedToStay_NeverBecomesAPreview_AndKeepsAPreviewTabOfTheSameFile()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");

				SamplePane lua = workbench.LuaPane();

				Assert.IsFalse(workbench.Tabs.TabOf(lua)!.IsPreview);
				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(lua.FilePath, Preview: true)));
				Assert.IsFalse(workbench.Tabs.TabOf(lua)!.IsPreview, "An open tab never becomes a preview.");

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme, Preview: true)));
				SamplePane pane = workbench.Tabs.Panes.Find(readme)!;

				Assert.IsTrue(workbench.Tabs.TabOf(pane)!.IsPreview);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme)));

				Assert.IsFalse(workbench.Tabs.TabOf(pane)!.IsPreview);
				Assert.AreSame(pane, workbench.Tabs.Panes.Find(readme));
			}
		);
	}

	[TestMethod]
	public async Task AJump_OpensThePreviewTab_AndTheNextJumpReplacesIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string util = Path.Combine(directory.Path, "lib", "util.lua");

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, readme, new TextRange(0, 0))));

				SamplePane first = workbench.Tabs.Panes.Find(readme)!;

				Assert.IsTrue(workbench.Tabs.TabOf(first)!.IsPreview);
				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, util, new TextRange(0, 0))));
				Assert.IsNull(workbench.Tabs.TabOf(first));
				Assert.AreSequenceEqual(["sample.lua", "settings.json", "util.lua"], Titles(workbench));
			}
		);
	}

	[TestMethod]
	public async Task AnEditInAPreviewTab_KeepsItOpen()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string util = Path.Combine(directory.Path, "lib", "util.lua");

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme, Preview: true)));
				SamplePane pane = workbench.Tabs.Panes.Find(readme)!;

				pane.Editor.Text = "typed\n";

				Assert.IsFalse(workbench.Tabs.TabOf(pane)!.IsPreview);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(util, Preview: true)));

				Assert.IsNotNull(workbench.Tabs.TabOf(pane));
				Assert.AreSequenceEqual(["sample.lua", "settings.json", "README.md", "util.lua"], Titles(workbench));
			}
		);
	}

	[TestMethod]
	public async Task PinAndKeepTabOpen_KeepAPreviewTabOpen_AndKeepTabOpenRefusesATabThatStaysAlready()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string util = Path.Combine(directory.Path, "lib", "util.lua");
				string quick = Path.Combine(directory.Path, "Sample.cs");

				Assert.AreEqual(CommandRunOutcome.Unavailable, (await RunAsync(workbench, SampleCommandIds.KeepTabOpen)).Outcome);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme, Preview: true)));
				SamplePane readmePane = workbench.Tabs.Panes.Find(readme)!;

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.PinTab));

				Assert.IsFalse(workbench.Tabs.TabOf(readmePane)!.IsPreview);
				Assert.IsTrue(workbench.Tabs.TabOf(readmePane)!.IsPinned);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(util, Preview: true)));
				SamplePane utilPane = workbench.Tabs.Panes.Find(util)!;

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.KeepTabOpen));

				Assert.IsFalse(workbench.Tabs.TabOf(utilPane)!.IsPreview);
				Assert.AreEqual(CommandRunOutcome.Unavailable, (await RunAsync(workbench, SampleCommandIds.KeepTabOpen)).Outcome);

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(quick, Preview: true)));

				Assert.IsNotNull(workbench.Tabs.TabOf(readmePane));
				Assert.IsNotNull(workbench.Tabs.TabOf(utilPane));
				Assert.AreSequenceEqual(["README.md", "sample.lua", "settings.json", "util.lua", "Sample.cs"], Titles(workbench));
			}
		);
	}

	[TestMethod]
	public async Task TwoOpensOfOneFile_ThatOverlap_MakeOneTab_ThatTheSecondKeepsOpen()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");

				// A click opens the preview and the double click that follows asks for the file again before the first open ends.
				Task preview = RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme, Preview: true));
				Task kept = RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme));

				await Task.WhenAll(preview, kept);

				SamplePane pane = Assert.ContainsSingle(workbench.Tabs.Panes.Where(candidate => candidate.FilePath == readme).ToList());

				Assert.IsFalse(workbench.Tabs.TabOf(pane)!.IsPreview);
				Assert.AreSequenceEqual(["sample.lua", "settings.json", "README.md"], Titles(workbench));
			}
		);
	}

	[TestMethod]
	public async Task EachGroupHoldsItsOwnPreviewTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string util = Path.Combine(directory.Path, "lib", "util.lua");

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(readme, Preview: true)));
				SamplePane inFirst = workbench.Tabs.Panes.Find(readme)!;

				await workbench.Tabs.SplitAsync(workbench.LuaPane());

				Read<OpenedFile>(await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(util, Preview: true)));
				SamplePane inSecond = workbench.Tabs.Panes.Find(util)!;

				Assert.AreNotSame(workbench.Tabs.TabOf(inFirst)!.Group, workbench.Tabs.TabOf(inSecond)!.Group);
				Assert.IsTrue(workbench.Tabs.TabOf(inFirst)!.IsPreview);
				Assert.IsTrue(workbench.Tabs.TabOf(inSecond)!.IsPreview);
			}
		);
	}
}
