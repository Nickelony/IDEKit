using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileOperationServiceTrashTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly List<string> _journal = [];

	private FileOperationService CreateService(IFileTrash? trash, params IFileOperationParticipant[] participants) =>
		new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, participants, conflictResolver: null, history: null, trash);

	private FolderFileTrash CreateTrash() => new(_tree, _tree.PathOf(".trash"));

	private string[] Remaining() => [.. _tree.Paths().Where(path => !path.StartsWith(".trash", StringComparison.Ordinal))];

	[TestMethod]
	public async Task DeleteAsync_WithATrash_MovesTheItemsIntoTheTrashAndUndoRestoresThem()
	{
		FileOperationService service = CreateService(CreateTrash());
		string folder = _tree.AddFolder("src");

		_ = _tree.AddFile("src/a.txt", length: 4);
		string file = _tree.AddFile("b.txt", length: 7);

		FileOperationResult result = await service.DeleteAsync([folder, file], cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(0, Remaining().Length);
		Assert.AreEqual(1, service.History.UndoSteps.Count);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreSequenceEqual(["b.txt", "src", "src/a.txt"], Remaining());

		Assert.AreEqual(4, _tree.GetFileLength(_tree.PathOf("src/a.txt")));
		Assert.AreEqual(7, _tree.GetFileLength(file));
	}

	[TestMethod]
	public async Task RedoAsync_OfATrashedDelete_TrashesAgainAndTheNextUndoRestoresFromTheNewTrashItem()
	{
		FileOperationService service = CreateService(CreateTrash());
		string file = _tree.AddFile("a.txt", length: 2);

		_ = await service.DeleteAsync([file], cancellationToken: CancellationToken.None);
		_ = await service.History.UndoAsync();

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		Assert.AreEqual(0, Remaining().Length);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreSequenceEqual(["a.txt"], Remaining());
	}

	[TestMethod]
	public async Task DeleteAsync_WithoutATrash_DeletesForGoodAndEndsTheHistoryOfTheItem()
	{
		FileOperationService service = CreateService(trash: null);
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "x.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		FileOperationResult result = await service.DeleteAsync([Path.Combine(_tree.Root, "a.txt")], cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["x.txt"], [.. _tree.Paths()]);
		Assert.AreSequenceEqual(["Create x.txt"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task DeletePermanentlyAsync_WithATrash_DeletesForGoodAndEndsTheHistoryOfTheItem()
	{
		FileOperationService service = CreateService(CreateTrash());
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "x.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		FileOperationResult result = await service.DeletePermanentlyAsync([Path.Combine(_tree.Root, "a.txt")], CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["x.txt"], [.. _tree.Paths()]);
		Assert.AreSequenceEqual(["Create x.txt"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task UndoAsync_OfATrashedDeleteWhoseNameWasTakenSince_IsRefusedAndKeepsBothItems()
	{
		FileOperationService service = CreateService(CreateTrash());
		string file = _tree.AddFile("a.txt", length: 1);

		_ = await service.DeleteAsync([file], cancellationToken: CancellationToken.None);
		_ = _tree.AddFile("a.txt", length: 9);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("already exists", undo.Message!);
		Assert.IsTrue(service.History.CanUndo);

		Assert.AreEqual(9, _tree.GetFileLength(file));
	}

	[TestMethod]
	public async Task UndoAsync_OfATrashedDeleteWhoseTrashItemIsGone_IsRefused()
	{
		FileOperationService service = CreateService(CreateTrash());
		string file = _tree.AddFile("a.txt");

		_ = await service.DeleteAsync([file], cancellationToken: CancellationToken.None);
		_tree.Delete(_tree.PathOf(".trash"), onlyIfEmpty: false);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("gone from the trash", undo.Message!);
		Assert.IsFalse(service.History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfATrashedDeleteWhoseFolderIsGone_IsRefused()
	{
		FileOperationService service = CreateService(CreateTrash());
		_ = _tree.AddFolder("src");
		string file = _tree.AddFile("src/a.txt");

		_ = await service.DeleteAsync([file], cancellationToken: CancellationToken.None);
		_tree.Delete(_tree.PathOf("src"), onlyIfEmpty: false);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("src", undo.Message!);
		Assert.IsTrue(service.History.CanUndo);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheTrashFailsOnTheSecondItem_ReportsPartialAndUndoRestoresTheFirst()
	{
		FileOperationService service = CreateService(CreateTrash());

		string first = _tree.AddFile("a.txt");
		string second = _tree.AddFile("b.txt");

		_tree.FailWhen = (verb, path) => verb == "move" && path.EndsWith("b.txt", StringComparison.OrdinalIgnoreCase);

		FileOperationResult result = await service.DeleteAsync([first, second], cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.AreSequenceEqual(["b.txt"], Remaining());

		_tree.FailWhen = null;
		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreSequenceEqual(["a.txt", "b.txt"], Remaining());
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheTrashThrowsAnotherExceptionOnTheThirdItem_KeepsTheFirstTwoUndoableAndReportsTheException()
	{
		var broken = new COMException("The shell refused the item.");
		var trash = new ThrowingTrash(CreateTrash(), throwAt: 3, broken);
		List<Exception> faults = [];
		List<FoldersChangedEventArgs> changes = [];

		FileOperationService service = new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, trash: trash, reportFault: faults.Add);
		service.FoldersChanged += (_, e) => changes.Add(e);

		string[] files = [_tree.AddFile("a.txt"), _tree.AddFile("b.txt"), _tree.AddFile("c.txt")];
		FileOperationResult result = await service.DeleteAsync(files, cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.AreEqual(broken.Message, result.Message);
		Assert.HasCount(1, changes);
		Assert.AreSequenceEqual([broken], faults);
		Assert.AreSequenceEqual(["c.txt"], Remaining());

		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);
		Assert.AreSequenceEqual(["a.txt", "b.txt", "c.txt"], Remaining());
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheReporterOfTheFaultThrowsToo_StillKeepsWhatRanUndoable()
	{
		var trash = new ThrowingTrash(CreateTrash(), throwAt: 2, new COMException("The shell refused the item."));

		FileOperationService service = new(
			fileSystem: _tree,
			namePolicy: FileNamePolicy.Windows,
			trash: trash,
			reportFault: _ => throw new InvalidOperationException("log is closed")
		);

		string[] files = [_tree.AddFile("a.txt"), _tree.AddFile("b.txt")];
		FileOperationResult result = await service.DeleteAsync(files, cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);
		Assert.AreSequenceEqual(["a.txt", "b.txt"], Remaining());
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheTrashFailsOnTheOnlyItem_FailsAndKeepsTheItem()
	{
		FileOperationService service = CreateService(CreateTrash());
		string file = _tree.AddFile("a.txt");

		_tree.FailWhen = (verb, path) => verb == "move";

		FileOperationResult result = await service.DeleteAsync([file], cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Failed, result.Outcome);
		Assert.AreSequenceEqual(["a.txt"], Remaining());
		Assert.AreEqual(0, service.History.UndoSteps.Count);
	}

	[TestMethod]
	public async Task AParticipant_SeesATrashedDeleteAsADeleteAndItsRestoreAsARestore()
	{
		var participant = new RecordingParticipant("host", _journal);

		FileOperationService service = CreateService(CreateTrash(), participant);
		string file = _tree.AddFile("a.txt");

		_ = await service.DeleteAsync([file], cancellationToken: CancellationToken.None);
		_ = await service.History.UndoAsync();

		Assert.AreSequenceEqual(
			["host prepare Delete a.txt", "host complete Delete a.txt", "host prepare Restore a.txt", "host complete Restore a.txt"],
			_journal
		);
	}

	[TestMethod]
	public async Task DeleteAsync_WithATrash_TellsTheTreeThatTheFolderChangedAndUndoTellsItAgain()
	{
		FileOperationService service = CreateService(CreateTrash());
		List<FoldersChangedEventArgs> changes = [];

		service.FoldersChanged += (_, e) => changes.Add(e);
		string file = _tree.AddFile("a.txt");

		_ = await service.DeleteAsync([file], cancellationToken: CancellationToken.None);
		_ = await service.History.UndoAsync();

		Assert.HasCount(2, changes);

		Assert.AreSequenceEqual([file], [.. changes[0].DeletedPaths]);
		Assert.AreSequenceEqual([file], [.. changes[1].CreatedPaths]);
	}

	[TestMethod]
	public void PlanDelete_IntoTheTrash_IsReversibleAndMarksEachStep()
	{
		FileOperationPlanner planner = new(_tree, FileNamePolicy.Windows);
		string file = _tree.AddFile("a.txt");

		FileOperationPlan plan = planner.PlanDelete([file], toTrash: true);

		Assert.IsTrue(plan.IsReversible);
		Assert.IsTrue(plan.Steps.All(step => step is { Kind: FileOperationStepKind.Delete, ToTrash: true }));
		Assert.IsFalse(planner.PlanDelete([file]).IsReversible);
	}

	private sealed class ThrowingTrash(IFileTrash inner, int throwAt, Exception failure) : IFileTrash
	{
		private int _count;

		public string MoveToTrash(string path) => ++_count == throwAt ? throw failure : inner.MoveToTrash(path);

		public bool CanRestore(string token) => inner.CanRestore(token);

		public void Restore(string token, string path) => inner.Restore(token, path);
	}
}
