using System.IO;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Surface;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.QuickPick;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers what a host sees of the sample commands: one catalog and one runner serve a key, a menu item and the palette,
/// so each of them starts the same request and ends in one entry of <see cref="CommandRunner.CommandRunCompleted"/>,
/// and the commands follow the rules of the commands guide.
/// </summary>
[STATestClass]
public sealed class SampleCommandTests
{
	private static List<CommandRunCompletedEventArgs> Record(SampleWorkbench workbench)
	{
		List<CommandRunCompletedEventArgs> ran = [];

		workbench.Commands.Runner.CommandRunCompleted += (_, e) => ran.Add(e);

		return ran;
	}

	[TestMethod]
	public async Task AKeyAMenuItemAndThePalette_RunTheSameRequestAndEachEndsInOneRanEntry()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<CommandRunCompletedEventArgs> ran = Record(workbench);
				string theme = workbench.Tabs.Theme.Name;

				// The key: the chord Control+K, Control+T, whose second stroke runs the command.
				PrimaryModifierProfile primary = PrimaryModifierProfile.ForCurrentPlatform;

				workbench.Commands.KeyBindings.Dispatch(primary.Stroke(KeyCode.K));
				Assert.IsEmpty(ran);

				workbench.Commands.KeyBindings.Dispatch(primary.Stroke(KeyCode.T));
				Assert.HasCount(1, ran);

				// The menu: a click on an item starts the command of the item with this call.
				SampleCommand menuItem = workbench.Commands.MenuCommands.Single(command => command.Id == SampleCommandIds.ToggleTheme);

				workbench.Commands.RunCommand(menuItem.Id);
				Assert.HasCount(2, ran);

				// The palette: the text picks the command, and the accept runs it.
				workbench.Commands.QuickPick.Controller.Open(">toggle theme");

				Assert.IsTrue(await workbench.Commands.QuickPick.Controller.AcceptAsync());
				Assert.HasCount(3, ran);

				Assert.AreSequenceEqual(
					[SampleCommandIds.ToggleTheme, SampleCommandIds.ToggleTheme, SampleCommandIds.ToggleTheme],
					ran.Select(e => e.Request.ToString())
				);

