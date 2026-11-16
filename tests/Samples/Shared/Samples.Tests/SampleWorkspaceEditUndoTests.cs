using System.IO;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Undo;
using Nickelony.Toolkit.Undo.Commands;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the undo of a rename that changed two documents, which the command runner groups into one step
/// of both histories.
/// </summary>
[STATestClass]
public sealed class SampleWorkspaceEditUndoTests
{
	[TestMethod]
	public async Task ARenameAcrossTwoTabs_UndoesAndRedoesInOneStep()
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

				string scriptAfter = script.Editor.Text;
				string moduleAfter = module.Editor.Text;

				Assert.Contains("function util.yell(text)", moduleAfter);
				Assert.Contains("util.yell(", scriptAfter);

				UndoHistory scriptHistory = workbench.Undo.GetHistory(SampleDocuments.UriOf(script.FilePath));
				UndoHistory moduleHistory = workbench.Undo.GetHistory(SampleDocuments.UriOf(module.FilePath));

				Assert.AreEqual("Rename symbol to", scriptHistory.NextUndoDescription);
				Assert.AreEqual("Rename symbol to", moduleHistory.NextUndoDescription);

				UndoResult undone = await workbench.Undo.UndoAsync(moduleHistory);

				Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
				Assert.AreEqual(moduleBefore, module.Editor.Text);
				Assert.AreEqual(scriptBefore, script.Editor.Text);

				UndoResult redone = await workbench.Undo.RedoAsync(scriptHistory);

				Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
				Assert.AreEqual(moduleAfter, module.Editor.Text);
				Assert.AreEqual(scriptAfter, script.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ARenameAcrossTwoTabs_RefusesTheUndoOnceATabWasTypedInAndNamesTheBlocker()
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

				script.Editor.Document.Insert(script.Editor.Document.TextLength, "\n-- typed after the rename");

				UndoHistory scriptHistory = workbench.Undo.GetHistory(SampleDocuments.UriOf(script.FilePath));
				UndoHistory moduleHistory = workbench.Undo.GetHistory(SampleDocuments.UriOf(module.FilePath));

				UndoResult refused = await workbench.Undo.UndoAsync(moduleHistory);

				Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
				Assert.AreSame(scriptHistory, refused.BlockingHistory);
				Assert.AreEqual(1, refused.BlockingEntryCount);
				Assert.Contains("function util.yell(text)", module.Editor.Text);

				// The typing is the newest step of its file, so undoing it first leaves the rename as the newest step.
				Assert.AreEqual(UndoOutcome.Applied, (await workbench.Undo.UndoAsync(scriptHistory)).Outcome);
				Assert.AreEqual(UndoOutcome.Applied, (await workbench.Undo.UndoAsync(moduleHistory)).Outcome);
				Assert.DoesNotContain("util.yell(", script.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task TheUndoCommand_TakesBackTheRenameOfTheActiveTab_AndTitlesItWithTheStep()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane script = workbench.LuaPane();
				SamplePane module = await workbench.Tabs.OpenAsync(Path.Combine(workbench.Files.Root, "lib", "util.lua"));

				string scriptBefore = script.Editor.Text;

				module.Editor.CaretOffset = module.Editor.Text.IndexOf("function util.shout", StringComparison.Ordinal) + "function util.sh".Length;

				await workbench.Commands.RenameSymbolAsync("yell");

				workbench.Tabs.ActivePane = module;

				Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(UndoCommandSet.UndoCommandId, out CommandDescriptor? undo));
				Assert.AreEqual("Undo Rename symbol to", undo.GetContextTitle());

				CommandRunResult undone = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId));

				Assert.AreEqual(CommandRunOutcome.Completed, undone.Outcome, undone.Message);
				Assert.AreEqual(scriptBefore, script.Editor.Text);
				Assert.Contains("function util.shout(text)", module.Editor.Text);

				CommandRunResult redone = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(UndoCommandSet.RedoCommandId));

				Assert.AreEqual(CommandRunOutcome.Completed, redone.Outcome, redone.Message);
				Assert.Contains("function util.yell(text)", module.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ABlockedRename_CanBeUndoneInTheFileAloneOrDiscarded()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane script = workbench.LuaPane();
				SamplePane module = await workbench.Tabs.OpenAsync(Path.Combine(workbench.Files.Root, "lib", "util.lua"));

				string scriptRenamed;

				module.Editor.CaretOffset = module.Editor.Text.IndexOf("function util.shout", StringComparison.Ordinal) + "function util.sh".Length;

				await workbench.Commands.RenameSymbolAsync("yell");

				scriptRenamed = script.Editor.Text;
				script.Editor.Document.Insert(script.Editor.Document.TextLength, "\n-- typed after the rename");
				workbench.Tabs.ActivePane = module;

				CommandRunResult blocked = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId));

				Assert.Contains("refused", blocked.Value?.GetRawText()!);

				CommandRunResult here = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.UndoHereOnly));

				Assert.AreEqual(CommandRunOutcome.Completed, here.Outcome, here.Message);
				Assert.Contains("function util.shout(text)", module.Editor.Text);
				Assert.Contains("util.yell(", script.Editor.Text);

				UndoHistory moduleHistory = workbench.Undo.GetHistory(SampleDocuments.UriOf(module.FilePath));

				Assert.IsFalse(moduleHistory.CanUndo);
				Assert.IsTrue(moduleHistory.CanRedo);
				Assert.AreNotEqual(scriptRenamed, script.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task TheDiscardCommand_DropsTheBlockedStepWithoutRunningIt()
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

				workbench.Tabs.ActivePane = module;

				CommandRunResult discarded = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.DiscardStep));

				Assert.AreEqual(CommandRunOutcome.Completed, discarded.Outcome, discarded.Message);
				Assert.Contains("function util.yell(text)", module.Editor.Text);
				Assert.IsFalse(workbench.Undo.GetHistory(SampleDocuments.UriOf(module.FilePath)).CanUndo);
				Assert.IsFalse(workbench.Undo.GetHistory(SampleDocuments.UriOf(script.FilePath)).CanUndo);
			}
		);
	}

	[TestMethod]
	public async Task TheEditorGesture_UndoesTheRenameThatChangedTwoTabs()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane script = workbench.LuaPane();
				SamplePane module = await workbench.Tabs.OpenAsync(Path.Combine(workbench.Files.Root, "lib", "util.lua"));

				string scriptBefore = script.Editor.Text;

				module.Editor.CaretOffset = module.Editor.Text.IndexOf("function util.shout", StringComparison.Ordinal) + "function util.sh".Length;

				await workbench.Commands.RenameSymbolAsync("yell");

				Assert.IsTrue(module.Editor.Undo());

				await SampleTestHost.WaitUntilAsync(
					() => script.Editor.Text == scriptBefore,
					"The gesture did not undo the rename in the other tab."
				);

				Assert.Contains("function util.shout(text)", module.Editor.Text);
			}
		);
	}
}
