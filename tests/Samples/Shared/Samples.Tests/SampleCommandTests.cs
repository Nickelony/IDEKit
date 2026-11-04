using System.IO;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.QuickPick;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers what a host sees of the sample commands: one catalog and one runner serve a key, a menu item and the palette, so each of them starts the
/// same request and ends in one entry of <see cref="CommandRunner.Ran"/>, and the commands follow the rules of the commands guide.
/// </summary>
[STATestClass]
public sealed class SampleCommandTests
{
	private static List<RanEventArgs> Record(SampleWorkbench workbench)
	{
		List<RanEventArgs> ran = [];

		workbench.Runner.Ran += (_, e) => ran.Add(e);

		return ran;
	}

	[TestMethod]
	public async Task AKeyAMenuItemAndThePalette_RunTheSameRequestAndEachEndsInOneRanEntry()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<RanEventArgs> ran = Record(workbench);
				string theme = workbench.Theme.Name;

				// The key: the chord Control+K, Control+T, whose second stroke runs the command.
				PrimaryModifierProfile primary = PrimaryModifierProfile.ForCurrentPlatform;

				workbench.KeyBindings.Dispatch(primary.Stroke(KeyCode.K));
				Assert.IsEmpty(ran);

				workbench.KeyBindings.Dispatch(primary.Stroke(KeyCode.T));
				Assert.HasCount(1, ran);

				// The menu: a click on an item starts the command of the item with this call.
				SampleCommand menuItem = workbench.Commands.Single(command => command.Id == SampleCommandIds.ToggleTheme);

				workbench.RunCommand(menuItem.Id);
				Assert.HasCount(2, ran);

				// The palette: the text picks the command, and the accept runs it.
				workbench.QuickPick.Controller.Open(">toggle theme");
				Assert.IsTrue(await workbench.QuickPick.Controller.AcceptAsync());
				Assert.HasCount(3, ran);