				Assert.IsTrue(ran.All(e => e.Result.Outcome == CommandRunOutcome.Completed));
				Assert.AreNotEqual(theme, workbench.Tabs.Theme.Name);
			}
		);
	}

	[TestMethod]
	public async Task ACommandThatReportsNothing_ClearsTheMessageOfAnEarlierCommand()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.StatusBar.Report("Incoming calls of greet: 1");

				workbench.Commands.RunCommand(SampleCommandIds.CloseSavedTabs);

				Assert.AreEqual(string.Empty, workbench.StatusBar.Message);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheMenus_ListTheCatalogWithSeparatorsAccessKeysShortcutsAndTheThemeCheck()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				CommandSurface surface = workbench.Commands.Surface;

				string[] titles = [.. surface.Menus.Select(menu => menu.Title)];

				Assert.AreEqual("File", titles[0]);
				Assert.Contains("View", titles);
				Assert.IsTrue(surface.Menus.All(menu => menu.AccessKey is not null));

				SurfaceMenu file = surface.Menus[0];
				SurfaceCommand save = file.Entries.OfType<SurfaceCommand>().Single(command => command.CommandId == SampleCommandIds.Save);

				Assert.IsTrue(file.Entries.OfType<SurfaceSeparator>().Any());
				Assert.AreEqual("_Save", save.HeaderText);
				Assert.AreEqual(workbench.Commands.KeyBindings.GetShortcutText(SampleCommandIds.Save), save.ShortcutText);

				SurfaceCommand theme = surface
					.Menus.SelectMany(menu => menu.Entries.OfType<SurfaceCommand>())
					.Single(command => command.CommandId == SampleCommandIds.ToggleTheme);

				bool wasDark = workbench.Tabs.Theme.IsDark;

				Assert.IsTrue(theme.IsCheckable);
				Assert.AreEqual(wasDark, theme.IsChecked);

				workbench.Tabs.ToggleTheme();

				Assert.AreEqual(!wasDark, theme.IsChecked);

				await Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleInlineCompletions_SwitchesTheSuggestionsOfEveryEditor_AndTheEditorsThatOpenLater()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SampleInlineCompletions completions =
					workbench.LuaPane().Session.Language.InlineCompletions
					?? throw new InvalidOperationException("The Lua pane shows no inline completions.");

				Assert.IsTrue(workbench.Tabs.InlineCompletionsEnabled);
				Assert.IsTrue(completions.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleInlineCompletions);

				Assert.IsFalse(workbench.Tabs.InlineCompletionsEnabled);
				Assert.IsFalse(completions.IsEnabled);

				// A server swap gives the editor a new language session, which keeps the choice.
				workbench.LuaPane().Session.ReplaceLanguage(workbench.LuaPane().Session.Features);

				Assert.IsFalse(workbench.LuaPane().Session.Language.InlineCompletions!.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleInlineCompletions);

				Assert.IsTrue(workbench.LuaPane().Session.Language.InlineCompletions!.IsEnabled);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleInlayHints_SwitchesTheHintsOfEveryEditor_AndTheEditorsThatOpenLater()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SampleInlayHints hints =
					workbench.LuaPane().Session.Language.Hints ?? throw new InvalidOperationException("The Lua pane shows no hints.");

				Assert.IsTrue(workbench.Tabs.InlayHintsEnabled);
				Assert.IsTrue(hints.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleInlayHints);

				Assert.IsFalse(workbench.Tabs.InlayHintsEnabled);
				Assert.IsFalse(hints.IsEnabled);

				// A server swap gives the editor a new language session, which keeps the choice.
				workbench.LuaPane().Session.ReplaceLanguage(workbench.LuaPane().Session.Features);

				Assert.IsFalse(workbench.LuaPane().Session.Language.Hints!.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleInlayHints);

				Assert.IsTrue(workbench.Tabs.InlayHintsEnabled);
				Assert.IsTrue(workbench.LuaPane().Session.Language.Hints!.IsEnabled);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleDocumentColors_SwitchesTheSwatchesOfEveryEditor_AndTheEditorsThatOpenLater()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SampleColors colors =
					workbench.LuaPane().Session.Language.Colors ?? throw new InvalidOperationException("The Lua pane shows no colors.");

				Assert.IsTrue(workbench.Tabs.DocumentColorsEnabled);
				Assert.IsTrue(colors.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleDocumentColors);

				Assert.IsFalse(workbench.Tabs.DocumentColorsEnabled);
				Assert.IsFalse(colors.IsEnabled);

				// A server swap gives the editor a new language session, which keeps the choice.
				workbench.LuaPane().Session.ReplaceLanguage(workbench.LuaPane().Session.Features);

				Assert.IsFalse(workbench.LuaPane().Session.Language.Colors!.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleDocumentColors);

				Assert.IsTrue(workbench.Tabs.DocumentColorsEnabled);
				Assert.IsTrue(workbench.LuaPane().Session.Language.Colors!.IsEnabled);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleInlineValues_StartsOff_AndSwitchesEveryEditor_AndTheEditorsThatOpenLater()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SampleInlineValues values =
					workbench.LuaPane().Session.Language.Values ?? throw new InvalidOperationException("The Lua pane shows no values.");

				Assert.IsFalse(workbench.Tabs.InlineValuesEnabled);
				Assert.IsFalse(values.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleInlineValues);

				Assert.IsTrue(workbench.Tabs.InlineValuesEnabled);
				Assert.IsTrue(values.IsEnabled);

				// A server swap gives the editor a new language session, which keeps the choice.
				workbench.LuaPane().Session.ReplaceLanguage(workbench.LuaPane().Session.Features);

				Assert.IsTrue(workbench.LuaPane().Session.Language.Values!.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleInlineValues);

				Assert.IsFalse(workbench.Tabs.InlineValuesEnabled);
				Assert.IsFalse(workbench.LuaPane().Session.Language.Values!.IsEnabled);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleLinkedEditing_StartsOff_AndSwitchesEveryEditor_AndTheEditorsThatOpenLater()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SampleLinkedEditing linked =
					workbench.LuaPane().Session.Language.Linked ?? throw new InvalidOperationException("The Lua pane links nothing.");

				Assert.IsFalse(workbench.Tabs.LinkedEditingEnabled);
				Assert.IsFalse(linked.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleLinkedEditing);

				Assert.IsTrue(workbench.Tabs.LinkedEditingEnabled);
				Assert.IsTrue(linked.IsEnabled);

				// A server swap gives the editor a new language session, which keeps the choice.
				workbench.LuaPane().Session.ReplaceLanguage(workbench.LuaPane().Session.Features);

				Assert.IsTrue(workbench.LuaPane().Session.Language.Linked!.IsEnabled);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleLinkedEditing);

				Assert.IsFalse(workbench.Tabs.LinkedEditingEnabled);
				Assert.IsFalse(workbench.LuaPane().Session.Language.Linked!.IsEnabled);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task CommandRunCompleted_ArrivesOnTheThreadOfTheDispatcher_AndTheOutputPanelLogsTheRunWithoutComingToTheFront()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				int uiThread = Environment.CurrentManagedThreadId;
				List<int> threads = [];
				List<OutputChangedEventArgs> outputs = [];

				workbench.Commands.Runner.CommandRunCompleted += (_, _) => threads.Add(Environment.CurrentManagedThreadId);
				workbench.OutputLog.OutputChanged += (_, e) => outputs.Add(e);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleTheme);
				workbench.Commands.RunCommand(SampleCommandIds.ToggleTheme);

				Assert.AreSequenceEqual([uiThread, uiThread], threads);
				Assert.HasCount(2, outputs);
				Assert.IsFalse(outputs[1].Reveal);

				string[] lines = outputs[1].Output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

				Assert.AreSequenceEqual([$"{SampleCommandIds.ToggleTheme} -> Completed", $"{SampleCommandIds.ToggleTheme} -> Completed"], lines);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheCommandsThatOpenAWindowOrAPopup_AreInteractive_AndTheRestAreActions()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				CommandKind KindOf(string id)
				{
					return workbench.Commands.Catalog.TryGetDescriptor(id, out CommandDescriptor? command)
						? command.Kind
						: throw new KeyNotFoundException(id);
				}

				foreach (
					string id in new[]
					{
						SampleCommandIds.NewFileInFolder,
						SampleCommandIds.SaveAs,
						SampleCommandIds.Rename,
						SampleCommandIds.OpenFind,
						SampleCommandIds.OpenReplace,
						SampleCommandIds.KeyBindings,
						SampleCommandIds.CommandPalette,
						SampleCommandIds.QuickOpen,
						SampleCommandIds.GoToLine,
						SampleCommandIds.CompareWithSaved,
						SampleCommandIds.CodeActions,
					}
				)
				{
					Assert.AreEqual(CommandKind.Interactive, KindOf(id), id);
				}

				foreach (
					string id in new[]
					{
						SampleCommandIds.NewFile,
						SampleCommandIds.Save,
						SampleCommandIds.SaveAsTo,
						SampleCommandIds.Format,
						SampleCommandIds.ToggleTheme,
						SampleCommandIds.OpenFile,
						SampleCommandIds.RenameTo,
						SampleCommandIds.OpenSettings,
					}
				)
				{
					Assert.AreEqual(CommandKind.Action, KindOf(id), id);
				}

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ACommandThatOpensAWindow_AsksTheWindowAndLeavesTheWorkToACommandThatTakesTheAnswer()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<SampleDialogKind> dialogs = [];
				List<CommandRunCompletedEventArgs> ran = Record(workbench);
				SamplePane pane = workbench.LuaPane();

				workbench.Commands.DialogRequested += (_, e) => dialogs.Add(e.Dialog);

				workbench.Commands.RunCommand(SampleCommandIds.Rename);

				Assert.AreSequenceEqual([SampleDialogKind.Rename], dialogs);

				// The window collects the new name and runs the command that takes it.
				pane.Editor.Text = "local total = 1\nprint(total)";
				pane.Editor.CaretOffset = "local to".Length;

				await workbench.Commands.RenameSymbolAsync("sum");

				Assert.AreEqual("local sum = 1\nprint(sum)", pane.Editor.Text);

				Assert.AreSequenceEqual(
					[SampleCommandIds.Rename, $$"""{{SampleCommandIds.RenameTo}} {"newName":"sum"}"""],
					ran.Select(e => e.Request.ToString())
				);

				Assert.AreEqual("""{"documents":1}""", ran[1].Result.Value?.GetRawText());
			}
		);
	}

	[TestMethod]
	public async Task TheCompareWithSavedCommand_AsksTheWindowForTheComparison_AndKeepsTheSavedTextOfTheView()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				List<SampleDialogKind> dialogs = [];
				SamplePane pane = workbench.LuaPane();

				workbench.Commands.DialogRequested += (_, e) => dialogs.Add(e.Dialog);

				string saved = pane.Editor.Text;
				pane.Editor.Text = saved + "\n-- edited";

				workbench.Commands.RunCommand(SampleCommandIds.CompareWithSaved);

				Assert.AreSequenceEqual([SampleDialogKind.CompareWithSaved], dialogs);

				// The window compares the saved text of the view with the text of the editor.
				ITextSnapshot comparedWith = pane.View.SavedText ?? throw new AssertFailedException("The opened file has a saved text.");

				Assert.AreEqual(saved, comparedWith.GetText(0, comparedWith.TextLength));
				Assert.AreNotEqual(saved, pane.Editor.Text);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheRenameToCommand_OnAMemberDeclaredInOneTab_KeepsItsQualifier_AndFollowsTheCallInAnotherTab()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<CommandRunCompletedEventArgs> ran = Record(workbench);

				SamplePane script = workbench.LuaPane();
				SamplePane module = await workbench.Tabs.OpenAsync(Path.Combine(workbench.Files.RootFolderPath, "lib", "util.lua"));

				module.Editor.CaretOffset = module.Editor.Text.IndexOf("function util.shout", StringComparison.Ordinal) + "function util.sh".Length;

				await workbench.Commands.RenameSymbolAsync("yell");

				Assert.Contains("function util.yell(text)", module.Editor.Text);
				Assert.Contains("print(util.yell(\"done\"))", script.Editor.Text);
				Assert.DoesNotContain("util.shout(", script.Editor.Text);
				Assert.AreEqual("""{"documents":2}""", ran.Single().Result.Value?.GetRawText());
			}
		);
	}

	[TestMethod]
	public async Task TheOpenCommand_TakesAFile_AndThePresetOfTheMenuGivesItTheSettings()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<CommandRunCompletedEventArgs> ran = Record(workbench);
				string util = Path.Combine(workbench.Files.RootFolderPath, "lib", "util.lua");

				await workbench.Commands.OpenFromExplorerAsync(util);

				Assert.AreEqual("util.lua", workbench.Tabs.ActivePane?.Title);
				Assert.AreEqual(CommandRunOutcome.Completed, ran.Single().Result.Outcome);
				Assert.StartsWith($"{SampleCommandIds.OpenFile} {{\"path\":", ran.Single().Request.ToString());
				Assert.Contains("\"title\":\"util.lua\"", ran.Single().Result.Value?.GetRawText() ?? string.Empty);

				ran.Clear();
				workbench.Commands.RunCommand(SampleCommandIds.OpenSettings);

				for (int attempt = 0; attempt < 200 && ran.Count == 0; attempt++)
					await Task.Delay(25);

				Assert.AreEqual(SampleCommandIds.OpenSettings, ran.Single().Request.ToString());
				Assert.AreEqual(CommandRunOutcome.Completed, ran.Single().Result.Outcome);
				Assert.AreSame(workbench.SettingsPane(), workbench.Tabs.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task TheOpenCommandNeedsAnArgument_SoThePaletteListsItsPresetAndNotTheCommand()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.Commands.QuickPick.OpenCommands();

				string[] keys =
				[
					.. workbench.Commands.QuickPick.Controller.State.Rows.Select(row => row.Item).OfType<QuickPickItem>().Select(item => item.Key),
				];

				Assert.Contains(SampleCommandIds.OpenSettings, keys);
				Assert.DoesNotContain(SampleCommandIds.OpenFile, keys);
				Assert.DoesNotContain(SampleCommandIds.RenameTo, keys);

				Assert.IsFalse(
					workbench.Commands.Catalog.TryGetDescriptor(SampleCommandIds.OpenFile, out CommandDescriptor? open) && open.BindsWithoutArguments
				);

				Assert.IsTrue(
					workbench.Commands.Catalog.TryGetDescriptor(SampleCommandIds.OpenSettings, out CommandDescriptor? settings) && settings.IsPreset
				);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task AMissingFile_EndsUnavailableWithTheReason_AndTheStatusLineShowsIt()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<CommandRunCompletedEventArgs> ran = Record(workbench);
				List<string> messages = [];

				workbench.StatusBar.StatusChanged += (_, e) => messages.Add(e.Message);

				await workbench.Commands.OpenFromExplorerAsync(Path.Combine(workbench.Files.RootFolderPath, "missing.lua"));

				Assert.AreEqual(CommandRunOutcome.Unavailable, ran.Single().Result.Outcome);
				Assert.AreEqual("missing.lua does not exist.", ran.Single().Result.Message);
				Assert.AreSequenceEqual(["missing.lua does not exist."], messages);
			}
		);
	}

	[TestMethod]
	public async Task AnEditingCommandWithoutATab_EndsUnavailableWithTheReason()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				foreach (SamplePane pane in workbench.Tabs.Panes.ToArray())
					await workbench.Persister.CloseAsync(pane);

				List<CommandRunCompletedEventArgs> ran = Record(workbench);
				List<string> messages = [];

				workbench.StatusBar.StatusChanged += (_, e) => messages.Add(e.Message);
				workbench.Commands.RunCommand(SampleCommandIds.TrimWhitespace);

				Assert.AreEqual(CommandRunOutcome.Unavailable, ran.Single().Result.Outcome);
				Assert.AreEqual("Open a document first.", ran.Single().Result.Message);
				Assert.AreSequenceEqual(["Open a document first."], messages);
			}
		);
	}

	[TestMethod]
	public async Task TheAvailabilityOfACommand_IsDeclaredOnItsDescriptorAndTheRunnerAnswersFromIt()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				CommandDescriptor toggleComment = workbench.Commands.Catalog.Descriptors.Single(command =>
					command.Id == SampleCommandIds.ToggleComment
				);

				CommandDescriptor trim = workbench.Commands.Catalog.Descriptors.Single(command => command.Id == SampleCommandIds.TrimWhitespace);
				CommandDescriptor theme = workbench.Commands.Catalog.Descriptors.Single(command => command.Id == SampleCommandIds.ToggleTheme);

				// A document with no line comments declines the comment command and takes the others.
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				Assert.IsFalse(workbench.Commands.Runner.CanRun(SampleCommandIds.ToggleComment));
				Assert.IsNotNull(toggleComment.GetUnavailableReason());
				Assert.EndsWith("has no line comments.", toggleComment.GetUnavailableReason()!);
				Assert.IsTrue(workbench.Commands.Runner.CanRun(SampleCommandIds.TrimWhitespace));

				workbench.Tabs.ActivePane = workbench.LuaPane();

				Assert.IsTrue(workbench.Commands.Runner.CanRun(SampleCommandIds.ToggleComment));
				Assert.IsNull(toggleComment.GetUnavailableReason());

				// Without a tab an editing command declines and a command of the window does not.
				foreach (SamplePane pane in workbench.Tabs.Panes.ToArray())
					await workbench.Persister.CloseAsync(pane);

				Assert.IsFalse(workbench.Commands.Runner.CanRun(SampleCommandIds.TrimWhitespace));
				Assert.AreEqual("Open a document first.", trim.GetUnavailableReason());
				Assert.AreEqual("Open a document first.", toggleComment.GetUnavailableReason());
				Assert.IsTrue(workbench.Commands.Runner.CanRun(SampleCommandIds.ToggleTheme));
				Assert.IsNull(theme.GetUnavailableReason());

				// A command that takes a required argument is not one a key can start.
				Assert.IsFalse(workbench.Commands.Runner.CanRun(SampleCommandIds.OpenFile));
				Assert.IsFalse(workbench.Commands.Runner.CanRun(SampleCommandIds.ReplaceText));
				Assert.IsFalse(workbench.Commands.Runner.CanRun("no.such.command"));
			}
		);
	}

	[TestMethod]
	public async Task TheCommandsThatStopAServerOrTheBridge_AreUnavailableWhileNothingRuns()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				// No server and no bridge run in the test workbench, so each of these has nothing to do.
				foreach (string id in new[] { SampleCommandIds.StopAgentBridge, SampleCommandIds.StopRoslynServer, SampleCommandIds.UseInProcessLua })
					Assert.IsFalse(workbench.Commands.Runner.CanRun(id), id);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ARenameWithAnEmptyName_EndsUnavailable_AndAnUnknownCommandEndsNotFound()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<CommandRunCompletedEventArgs> ran = Record(workbench);

				await workbench.Commands.RenameSymbolAsync("  ");
				workbench.Commands.RunCommand("edit.missing");

				Assert.AreSequenceEqual([CommandRunOutcome.Unavailable, CommandRunOutcome.NotFound], ran.Select(e => e.Result.Outcome));
				Assert.AreEqual("The new name is empty.", ran[0].Result.Message);
			}
		);
	}

	[TestMethod]
	public async Task EveryKeyBindingNamesACommandOfTheCatalog()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsEmpty(
					workbench.Commands.KeyBindings.FindUnknownCommands(workbench.Commands.Catalog.Descriptors.Select(command => command.Id))
				);

				Assert.IsNotEmpty(workbench.Commands.KeyBindings.GetShortcutText(SampleCommandIds.Save));
				Assert.AreEqual("Save", workbench.Commands.GetTitle(SampleCommandIds.Save));

				return Task.CompletedTask;
			}
		);
	}
}
