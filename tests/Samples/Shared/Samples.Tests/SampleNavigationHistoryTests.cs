using System.IO;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.KeyBindings;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the navigation history of the workbench through the commands:
/// the places a jump leaves, Back and Forward across documents, the places that follow a rename, a move,
/// a delete and an edit above them, and the availability the menus read.
/// </summary>
[STATestClass]
public sealed class SampleNavigationHistoryTests
{
	private const string Script = "local function greet(name)\n    return name\nend\n\nlocal count = 1\nprint(greet(count))";

	private static Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id) =>
		workbench.Commands.Runner.RunAsync(new CommandRunRequest(id));

	private static async Task GoToDefinitionAsync(SampleWorkbench workbench, SamplePane pane)
	{
		CommandRunResult result = await workbench.Commands.Runner.RunAsync(
			CommandRunRequest.Create(SampleCommandIds.GoToDefinition, new DocumentArguments(pane.FilePath))
		);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
	}

	private static async Task AssertCompletedAsync(SampleWorkbench workbench, string id)
	{
		CommandRunResult result = await RunAsync(workbench, id);
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
	}

	private static async Task AssertUnavailableAsync(SampleWorkbench workbench, string id, string reason)
	{
		CommandRunResult result = await RunAsync(workbench, id);

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
		Assert.Contains(reason, result.Message!);
	}

	// The script is the active tab, with the caret on the call of greet, whose definition is the function declared above it.
	private static void PrepareScript(SampleWorkbench workbench, SamplePane pane)
	{
		pane.Editor.Text = Script;
		pane.Editor.CaretOffset = Script.LastIndexOf("greet", StringComparison.Ordinal) + 2;

		workbench.Tabs.ActivePane = pane;
	}

	[TestMethod]
	public async Task Back_AndForward_AreUnavailableBeforeAnyJump_ThenFollowTheJumpsOfTheDefinitionCommand()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				PrepareScript(workbench, pane);

				await AssertUnavailableAsync(workbench, SampleCommandIds.GoBack, "no place to go back");
				await AssertUnavailableAsync(workbench, SampleCommandIds.GoForward, "no place to go forward");

				int usage = pane.Editor.CaretOffset;

				await GoToDefinitionAsync(workbench, pane);

				int definition = pane.Editor.CaretOffset;

				Assert.AreEqual(Script.IndexOf("greet", StringComparison.Ordinal), definition);

				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);
				Assert.AreEqual(usage, pane.Editor.CaretOffset);

				await AssertCompletedAsync(workbench, SampleCommandIds.GoForward);
				Assert.AreEqual(definition, pane.Editor.CaretOffset);

				await AssertUnavailableAsync(workbench, SampleCommandIds.GoForward, "no place to go forward");
			}
		);
	}

	[TestMethod]
	public async Task GoToDefinition_WithNoDefinition_LeavesTheHistoryAsItWas()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = Script;
				pane.Editor.CaretOffset = Script.IndexOf("print", StringComparison.Ordinal) + 1;

				CommandRunResult result = await workbench.Commands.Runner.RunAsync(
					CommandRunRequest.Create(SampleCommandIds.GoToDefinition, new DocumentArguments(pane.FilePath))
				);

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.IsFalse(workbench.Tabs.History.CanGoBack);
			}
		);
	}

	[TestMethod]
	public async Task Back_OpensTheTabOfADocumentThatWasClosedAndShowsThePlace()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");

				PrepareScript(workbench, pane);

				int usage = pane.Editor.CaretOffset;

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, utilPath, new TextRange(3, 0))));

				SamplePane util = workbench.Tabs.Panes.Single(candidate => candidate.FilePath == utilPath);

				Assert.AreSame(util, workbench.Tabs.ActivePane);

				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreSame(pane, workbench.Tabs.ActivePane);
				Assert.AreEqual(usage, pane.Editor.CaretOffset);

				workbench.Tabs.RemovePane(util);

				// The tab of util.lua is closed, and Forward opens it again at the place.
				await AssertCompletedAsync(workbench, SampleCommandIds.GoForward);

				SamplePane reopened = workbench.Tabs.Panes.Single(candidate => candidate.FilePath == utilPath);

				Assert.AreSame(reopened, workbench.Tabs.ActivePane);
				Assert.AreEqual(3, reopened.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task Back_AfterTextWasInsertedAboveThePlace_ReturnsToTheMovedText()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				PrepareScript(workbench, pane);

				int usage = pane.Editor.CaretOffset;

				await GoToDefinitionAsync(workbench, pane);

				pane.Editor.Document.Insert(0, "-- header\n");

				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreEqual(usage + "-- header\n".Length, pane.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task Back_AfterTheDocumentWasMoved_OpensTheFileAtItsNewPath()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");
				string movedPath = Path.Combine(directory.Path, "util-moved.lua");

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, utilPath, new TextRange(3, 0))));
				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, pane.FilePath, new TextRange(0, 0))));

				// The explorer moved the file while its tab was closed.
				workbench.Tabs.RemovePane(workbench.Tabs.Panes.Single(candidate => candidate.FilePath == utilPath));
				File.Move(utilPath, movedPath);
				workbench.Tabs.History.FollowMove(utilPath, movedPath);

				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreEqual(movedPath, workbench.Tabs.ActivePane?.FilePath);
				Assert.AreEqual(3, workbench.Tabs.ActivePane?.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task Back_AfterTheDocumentWasDeleted_ReachesTheNextPlaceAndKeepsTheRest()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				SamplePane settings = workbench.SettingsPane();

				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");

				// Three places, oldest first: the script, util.lua, the settings.
				workbench.Tabs.ActivePane = pane;

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, utilPath, new TextRange(3, 0))));
				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, settings.FilePath, new TextRange(0, 0))));

				workbench.Tabs.RemovePane(workbench.Tabs.Panes.Single(candidate => candidate.FilePath == utilPath));
				File.Delete(utilPath);
				workbench.Tabs.History.ForgetDeleted(utilPath, isFolder: false);

				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreSame(pane, workbench.Tabs.ActivePane);
				Assert.IsFalse(workbench.Tabs.History.CanGoBack);
			}
		);
	}

	[TestMethod]
	public async Task Back_ToAFileThatIsGoneWithoutNotice_SkipsItAndShowsTheNextPlace()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				SamplePane settings = workbench.SettingsPane();

				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");

				workbench.Tabs.ActivePane = pane;

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, utilPath, new TextRange(3, 0))));
				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, settings.FilePath, new TextRange(0, 0))));

				// A tool outside the sample deleted the file, so no event told the history.
				workbench.Tabs.RemovePane(workbench.Tabs.Panes.Single(candidate => candidate.FilePath == utilPath));
				File.Delete(utilPath);

				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreSame(pane, workbench.Tabs.ActivePane);
			}
		);
	}

	[TestMethod]
	public async Task Back_FromAnUntitledDocument_ReturnsToItAfterAJump()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				await AssertCompletedAsync(workbench, SampleCommandIds.NewFile);

				SamplePane untitled = workbench.Tabs.ActivePane!;

				Assert.IsTrue(untitled.IsUntitled);

				untitled.Editor.Text = "scratch notes";
				untitled.Editor.CaretOffset = 7;

				Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, pane.FilePath, new TextRange(2, 0))));
				Assert.AreSame(pane, workbench.Tabs.ActivePane);

				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreSame(untitled, workbench.Tabs.ActivePane);
				Assert.AreEqual(7, untitled.Editor.CaretOffset);
			}
		);
	}

	// The tab of util.lua is closed after the caret left it, so only the history still knows the place.
	private static async Task<string> LeaveAClosedPlaceInAsync(SampleWorkbench workbench, string path)
	{
		SamplePane script = workbench.LuaPane();

		script.Editor.CaretOffset = 40;
		workbench.Tabs.ActivePane = script;

		Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, path, new TextRange(3, 0))));
		Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, script.FilePath, new TextRange(0, 0))));

		workbench.Tabs.RemovePane(workbench.Tabs.Panes.Single(candidate => candidate.FilePath == path));

		return script.FilePath;
	}

	[TestMethod]
	public async Task Back_AfterTheExplorerRenamedTheFile_OpensTheRenamedFile()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");
				string renamedPath = Path.Combine(directory.Path, "lib", "tools.lua");

				await LeaveAClosedPlaceInAsync(workbench, utilPath);
				await workbench.Entries.RenameEntryAsync(utilPath, "tools.lua");
				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreEqual(renamedPath, workbench.Tabs.ActivePane?.FilePath);
				Assert.AreEqual(3, workbench.Tabs.ActivePane?.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task Back_AfterTheExplorerRenamedTheFolder_OpensTheFileBelowIt()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");
				string movedPath = Path.Combine(directory.Path, "library", "util.lua");

				await LeaveAClosedPlaceInAsync(workbench, utilPath);
				await workbench.Entries.RenameEntryAsync(Path.Combine(directory.Path, "lib"), "library");
				await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

				Assert.AreEqual(movedPath, workbench.Tabs.ActivePane?.FilePath);
			}
		);
	}

	[TestMethod]
	public async Task Forward_AfterTheExplorerDeletedTheFile_HasNoPlaceOfIt_AndBackStillWorks()
	{
		using var directory = new TemporaryFolder("sample-");
		string trash = $"{directory.Path}.Trash";

		try
		{
			await SampleTestHost.RunWorkbenchAsync(
				directory,

				async workbench =>
				{
					SamplePane script = workbench.LuaPane();
					string utilPath = Path.Combine(directory.Path, "lib", "util.lua");

					script.Editor.CaretOffset = 40;
					workbench.Tabs.ActivePane = script;

					// The jump to util.lua leaves the place of the script behind, and Back leaves the place of util.lua ahead.
					Assert.IsTrue(await workbench.Tabs.NavigateToAsync(new SampleLocation(string.Empty, utilPath, new TextRange(3, 0))));
					await AssertCompletedAsync(workbench, SampleCommandIds.GoBack);

					workbench.Tabs.RemovePane(workbench.Tabs.Panes.Single(candidate => candidate.FilePath == utilPath));

					Assert.IsTrue(workbench.Tabs.History.CanGoForward);

					await workbench.Entries.DeleteEntryAsync(utilPath);

					// The delete dropped the place of the file and left the one of the script.
					Assert.IsFalse(workbench.Tabs.History.CanGoForward);
					Assert.AreEqual(40, script.Editor.CaretOffset);
				}
			);
		}
		finally
		{
			TemporaryFolder.DeleteBestEffort(trash);
		}
	}

	[TestMethod]
	public async Task NavigateTo_ToAFileThatDoesNotExist_RecordsNoPlace()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.Tabs.ActivePane = workbench.LuaPane();

				Assert.IsFalse(
					await workbench.Tabs.NavigateToAsync(
						new SampleLocation(string.Empty, Path.Combine(directory.Path, "missing.lua"), new TextRange(0, 0))
					)
				);

				Assert.IsFalse(workbench.Tabs.History.CanGoBack);
			}
		);
	}

	// The press has a place and no key, as the press of a dead key has, so only the binding by position can name it.
	[TestMethod]
	public async Task Back_AndForward_RunFromThePlacesOfTheBracketKeys()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				PrepareScript(workbench, pane);

				int usage = pane.Editor.CaretOffset;

				await GoToDefinitionAsync(workbench, pane);

				int definition = pane.Editor.CaretOffset;

				await DispatchAsync(workbench, new KeyPress(key: null, position: KeyCode.LeftBracket, modifiers: KeyModifiers.Alt));
				Assert.AreEqual(usage, pane.Editor.CaretOffset);

				await DispatchAsync(workbench, new KeyPress(key: null, position: KeyCode.RightBracket, modifiers: KeyModifiers.Alt));
				Assert.AreEqual(definition, pane.Editor.CaretOffset);
			}
		);
	}

	private static async Task DispatchAsync(SampleWorkbench workbench, KeyPress press)
	{
		var ran = new TaskCompletionSource<CommandRunResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		void Handle(object? sender, CommandRunCompletedEventArgs e) => ran.TrySetResult(e.Result);

		workbench.Commands.Runner.CommandRunCompleted += Handle;

		try
		{
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, workbench.Commands.KeyBindings.Dispatch(press));

			CommandRunResult result = await ran.Task.WaitAsync(TimeSpan.FromSeconds(10));

			Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		}
		finally
		{
			workbench.Commands.Runner.CommandRunCompleted -= Handle;
		}
	}
}
