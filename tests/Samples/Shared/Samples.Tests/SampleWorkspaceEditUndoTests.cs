using System.IO;
using Nickelony.Toolkit.Undo;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the undo of a rename that changed two documents, which the command runner groups into one step of both histories.</summary>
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

				await SampleTestHost.WaitUntilAsync(() => script.Editor.Text == scriptBefore, "The gesture did not undo the rename in the other tab.");
				Assert.Contains("function util.shout(text)", module.Editor.Text);
			}
		);
	}
}
