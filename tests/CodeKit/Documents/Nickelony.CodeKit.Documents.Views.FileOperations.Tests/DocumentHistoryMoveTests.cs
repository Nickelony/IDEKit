using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

/// <summary>
/// Covers that the undo histories follow a file that the file tree moves while the store tracks no document of it.
/// </summary>
[TestClass]
public sealed class DocumentHistoryMoveTests
{
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TheUndoOfAnEdit_AfterTheTreeMovedTheFileThatIsNotOpen_ChangesThatFileAndNoOtherAtItsOldName(bool isFolder)
	{
		await using DocumentFileTestHost host = new();
		using DocumentHistoryTracker histories = new(host.Coordinator);
		FileOperationService service = CreateService(host, histories);

		string file = host.Write(Path.Combine("lib", "a.txt"), "edited");
		UndoHistory history = RecordEdit(histories, file);
		string lib = Path.GetDirectoryName(file)!;
		string moved = isFolder ? Path.Combine(host.Folder, "core", "a.txt") : Path.Combine(lib, "b.txt");

		_ = await service.RenameAsync(isFolder ? lib : file, isFolder ? "core" : "b.txt");
		_ = host.Write(Path.Combine("lib", "a.txt"), "edited");

		UndoResult undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
		Assert.AreEqual("initial", File.ReadAllText(moved));
		Assert.AreEqual("edited", File.ReadAllText(file));
	}

	[TestMethod]
	public async Task TheUndoOfAnEdit_AfterTheTreeAndTheCoordinatorMovedItsFolderThereAndBack_Runs()
	{
		await using DocumentFileTestHost host = new();
		using DocumentHistoryTracker histories = new(host.Coordinator);
		FileOperationService service = CreateService(host, histories);

		string file = host.Write(Path.Combine("lib", "a.txt"), "edited");
		UndoHistory history = RecordEdit(histories, file);
		string lib = Path.GetDirectoryName(file)!;
		string core = Path.Combine(host.Folder, "core");

		_ = await service.RenameAsync(lib, "core");
		_ = await host.Coordinator.RenameFolderAsync(new DocumentFolderRenameRequest(core, lib));
		_ = await host.Coordinator.RenameFolderAsync(new DocumentFolderRenameRequest(lib, core));
		_ = await service.History.UndoAsync();

		UndoResult undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
		Assert.AreEqual("initial", File.ReadAllText(file));
	}

	[TestMethod]
	public async Task TheUndoOfAnEditOfALostFile_AfterTheTreeMovedAnotherFolderToItsPlace_LeavesTheFileThatCameWithIt()
	{
		await using DocumentFileTestHost host = new();
		using DocumentHistoryTracker histories = new(host.Coordinator);
		FileOperationService service = CreateService(host, histories);

		string lost = host.Write(Path.Combine("lib", "a.txt"), "edited");
		UndoHistory history = RecordEdit(histories, lost);
		string lib = Path.GetDirectoryName(lost)!;

		Directory.Delete(lib, recursive: true);
		_ = host.Write(Path.Combine("other", "a.txt"), "edited");
		_ = await service.RenameAsync(Path.Combine(host.Folder, "other"), "lib");

		UndoResult undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.AreEqual("edited", File.ReadAllText(lost));

		_ = await service.History.UndoAsync();
		_ = host.Write(Path.Combine("lib", "a.txt"), "edited");

		undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
		Assert.AreEqual("initial", File.ReadAllText(lost));
	}

	private static FileOperationService CreateService(DocumentFileTestHost host, DocumentHistoryTracker histories) =>
		new(host.FileSystem, history: histories.UndoTracker.GetOrCreateHistory("tree"));

	private static UndoHistory RecordEdit(DocumentHistoryTracker histories, string path)
	{
		UndoHistory history = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(path));
		history.Record(histories.CreateTextEntry(history, "Edit", beforeText: "initial", afterText: "edited"));

		return history;
	}
}
