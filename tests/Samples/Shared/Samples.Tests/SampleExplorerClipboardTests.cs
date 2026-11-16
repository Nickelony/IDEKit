using Nickelony.Toolkit.FileOperations;
using System.IO;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.Undo;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Drives cut, copy and paste in the explorer of the real window through the keys of its controller and a clipboard
/// in memory.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleExplorerClipboardTests
{
	private static void Press(SampleExplorer explorer, TreeListKeyKind key) =>
		Assert.IsTrue(explorer.Controller.HandleKey(key, InputModifiers.Control, 10), $"The explorer did not use {key}.");

	private static void Focus(SampleExplorer explorer, string path) =>
		explorer.Controller.SelectRow(explorer.Controller.FindRowIndex(path), InputModifiers.None);

	// The window reveals the file of its first tab in the explorer once the UI thread is idle, and that would move the selection under a test that has begun.
	private static Task WaitForTheStartingRevealAsync(SampleWindow window)
	{
		return SampleTestHost.WaitUntilAsync(
			() => window.Workbench.Tabs.ActivePane is { } pane && window.Workbench.Explorer.SelectedPath == pane.FilePath,
			"The explorer did not reveal the file of the first tab."
		);
	}

	[TestMethod]
	public async Task CopyThenPaste_CopiesTheFileIntoTheFolderUnderTheFocus_AndSelectsTheCopy()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleExplorer explorer = window.Workbench.Explorer;
				FakeFileClipboard clipboard = new();

				await WaitForTheStartingRevealAsync(window);

				string readme = Path.Combine(directory.Path, "README.md");
				string lib = Path.Combine(directory.Path, "lib");
				string copy = Path.Combine(lib, "README.md");

				explorer.UseClipboard(clipboard);

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The explorer did not list the file.");

				Focus(explorer, readme);
				Press(explorer, TreeListKeyKind.Copy);

				Assert.IsFalse(clipboard.Content?.IsCut);

				Focus(explorer, lib);
				Press(explorer, TreeListKeyKind.Paste);

				await SampleTestHost.WaitUntilAsync(() => File.Exists(copy), "The paste did not copy the file.");
				await SampleTestHost.WaitUntilAsync(() => explorer.SelectedPath == copy, "The explorer did not select the pasted file.");

				Assert.IsTrue(File.Exists(readme));
				Assert.IsNotNull(clipboard.Content);
			}
		);
	}

	[TestMethod]
	public async Task CutThenPaste_MovesTheFileThroughTheStore_SoItsTabFollows_AndUndoMovesItBack()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleExplorer explorer = window.Workbench.Explorer;
				FakeFileClipboard clipboard = new();

				await WaitForTheStartingRevealAsync(window);

				string readme = Path.Combine(directory.Path, "README.md");
				string lib = Path.Combine(directory.Path, "lib");
				string moved = Path.Combine(lib, "README.md");

				explorer.UseClipboard(clipboard);

				SamplePane pane = await window.Workbench.Tabs.OpenAsync(readme);

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(lib) >= 0, "The explorer did not list the folder.");

				Focus(explorer, readme);
				Press(explorer, TreeListKeyKind.Cut);

				Assert.IsTrue(clipboard.Content?.IsCut);

				Focus(explorer, lib);
				Press(explorer, TreeListKeyKind.Paste);

				await SampleTestHost.WaitUntilAsync(() => pane.FilePath == moved, "The tab did not follow the pasted move.");

				Assert.IsFalse(File.Exists(readme));

				await SampleTestHost.WaitUntilAsync(() => clipboard.Content is null, "The paste did not empty the clipboard.");

				UndoResult undo = await explorer.Service.History.UndoAsync();

				Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
				Assert.IsTrue(File.Exists(readme));
			}
		);
	}

	[TestMethod]
	public async Task Paste_OntoAFileInAFolder_GoesIntoThatFolder_AndAsksTheConflictQuestionOnce()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleExplorer explorer = window.Workbench.Explorer;
				FakeFileClipboard clipboard = new();

				await WaitForTheStartingRevealAsync(window);

				string readme = Path.Combine(directory.Path, "README.md");
				string util = Path.Combine(directory.Path, "lib", "util.lua");
				string taken = Path.Combine(directory.Path, "lib", "README.md");

				int questions = 0;

				File.WriteAllText(taken, "old");
				File.WriteAllText(readme, "new");

				explorer.UseClipboard(clipboard);

				explorer.ConflictResolver.Decide = conflicts =>
				{
					questions += conflicts.Count;
					return Task.FromResult(FileConflictPolicy.Overwrite);
				};

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(util) >= 0, "The explorer did not list the file.");

				Focus(explorer, readme);
				Press(explorer, TreeListKeyKind.Copy);

				Focus(explorer, util);
				Press(explorer, TreeListKeyKind.Paste);

				await SampleTestHost.WaitUntilAsync(
					() => File.Exists(taken) && File.ReadAllText(taken) == "new",
					"The paste did not replace the file."
				);

				Assert.AreEqual(1, questions);
			}
		);
	}

	[TestMethod]
	public async Task APasteWithNothingOnTheClipboard_ChangesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleExplorer explorer = window.Workbench.Explorer;

				await WaitForTheStartingRevealAsync(window);

				string[] before = Directory.GetFileSystemEntries(directory.Path, "*", SearchOption.AllDirectories);

				explorer.UseClipboard(new FakeFileClipboard());

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.RowCount > 0, "The explorer did not list the folder.");

				Press(explorer, TreeListKeyKind.Paste);
				await Task.Delay(100);

				Assert.AreSequenceEqual(
					before,
					Directory.GetFileSystemEntries(directory.Path, "*", SearchOption.AllDirectories),
					Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
				);
			}
		);
	}
}
