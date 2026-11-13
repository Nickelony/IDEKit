using System.IO;
using Nickelony.Toolkit.Commands;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the undo of a rename that changed two documents, which the command runner scopes as one step.</summary>
[STATestClass]
public sealed class SampleWorkspaceEditUndoTests
{
	[TestMethod]
	public async Task TheUndoWorkspaceEditCommand_TakesBackARenameAcrossTwoTabs_InOneStep()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane script = workbench.LuaPane();
				SamplePane module = await workbench.Tabs.OpenAsync(Path.Combine(workbench.Files.Root, "lib", "util.lua"));

				string scriptBefore = script.Editor.Text;
				string moduleBefore = module.Editor.Text;

				module.Editor.CaretOffset = module.Editor.Text.IndexOf("function util.shout", StringComparison.Ordinal) + "function util.sh".Length;

				await workbench.Commands.RenameSymbolAsync("yell");

				Assert.Contains("function util.yell(text)", module.Editor.Text);
				Assert.Contains("util.yell(", script.Editor.Text);

				CommandRunResult undone = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.UndoWorkspaceEdit));

				Assert.AreEqual(CommandRunOutcome.Completed, undone.Outcome, undone.Message);
				Assert.AreEqual(moduleBefore, module.Editor.Text);
				Assert.AreEqual(scriptBefore, script.Editor.Text);

				StringAssert.Contains(workbench.StatusBar.Message, "Undid");
			}
		);
	}

	[TestMethod]
	public async Task TheUndoWorkspaceEditCommand_AfterATabWasTypedIn_IsUnavailableAndNamesTheFile()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane script = workbench.LuaPane();
				SamplePane module = await workbench.Tabs.OpenAsync(Path.Combine(workbench.Files.Root, "lib", "util.lua"));

				module.Editor.CaretOffset = module.Editor.Text.IndexOf("function util.shout", StringComparison.Ordinal) + "function util.sh".Length;

				await workbench.Commands.RenameSymbolAsync("yell");

				script.Editor.Text += "\n-- typed after the rename";

				CommandRunResult undone = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.UndoWorkspaceEdit));

				Assert.AreEqual(CommandRunOutcome.Unavailable, undone.Outcome);
				StringAssert.Contains(undone.Message, "sample.lua");
				Assert.Contains("function util.yell(text)", module.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task TheUndoWorkspaceEditCommand_WithNothingToUndo_IsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				CommandRunResult undone = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.UndoWorkspaceEdit));
				Assert.AreEqual(CommandRunOutcome.Unavailable, undone.Outcome);
			}
		);
	}
}
