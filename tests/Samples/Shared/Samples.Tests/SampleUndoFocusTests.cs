using System.IO;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Undo;
using Nickelony.Toolkit.Undo.Commands;
#if AVALONIA
using Avalonia.Input;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using System.Windows.Input;

namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers that Edit > Undo and Redo act on the part of the window that has the keyboard focus: the explorer,
/// or else the document of the focused editor.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleUndoFocusTests
{
	private static async Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string commandId)
	{
		CommandRunResult result = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(commandId));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);

		return result;
	}

	private static UndoHistory ExplorerHistory(SampleWorkbench workbench)
	{
		Assert.IsTrue(workbench.Undo.UndoTracker.TryGetHistory(SampleExplorer.HistoryKey, out UndoHistory? history));
		return history;
	}

	[TestMethod]
	public async Task TheUndoCommands_FollowTheFocusBetweenTheExplorerAndTheDocument()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string original = Path.Combine(workbench.Files.RootFolderPath, "lib", "util.lua");
				string renamed = Path.Combine(workbench.Files.RootFolderPath, "lib", "helpers.lua");

				await workbench.Entries.RenameEntryAsync(original, "helpers.lua");

				Assert.IsTrue(File.Exists(renamed));

				SamplePane script = workbench.LuaPane();
				UndoHistory scriptHistory = workbench.Undo.GetOrCreateHistory(SampleDocuments.UriOf(script.FilePath));

				workbench.Tabs.ActivePane = script;
				script.Editor.Document.Insert(script.Editor.Document.TextLength, "\n-- typed");

				Assert.AreSame(scriptHistory, workbench.Undo.UndoTracker.ActiveHistory, "The focus is in the editor.");

				workbench.Tabs.IsExplorerFocused = true;

				Assert.AreSame(ExplorerHistory(workbench), workbench.Undo.UndoTracker.ActiveHistory, "The focus moved to the explorer.");

				_ = await RunAsync(workbench, UndoCommandSet.UndoCommandId);

				Assert.IsTrue(File.Exists(original), "The undo took the rename back.");
				Assert.IsFalse(File.Exists(renamed));
				Assert.EndsWith("-- typed", script.Editor.Text, "The undo left the document alone.");

				_ = await RunAsync(workbench, UndoCommandSet.RedoCommandId);

				Assert.IsTrue(File.Exists(renamed), "The redo did the rename again.");

				workbench.Tabs.IsExplorerFocused = false;

				Assert.AreSame(scriptHistory, workbench.Undo.UndoTracker.ActiveHistory, "The focus returned to the editor.");

				_ = await RunAsync(workbench, UndoCommandSet.UndoCommandId);

				Assert.DoesNotContain("-- typed", script.Editor.Text, "The undo took the typing back.");
				Assert.IsTrue(File.Exists(renamed), "The undo left the explorer alone.");
			}
		);
	}

	[TestMethod]
	public async Task TheExplorerHistory_StaysActiveWhileTheShownTabChanges_AndWithNoTabOpen()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.Tabs.IsExplorerFocused = true;

				_ = await workbench.Tabs.OpenAsync(Path.Combine(workbench.Files.RootFolderPath, "lib", "util.lua"));

				Assert.AreSame(ExplorerHistory(workbench), workbench.Undo.UndoTracker.ActiveHistory);

				_ = await workbench.Tabs.Closer.CloseAllAsync();

				Assert.AreSame(ExplorerHistory(workbench), workbench.Undo.UndoTracker.ActiveHistory);

				workbench.Tabs.IsExplorerFocused = false;

				Assert.IsNull(workbench.Undo.UndoTracker.ActiveHistory);
			}
		);
	}

	[TestMethod]
	public async Task TheKeyboardFocusOfTheWindow_MakesTheExplorerOrTheEditorTheActiveHistory()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleWorkbench workbench = window.Workbench;
				SamplePane script = workbench.LuaPane();

				await SampleTestHost.WaitUntilAsync(() => window.ExplorerView.IsVisible, "The explorer is not shown.");

#if AVALONIA
				Assert.IsTrue(window.ExplorerView.Focus(NavigationMethod.Tab));
#else
				Assert.IsNotNull(Keyboard.Focus(window.ExplorerView));
#endif

				await SampleTestHost.WaitUntilAsync(() => workbench.Tabs.IsExplorerFocused, "The explorer did not take the focus.");

				Assert.AreSame(ExplorerHistory(workbench), workbench.Undo.UndoTracker.ActiveHistory);

#if AVALONIA
				Assert.IsTrue(script.Editor.TextArea.Focus(NavigationMethod.Tab));
#else
				Assert.IsNotNull(Keyboard.Focus(script.Editor.TextArea));
#endif

				await SampleTestHost.WaitUntilAsync(() => !workbench.Tabs.IsExplorerFocused, "The editor did not take the focus.");

				Assert.AreSame(workbench.Undo.GetOrCreateHistory(SampleDocuments.UriOf(script.FilePath)), workbench.Undo.UndoTracker.ActiveHistory);
			}
		);
	}

	// The window loses the focus of the explorer as it closes, when the workbench is gone already.
	[TestMethod]
	public async Task AWindowThatClosesWithTheFocusInTheExplorer_LeavesTheHistoriesAlone()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleWorkbench workbench = window.Workbench;

				await SampleTestHost.WaitUntilAsync(() => window.ExplorerView.IsVisible, "The explorer is not shown.");

#if AVALONIA
				Assert.IsTrue(window.ExplorerView.Focus(NavigationMethod.Tab));
#else
				Assert.IsNotNull(Keyboard.Focus(window.ExplorerView));
#endif

				await SampleTestHost.WaitUntilAsync(() => workbench.Tabs.IsExplorerFocused, "The explorer did not take the focus.");

				window.Close();

				await SampleTestHost.WaitUntilAsync(() => !window.IsVisible, "The window did not close.");
				await SampleTestHost.WaitUntilAsync(() => !workbench.Tabs.IsExplorerFocused, "The explorer kept the focus.");
			}
		);
	}
}
