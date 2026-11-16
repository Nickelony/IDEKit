using Nickelony.Toolkit.FileOperations;
using System.IO;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.DragAndDrop.Adapters;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.Undo;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the tree list of the explorer over a real folder: nested creation, undo, and drag and drop inside the tree
/// and from the system.
/// </summary>
[STATestClass]
public sealed class SampleExplorerTests
{
	private const TransferEffects MoveOrCopy = TransferEffects.Move | TransferEffects.Copy;

	[TestMethod]
	public async Task CreateFile_WithANestedName_MakesTheFoldersAndOpensTheFile_AndUndoRemovesWhatItMade()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string created = Path.Combine(path1: directory.Path, path2: "notes", path3: "deep", path4: "todo.txt");

				await workbench.Entries.CreateFileAsync(directory.Path, "notes/deep/todo.txt");

				Assert.IsTrue(File.Exists(created));
				Assert.AreEqual(created, workbench.Tabs.ActivePane?.FilePath);

				UndoResult undo = await workbench.Explorer.Service.History.UndoAsync();

				Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
				Assert.IsFalse(File.Exists(created));
				Assert.IsFalse(Directory.Exists(Path.Combine(directory.Path, "notes")));
				Assert.DoesNotContain(pane => pane.FilePath == created, workbench.Tabs.Panes);
			}
		);
	}

	[TestMethod]
	public async Task DeleteEntry_OfAFileAndOfAFolder_GoesToTheTrash_AndUndoPutsEachBackWithItsContent()
	{
		using var directory = new TemporaryDirectory("sample-");
		string trash = $"{directory.Path}.Trash";

		try
		{
			await SampleTestHost.RunWorkbenchAsync(
				directory,

				async workbench =>
				{
					string readme = Path.Combine(directory.Path, "README.md");
					string lib = Path.Combine(directory.Path, "lib");
					string util = Path.Combine(lib, "util.lua");

					string readmeText = File.ReadAllText(readme);
					string utilText = File.ReadAllText(util);

					await workbench.Entries.DeleteEntryAsync(readme);
					await workbench.Entries.DeleteEntryAsync(lib);

					Assert.IsFalse(File.Exists(readme));
					Assert.IsFalse(Directory.Exists(lib));
					Assert.AreEqual(2, workbench.Explorer.Service.History.UndoDescriptions.Count);

					Assert.AreEqual(UndoOutcome.Applied, (await workbench.Explorer.Service.History.UndoAsync()).Outcome);
					Assert.AreEqual(utilText, File.ReadAllText(util));
					Assert.IsFalse(File.Exists(readme));

					Assert.AreEqual(UndoOutcome.Applied, (await workbench.Explorer.Service.History.UndoAsync()).Outcome);
					Assert.AreEqual(readmeText, File.ReadAllText(readme));
					Assert.IsEmpty(Directory.GetFiles(trash, "*", SearchOption.AllDirectories));
				}
			);
		}
		finally
		{
			TemporaryDirectory.DeleteBestEffort(trash);
		}
	}

	[TestMethod]
	public async Task DeleteEntry_OfAFileWithUnsavedText_IsRefused_AndKeepsTheFileAndItsTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				SamplePane pane = await workbench.Tabs.OpenAsync(readme);

				pane.Editor.Text = "text that nobody saved";

				await workbench.Entries.DeleteEntryAsync(readme);

				Assert.IsTrue(File.Exists(readme));
				Assert.Contains(open => open == pane, workbench.Tabs.Panes);
				Assert.AreEqual(0, workbench.Explorer.Service.History.UndoDescriptions.Count);

				Assert.Contains("has unsaved changes", workbench.StatusBar.Message);
			}
		);
	}

	[TestMethod]
	public async Task RenameEntry_OfAnOpenFile_MovesTheFileThroughTheStore_SoItsTabFollows()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string renamed = Path.Combine(directory.Path, "GUIDE.md");

				SamplePane pane = await workbench.Tabs.OpenAsync(readme);

				await workbench.Entries.RenameEntryAsync(readme, "GUIDE.md");

				Assert.IsTrue(File.Exists(renamed));
				Assert.IsFalse(File.Exists(readme));

				await SampleTestHost.WaitUntilAsync(() => pane.FilePath == renamed, "The tab did not follow the rename.");
			}
		);
	}

	[TestMethod]
	[DataRow(false, TransferOutcome.Canceled, 1)]
	[DataRow(true, TransferOutcome.Completed, 1)]
	public async Task DraggingAFileOntoAFolder_AsksOnceBeforeItMoves_AndAnswerNoChangesNothing(
		bool answer,
		TransferOutcome expected,
		int expectedQuestions
	)
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string lib = Path.Combine(directory.Path, "lib");

				SampleExplorer explorer = workbench.Explorer;
				int questions = 0;

				explorer.MoveQuestion = request =>
				{
					questions++;
					Assert.Contains("README.md", SampleExplorer.DescribeMove(request));

					return Task.FromResult(answer);
				};

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The explorer did not list the file.");

				DropResult drop = DropOnto(workbench, entry: readme, folder: lib, modifiers: InputModifiers.None);
				TransferResult result = await drop.Completion;

				Assert.AreEqual(expected, result.Outcome);
				Assert.AreEqual(expectedQuestions, questions);
				Assert.AreEqual(answer, File.Exists(Path.Combine(lib, "README.md")));
				Assert.AreEqual(!answer, File.Exists(readme));
			}
		);
	}

	[TestMethod]
	public async Task ACopyAndAMoveAfterTheUserStoppedTheQuestion_NeverAsk()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string lib = Path.Combine(directory.Path, "lib");

				SampleExplorer explorer = workbench.Explorer;
				int questions = 0;

				explorer.MoveQuestion = _ =>
				{
					questions++;
					return Task.FromResult(false);
				};

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The explorer did not list the file.");

				TransferResult copy = await DropOnto(workbench, entry: readme, folder: lib, modifiers: InputModifiers.Control).Completion;

				Assert.AreEqual(TransferOutcome.Completed, copy.Outcome);
				Assert.AreEqual(0, questions);

				explorer.AsksBeforeMove = false;
				File.Delete(Path.Combine(lib, "README.md"));

				TransferResult move = await DropOnto(workbench, entry: readme, folder: lib, modifiers: InputModifiers.None).Completion;

				Assert.AreEqual(TransferOutcome.Completed, move.Outcome);
				Assert.AreEqual(0, questions);
				Assert.IsTrue(File.Exists(Path.Combine(lib, "README.md")));
			}
		);
	}

	[TestMethod]
	public async Task CreateFile_WhoseNameIsTaken_ReportsItAndChangesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await workbench.Entries.CreateFileAsync(directory.Path, "README.md");

				Assert.Contains("README.md", workbench.StatusBar.Message);
				Assert.AreEqual(1, Directory.GetFiles(directory.Path, "README.md").Length);
			}
		);
	}

	[TestMethod]
	public async Task DraggingAFileOntoAFolder_MovesItThroughTheStore_SoItsTabFollows()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				string lib = Path.Combine(directory.Path, "lib");
				string moved = Path.Combine(lib, "README.md");

				SamplePane pane = await workbench.Tabs.OpenAsync(readme);
				SampleExplorer explorer = workbench.Explorer;

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(readme) >= 0, "The explorer did not list the file.");

				explorer.Controller.SelectKeys([readme]);
				explorer.Coordinator.HandlePress(explorer.Controller.FindRowIndex(readme), InputModifiers.None);

				SystemDragRequest request = explorer.Coordinator.StartDrag()!;
				DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);
				DropHit overLib = new(ItemIndex: explorer.Controller.FindRowIndex(lib), Fraction: 0.5, Offset: 40.0, SegmentIndex: -1);

				TransferEffects effect = explorer.Coordinator.HandleDragOver(
					payload,
					hit: overLib,
					modifiers: InputModifiers.None,
					allowedEffects: MoveOrCopy,
					pointerY: 100.0,
					viewportHeight: 400.0
				);

				DropResult drop = explorer.Coordinator.HandleDrop(payload, hit: overLib, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

				explorer.Coordinator.HandleDragFinished(drop.Effect);
				TransferResult result = await drop.Completion;

				Assert.AreEqual(TransferEffects.Move, effect);
				Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
				Assert.IsTrue(File.Exists(moved));
				Assert.IsFalse(File.Exists(readme));

				await SampleTestHost.WaitUntilAsync(() => pane.FilePath == moved, "The tab did not follow the drag.");
				await SampleTestHost.WaitUntilAsync(() => explorer.SelectedPath == moved, "The tree did not select the moved file.");
			}
		);
	}

	[TestMethod]
	[DataRow(FileConflictPolicy.Overwrite, "from the system", 1)]
	[DataRow(FileConflictPolicy.Cancel, "sample readme", 1)]
	[DataRow(FileConflictPolicy.KeepBoth, "sample readme", 2)]
	public async Task DroppingAFileWhoseNameIsTaken_AsksOnceAndFollowsTheAnswer(FileConflictPolicy answer, string expectedText, int expectedCount)
	{
		using var directory = new TemporaryDirectory("sample-");
		using var elsewhere = new TemporaryDirectory("sample-outside-");

		string outside = Path.Combine(elsewhere.Path, "README.md");
		File.WriteAllText(outside, "from the system");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string readme = Path.Combine(directory.Path, "README.md");
				File.WriteAllText(readme, "sample readme");

				int questions = 0;

				workbench.Explorer.ConflictResolver.Decide = conflicts =>
				{
					questions += conflicts.Count;
					return Task.FromResult(answer);
				};

				DragPayload files = workbench.DragHub.ReadPayload(null, [outside], null);

				DropResult drop = workbench.Explorer.Coordinator.HandleDrop(
					payload: files,
					hit: DropHit.None,
					modifiers: InputModifiers.None,
					allowedEffects: TransferEffects.Copy
				);

				_ = await drop.Completion;

				Assert.AreEqual(1, questions);
				Assert.AreEqual(expectedText, File.ReadAllText(readme));
				Assert.AreEqual(expectedCount, Directory.GetFiles(directory.Path, "README*.md").Length);
			}
		);
	}

	[TestMethod]
	public async Task DroppingFilesFromTheSystemOnAFolder_CopiesThemIn_AndDraggingOutOffersTheirPaths()
	{
		using var directory = new TemporaryDirectory("sample-");
		using var elsewhere = new TemporaryDirectory("sample-outside-");

		string outside = Path.Combine(elsewhere.Path, "dropped.txt");
		File.WriteAllText(outside, "x");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleExplorer explorer = workbench.Explorer;
				string lib = Path.Combine(directory.Path, "lib");

				await SampleTestHost.WaitUntilAsync(() => explorer.Controller.FindRowIndex(lib) >= 0, "The explorer did not list the folder.");

				DragPayload files = workbench.DragHub.ReadPayload(null, [outside], null);
				DropHit overLib = new(ItemIndex: explorer.Controller.FindRowIndex(lib), Fraction: 0.5, Offset: 40.0, SegmentIndex: -1);

				DropResult drop = explorer.Coordinator.HandleDrop(
					payload: files,
					hit: overLib,
					modifiers: InputModifiers.None,
					allowedEffects: TransferEffects.Copy
				);

				TransferResult result = await drop.Completion;

				string dropped = Path.Combine(lib, "dropped.txt");

				Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
				Assert.IsTrue(File.Exists(dropped));
				Assert.IsTrue(File.Exists(outside));

				await explorer.Controller.ExpandAsync(lib);

				await SampleTestHost.WaitUntilAsync(
					() => explorer.Controller.FindRowIndex(dropped) >= 0,
					"The explorer did not list the copied file."
				);

				explorer.Controller.SelectKeys([dropped]);
				explorer.Coordinator.HandlePress(explorer.Controller.FindRowIndex(dropped), InputModifiers.None);

				SystemDragRequest? request = explorer.Coordinator.StartDrag();

				Assert.IsNotNull(request);
				Assert.AreSequenceEqual([dropped], [.. request.FilePaths]);
			}
		);
	}

	private static DropResult DropOnto(SampleWorkbench workbench, string entry, string folder, InputModifiers modifiers)
	{
		SampleExplorer explorer = workbench.Explorer;

		explorer.Controller.SelectKeys([entry]);
		explorer.Coordinator.HandlePress(explorer.Controller.FindRowIndex(entry), InputModifiers.None);

		SystemDragRequest request = explorer.Coordinator.StartDrag()!;
		DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);
		DropHit overFolder = new(ItemIndex: explorer.Controller.FindRowIndex(folder), Fraction: 0.5, Offset: 40.0, SegmentIndex: -1);

		_ = explorer.Coordinator.HandleDragOver(
			payload,
			hit: overFolder,
			modifiers,
			allowedEffects: MoveOrCopy,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		DropResult drop = explorer.Coordinator.HandleDrop(payload, hit: overFolder, modifiers, allowedEffects: MoveOrCopy);

		explorer.Coordinator.HandleDragFinished(drop.Effect);
		return drop;
	}
}