				Assert.AreSequenceEqual([SampleCommandIds.ToggleTheme, SampleCommandIds.ToggleTheme, SampleCommandIds.ToggleTheme], ran.Select(e => e.Request.ToString()));
				Assert.IsTrue(ran.All(e => e.Result.Outcome == CommandRunOutcome.Completed));
				Assert.AreNotEqual(theme, workbench.Theme.Name);
			}
		);
	}

	[TestMethod]
	public async Task Ran_ArrivesOnTheThreadOfTheDispatcher_AndTheOutputPanelLogsTheRunWithoutComingToTheFront()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				int uiThread = Environment.CurrentManagedThreadId;
				List<int> threads = [];
				List<OutputChangedEventArgs> outputs = [];

				workbench.Runner.Ran += (_, _) => threads.Add(Environment.CurrentManagedThreadId);
				workbench.OutputChanged += (_, e) => outputs.Add(e);

				workbench.RunCommand(SampleCommandIds.ToggleTheme);
				workbench.RunCommand(SampleCommandIds.ToggleTheme);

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
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				CommandKind KindOf(string id) => workbench.Catalog.TryGetDescriptor(id, out CommandDescriptor? command) ? command.Kind : throw new KeyNotFoundException(id);

				foreach (string id in new[]
				{
					SampleCommandIds.NewFile,
					SampleCommandIds.Rename,
					SampleCommandIds.FindAndReplace,
					SampleCommandIds.KeyBindings,
					SampleCommandIds.CommandPalette,
					SampleCommandIds.QuickOpen,
					SampleCommandIds.GoToLine,
					SampleCommandIds.CodeActions,
				})
				{
					Assert.AreEqual(CommandKind.Interactive, KindOf(id), id);
				}

				foreach (string id in new[]
				{
					SampleCommandIds.Save,
					SampleCommandIds.Format,
					SampleCommandIds.ToggleTheme,
					SampleCommandIds.OpenFile,
					SampleCommandIds.RenameTo,
					SampleCommandIds.OpenSettings,
				})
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
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<SampleDialogKind> dialogs = [];
				List<RanEventArgs> ran = Record(workbench);
				SamplePane pane = workbench.LuaPane;

				workbench.DialogRequested += (_, e) => dialogs.Add(e.Dialog);

				workbench.RunCommand(SampleCommandIds.Rename);

				Assert.AreSequenceEqual([SampleDialogKind.Rename], dialogs);

				// The window collects the new name and runs the command that takes it.
				pane.Editor.Text = "local total = 1\nprint(total)";
				pane.Editor.CaretOffset = "local to".Length;

				await workbench.RenameSymbolAsync("sum");

				Assert.AreEqual("local sum = 1\nprint(sum)", pane.Editor.Text);
				Assert.AreSequenceEqual([SampleCommandIds.Rename, $$"""{{SampleCommandIds.RenameTo}} {"newName":"sum"}"""], ran.Select(e => e.Request.ToString()));
				Assert.AreEqual("""{"documents":1}""", ran[1].Result.Value?.GetRawText());
			}
		);
	}

	[TestMethod]
	public async Task TheRenameToCommand_OnAMemberDeclaredInOneTab_KeepsItsQualifier_AndFollowsTheCallInAnotherTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<RanEventArgs> ran = Record(workbench);
				SamplePane script = workbench.LuaPane;
				SamplePane module = await workbench.OpenAsync(Path.Combine(workbench.Files.Root, "lib", "util.lua"));

				module.Editor.CaretOffset = module.Editor.Text.IndexOf("function util.shout", StringComparison.Ordinal) + "function util.sh".Length;

				await workbench.RenameSymbolAsync("yell");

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
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<RanEventArgs> ran = Record(workbench);
				string util = Path.Combine(workbench.Files.Root, "lib", "util.lua");

				await workbench.OpenFromExplorerAsync(util);

				Assert.AreEqual("util.lua", workbench.ActivePane?.Title);
				Assert.AreEqual(CommandRunOutcome.Completed, ran.Single().Result.Outcome);
				Assert.StartsWith($"{SampleCommandIds.OpenFile} {{\"path\":", ran.Single().Request.ToString());
				Assert.Contains("\"title\":\"util.lua\"", ran.Single().Result.Value?.GetRawText() ?? string.Empty);

				ran.Clear();
				workbench.RunCommand(SampleCommandIds.OpenSettings);

				for (int attempt = 0; attempt < 200 && ran.Count == 0; attempt++)
					await Task.Delay(25);

				Assert.AreEqual(SampleCommandIds.OpenSettings, ran.Single().Request.ToString());
				Assert.AreEqual(CommandRunOutcome.Completed, ran.Single().Result.Outcome);
				Assert.AreSame(workbench.SettingsPane, workbench.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task TheOpenCommandNeedsAnArgument_SoThePaletteListsItsPresetAndNotTheCommand()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.QuickPick.OpenCommands();

				string[] keys = [.. workbench.QuickPick.Controller.State.Rows.Select(row => row.Item).OfType<QuickPickItem>().Select(item => item.Key)];

				Assert.Contains(SampleCommandIds.OpenSettings, keys);
				Assert.DoesNotContain(SampleCommandIds.OpenFile, keys);
				Assert.DoesNotContain(SampleCommandIds.RenameTo, keys);
				Assert.IsFalse(workbench.Catalog.TryGetDescriptor(SampleCommandIds.OpenFile, out CommandDescriptor? open) && open.RunsWithoutArguments);
				Assert.IsTrue(workbench.Catalog.TryGetDescriptor(SampleCommandIds.OpenSettings, out CommandDescriptor? settings) && settings.IsPreset);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task AMissingFile_EndsUnavailableWithTheReason_AndTheStatusLineShowsIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<RanEventArgs> ran = Record(workbench);
				List<string> messages = [];

				workbench.StatusChanged += (_, e) => messages.Add(e.Message);

				await workbench.OpenFromExplorerAsync(Path.Combine(workbench.Files.Root, "missing.lua"));

				Assert.AreEqual(CommandRunOutcome.Unavailable, ran.Single().Result.Outcome);
				Assert.AreEqual("missing.lua does not exist.", ran.Single().Result.Message);
				Assert.AreSequenceEqual(["missing.lua does not exist."], messages);
			}
		);
	}

	[TestMethod]
	public async Task AnEditingCommandWithoutATab_EndsUnavailableWithTheReason()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				foreach (SamplePane pane in workbench.Panes.ToArray())
					await workbench.CloseAsync(pane);

				List<RanEventArgs> ran = Record(workbench);
				List<string> messages = [];

				workbench.StatusChanged += (_, e) => messages.Add(e.Message);
				workbench.RunCommand(SampleCommandIds.TrimWhitespace);

				Assert.AreEqual(CommandRunOutcome.Unavailable, ran.Single().Result.Outcome);
				Assert.AreEqual("Open a document first.", ran.Single().Result.Message);
				Assert.AreSequenceEqual(["Open a document first."], messages);
			}
		);
	}

	[TestMethod]
	public async Task TheAvailabilityOfACommand_IsDeclaredOnItsDescriptorAndTheRunnerAnswersFromIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				CommandDescriptor toggleComment = workbench.Catalog.Descriptors.Single(command => command.Id == SampleCommandIds.ToggleComment);
				CommandDescriptor trim = workbench.Catalog.Descriptors.Single(command => command.Id == SampleCommandIds.TrimWhitespace);
				CommandDescriptor theme = workbench.Catalog.Descriptors.Single(command => command.Id == SampleCommandIds.ToggleTheme);

				// A document with no line comments declines the comment command and takes the others.
				workbench.ActivePane = workbench.SettingsPane;

				Assert.IsFalse(workbench.Runner.CanRun(SampleCommandIds.ToggleComment));
				Assert.IsNotNull(toggleComment.GetUnavailableReason());
				Assert.EndsWith("has no line comments.", toggleComment.GetUnavailableReason()!);
				Assert.IsTrue(workbench.Runner.CanRun(SampleCommandIds.TrimWhitespace));

				workbench.ActivePane = workbench.LuaPane;

				Assert.IsTrue(workbench.Runner.CanRun(SampleCommandIds.ToggleComment));
				Assert.IsNull(toggleComment.GetUnavailableReason());

				// Without a tab an editing command declines and a command of the window does not.
				foreach (SamplePane pane in workbench.Panes.ToArray())
					await workbench.CloseAsync(pane);

				Assert.IsFalse(workbench.Runner.CanRun(SampleCommandIds.TrimWhitespace));
				Assert.AreEqual("Open a document first.", trim.GetUnavailableReason());
				Assert.AreEqual("Open a document first.", toggleComment.GetUnavailableReason());
				Assert.IsTrue(workbench.Runner.CanRun(SampleCommandIds.ToggleTheme));
				Assert.IsNull(theme.GetUnavailableReason());

				// A command that takes a required argument is not one a key can start.
				Assert.IsFalse(workbench.Runner.CanRun(SampleCommandIds.OpenFile));
				Assert.IsFalse(workbench.Runner.CanRun(SampleCommandIds.ReplaceText));
				Assert.IsFalse(workbench.Runner.CanRun("no.such.command"));
			}
		);
	}

	[TestMethod]
	public async Task ARenameWithAnEmptyName_EndsUnavailable_AndAnUnknownCommandEndsNotFound()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				List<RanEventArgs> ran = Record(workbench);

				await workbench.RenameSymbolAsync("  ");
				workbench.RunCommand("edit.missing");

				Assert.AreSequenceEqual([CommandRunOutcome.Unavailable, CommandRunOutcome.NotFound], ran.Select(e => e.Result.Outcome));
				Assert.AreEqual("The new name is empty.", ran[0].Result.Message);
			}
		);
	}

	[TestMethod]
	public async Task EveryKeyBindingNamesACommandOfTheCatalog()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsEmpty(workbench.KeyBindings.FindUnknownCommands(workbench.Catalog.Descriptors.Select(command => command.Id)));
				Assert.IsNotEmpty(workbench.KeyBindings.GetDisplayText(SampleCommandIds.Save));
				Assert.AreEqual("Save", workbench.GetTitle(SampleCommandIds.Save));

				return Task.CompletedTask;
			}
		);
	}
}
