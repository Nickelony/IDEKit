namespace Nickelony.Toolkit.TreeList.Files.Tests;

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
		_ = await service.CreateAsync(parentFolder: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		using CancellationTokenSource source = new();
		await source.CancelAsync();

		UndoResult undo = await service.History.UndoAsync(source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, undo.Outcome);
		Assert.IsTrue(service.History.CanUndo);

		CollectionAssert.AreEqual(new[] { "a.txt" }, _tree.Paths().ToArray());
	}

	[TestMethod]
	public async Task UndoAsync_WhenTheFirstStepFails_RefusesWithTheMessageAndKeepsTheEntry()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolder: _tree.Root, rawInput: "a/b.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_tree.FailWhen = (verb, path) => verb == "delete";

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		StringAssert.Contains(undo.Message, "delete failed");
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
		_ = await service.CreateAsync(parentFolder: _tree.Root, rawInput: "a/b.txt", isFolder: false, cancellationToken: CancellationToken.None);

		// The undo deletes the file and then the folder, and the folder delete fails.
		_tree.FailWhen = (verb, path) => verb == "delete" && path.EndsWith('a');

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, undo.Outcome);
		Assert.IsFalse(service.History.CanUndo);
		Assert.IsFalse(service.History.CanRedo);

		UndoResult next = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, next.Outcome);
		StringAssert.Contains(next.Message, "failed undo of \"Create b.txt\"");
	}

	[TestMethod]
	public async Task RedoAsync_WhenTheTargetExistsAgain_RefusesAndKeepsTheEntryOnTheRedoList()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolder: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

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
		_ = await service.CreateAsync(parentFolder: _tree.Root, rawInput: "x.txt", isFolder: false, cancellationToken: CancellationToken.None);
		string file = _tree.AddFile("a.txt");

		_ = await service.DeleteAsync([file], CancellationToken.None);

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
			_ = await service.RenameAsync(file, "b.txt", CancellationToken.None);
			_ = await service.CreateAsync(parentFolder: _tree.Root, rawInput: "c.txt", isFolder: false, cancellationToken: CancellationToken.None);
		}

		CollectionAssert.AreEqual(new[] { "Tidy up" }, service.History.UndoDescriptions.ToArray());

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreEqual("Tidy up", undo.Description);

		CollectionAssert.AreEqual(new[] { "a.txt" }, _tree.Paths().ToArray());

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		CollectionAssert.AreEqual(new[] { "b.txt", "c.txt" }, _tree.Paths().ToArray());
	}

	[TestMethod]
	public void AServiceWithoutAHistory_CreatesItsOwn()
	{
		FileOperationService service = CreateService();

		Assert.IsFalse(service.History.CanUndo);
		Assert.IsFalse(service.History.CanRedo);
	}
}
