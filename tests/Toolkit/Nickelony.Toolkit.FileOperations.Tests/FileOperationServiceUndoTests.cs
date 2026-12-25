namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileOperationServiceUndoTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileOperationService CreateService(UndoHistory? history = null) =>
		new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, history: history);

	[TestMethod]
	public async Task UndoAsync_WhenTheTokenIsCanceledBeforeTheFirstStep_ReportsCanceledAndKeepsTheEntry()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		using CancellationTokenSource source = new();
		await source.CancelAsync();

		UndoResult undo = await service.History.UndoAsync(source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, undo.Outcome);
		Assert.IsTrue(service.History.CanUndo);

		Assert.AreSequenceEqual(["a.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task UndoAsync_WhenTheFirstStepFails_RefusesWithTheMessageAndKeepsTheEntry()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a/b.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_tree.FailWhen = (verb, path) => verb == "delete";

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("delete failed", undo.Message!);
		Assert.IsTrue(service.History.CanUndo);

		_tree.FailWhen = null;

		undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.IsEmpty(_tree.Paths());
	}

	[TestMethod]
	public async Task UndoAsync_WhenTheInverseStopsAfterAStep_FailsAndEndsTheHistoryWithABarrier()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a/b.txt", isFolder: false, cancellationToken: CancellationToken.None);

		// The undo deletes the file and then the folder, and the folder delete fails.
		_tree.FailWhen = (verb, path) => verb == "delete" && path.EndsWith('a');

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, undo.Outcome);
		Assert.IsFalse(service.History.CanUndo);
		Assert.IsFalse(service.History.CanRedo);

		UndoResult next = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, next.Outcome);
		Assert.Contains("failed undo of \"Create b.txt\"", next.Message!);
	}

	[TestMethod]
	public async Task AStepOfAnItemThatIsInUse_IsRefusedBeforeItsOtherEntriesRun()
	{
		var tracker = new UndoTracker();
		FileOperationService service = CreateService(tracker.CreateHistory("files"));
		_ = _tree.AddFile("a.txt");

		bool isMarked = true;

		using (tracker.BeginGroup("Move and mark"))
		{
			_ = await service.RenameAsync(Path.Combine(_tree.Root, "a.txt"), "b.txt", cancellationToken: CancellationToken.None);
			service.History.Record(UndoEntryFactory.Create("Mark", undo: () => isMarked = false, redo: () => isMarked = true));
		}

		_tree.HeldItem = _tree.PathOf("b.txt");
		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("\"b.txt\" is in use", undo.Message!);
		Assert.IsTrue(isMarked, "Nothing of the step ran.");

		_tree.HeldItem = null;
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);

		_tree.HeldItem = _tree.PathOf("a.txt");
		Assert.AreEqual(UndoOutcome.Refused, (await service.History.RedoAsync()).Outcome);
		Assert.IsFalse(isMarked);

		_tree.HeldItem = null;
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.RedoAsync()).Outcome);
		Assert.AreSequenceEqual(["b.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task AStepWhoseFolderMayNotChange_IsRefusedBeforeItsFirstItemMoves()
	{
		FileOperationService service = CreateService();
		string first = _tree.AddFile("x/a.txt");
		string second = _tree.AddFile("y/b.txt");
		string folder = _tree.AddFolder("d");

		_ = await service.TransferAsync([first, second], folder, FileTransferMode.Move, cancellationToken: CancellationToken.None);

		// The undo moves the second file back first.
		string[] moved = [.. _tree.Paths()];
		_tree.HeldItem = first;

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("\"a.txt\" is in use by another program, or this program may not change it", undo.Message!);
		Assert.AreSequenceEqual(moved, [.. _tree.Paths()]);

		_tree.HeldItem = null;
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);

		string[] restored = [.. _tree.Paths()];
		_tree.HeldItem = Path.Combine(folder, "b.txt");

		Assert.AreEqual(UndoOutcome.Refused, (await service.History.RedoAsync()).Outcome);
		Assert.AreSequenceEqual(restored, [.. _tree.Paths()]);

		_tree.HeldItem = null;
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.RedoAsync()).Outcome);
	}

	[TestMethod]
	public async Task RedoAsync_WhenTheTargetExistsAgain_RefusesAndKeepsTheEntryOnTheRedoList()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		_ = await service.History.UndoAsync();
		_ = _tree.AddFile("a.txt");

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Refused, redo.Outcome);
		Assert.IsTrue(service.History.CanRedo);
	}

	[TestMethod]
	public async Task AnOperationThatCannotBeUndone_RecordsABarrierThatNamesIt()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_ = await service.DeleteAsync([Path.Combine(_tree.Root, "a.txt")], cancellationToken: CancellationToken.None);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, undo.Outcome);
		Assert.AreEqual("Nothing to undo after Delete a.txt.", undo.Message);
	}

	[TestMethod]
	public async Task OperationsInAnOpenGroup_UndoAndRedoAsOneStep()
	{
		UndoTracker tracker = new();
		FileOperationService service = CreateService(tracker.CreateHistory("tree"));
		string file = _tree.AddFile("a.txt");

		using (tracker.BeginGroup("Tidy up"))
		{
			_ = await service.RenameAsync(file, "b.txt", cancellationToken: CancellationToken.None);
			_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "c.txt", isFolder: false, cancellationToken: CancellationToken.None);
		}

		Assert.AreSequenceEqual(["Tidy up"], [.. service.History.UndoSteps.Select(step => step.Description)]);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreEqual("Tidy up", undo.Description);

		Assert.AreSequenceEqual(["a.txt"], [.. _tree.Paths()]);

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		Assert.AreSequenceEqual(["b.txt", "c.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public void AServiceWithoutAHistory_CreatesItsOwn()
	{
		FileOperationService service = CreateService();

		Assert.IsFalse(service.History.CanUndo);
		Assert.IsFalse(service.History.CanRedo);
	}
}
