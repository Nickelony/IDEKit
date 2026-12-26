namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Covers an operation on several items of which another program took one away: the undo brings back the others.
/// </summary>
[TestClass]
public sealed class FileOperationServiceMissingItemTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly UndoTracker _tracker = new();
	private readonly FileOperationService _service;

	public FileOperationServiceMissingItemTests()
	{
		_service = new(
			fileSystem: _tree,
			namePolicy: FileNamePolicy.Windows,
			history: _tracker.CreateHistory("tree"),
			trash: new FolderFileTrash(_tree, _tree.PathOf(".trash"))
		);
	}

	private UndoHistory History => _service.History;

	private string[] Files() => [.. _tree.Paths().Where(path => path.EndsWith(".txt", StringComparison.Ordinal) && !path.StartsWith(".trash", StringComparison.Ordinal))];

	private Task<FileOperationResult> TransferAsync(FileTransferMode mode, params string[] items) =>
		_service.TransferAsync([.. items.Select(_tree.PathOf)], _tree.AddFolder("d"), mode, cancellationToken: CancellationToken.None);

	private void Lose(string relative) => _tree.Delete(_tree.PathOf(relative), onlyIfEmpty: false);

	[TestMethod]
	public async Task UndoAsync_OfAMoveThatLostAnItem_MovesTheOthersBackAndNamesTheItem()
	{
		_ = _tree.AddFile("x/a.txt");
		_ = _tree.AddFile("x/b.txt");
		_ = _tree.AddFile("y/c.txt");
		_ = await TransferAsync(FileTransferMode.Move, "x/a.txt", "x/b.txt", "y/c.txt");

		Assert.AreSequenceEqual(["Move 3 items"], [.. History.UndoSteps.Select(step => step.Description)]);
		Lose("d/b.txt");

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Incomplete, undo.Outcome, undo.Message);
		Assert.Contains("nothing undoes Move b.txt", undo.Message!);
		Assert.Contains("\"b.txt\" is gone", undo.Message!);
		Assert.AreSequenceEqual(["x/a.txt", "y/c.txt"], Files());

		Assert.AreEqual(UndoOutcome.Applied, (await History.RedoAsync()).Outcome);
		Assert.AreSequenceEqual(["d/a.txt", "d/c.txt"], Files());

		Assert.AreEqual(UndoOutcome.Incomplete, (await History.UndoAsync()).Outcome, "The step still says what it cannot take back.");
		Assert.AreSequenceEqual(["x/a.txt", "y/c.txt"], Files());
	}

	[TestMethod]
	public async Task UndoAsync_OfADeleteWhoseTrashLostAnItem_RestoresTheOthers()
	{
		string[] files = [_tree.AddFile("a.txt"), _tree.AddFile("b.txt"), _tree.AddFile("c.txt")];
		_ = await _service.DeleteAsync(files, cancellationToken: CancellationToken.None);
		Lose(_tree.Paths().Single(path => path.EndsWith("/b.txt", StringComparison.Ordinal)));

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Incomplete, undo.Outcome, undo.Message);
		Assert.Contains("nothing undoes Delete b.txt", undo.Message!);
		Assert.Contains("gone from the trash", undo.Message!);
		Assert.AreSequenceEqual(["a.txt", "c.txt"], Files());

		Assert.AreEqual(UndoOutcome.Applied, (await History.RedoAsync()).Outcome);
		Assert.IsEmpty(Files());

		Assert.AreEqual(UndoOutcome.Incomplete, (await History.UndoAsync()).Outcome);
		Assert.AreSequenceEqual(["a.txt", "c.txt"], Files());
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyThatLostAnItem_DeletesTheOtherCopies()
	{
		_ = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");
		_ = await TransferAsync(FileTransferMode.Copy, "a.txt", "b.txt");
		Lose("d/a.txt");

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Incomplete, undo.Outcome, undo.Message);
		Assert.Contains("nothing undoes Copy a.txt", undo.Message!);
		Assert.AreSequenceEqual(["a.txt", "b.txt"], Files());
	}

	[TestMethod]
	public async Task UndoAsync_OfARenameWithNestedFilesThatLostOne_RenamesTheOthersBack()
	{
		FileOperationService service = new(
			fileSystem: _tree,
			namePolicy: FileNamePolicy.Windows,
			nesting: new FileNestingPolicy([new FileNestingRule("*.ts", ["${capture}.js", "${capture}.js.map"])])
		);

		string file = _tree.AddFile("a.ts");
		_ = _tree.AddFile("a.js");
		_ = _tree.AddFile("a.js.map");
		_ = await service.RenameAsync(file, "b.ts", cancellationToken: CancellationToken.None);
		Lose("b.js");

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Incomplete, undo.Outcome, undo.Message);
		Assert.Contains("nothing undoes Rename a.js to b.js", undo.Message!);
		Assert.AreSequenceEqual(["a.js.map", "a.ts"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task UndoAsync_OfARenameOfTheCaseWhoseFileIsGone_SaysSoAndLeavesTheTemporaryNameOut()
	{
		_ = await _service.RenameAsync(_tree.AddFile("a.txt"), "A.txt", cancellationToken: CancellationToken.None);
		Lose("A.txt");

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.AreEqual("\"A.txt\" is gone.", undo.Message);
		Assert.IsFalse(History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfAMoveThatLostEveryItem_IsRefusedAndTheStepLeaves()
	{
		_ = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");
		_ = await TransferAsync(FileTransferMode.Move, "a.txt", "b.txt");
		Lose("d");

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("is gone", undo.Message!);
		Assert.IsFalse(History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfAMoveWhoseOtherItemIsTaken_IsRefusedAndMovesNothing()
	{
		_ = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");
		_ = _tree.AddFile("c.txt");
		_ = await TransferAsync(FileTransferMode.Move, "a.txt", "b.txt", "c.txt");
		Lose("d/a.txt");
		_ = _tree.AddFile("b.txt", length: 9);

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("\"b.txt\" already exists", undo.Message!);
		Assert.AreSequenceEqual(["b.txt", "d/b.txt", "d/c.txt"], Files());
		Assert.IsTrue(History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfAMoveOfWhichOneItemFails_MovesTheOthersForwardAgain()
	{
		_ = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");
		_ = await TransferAsync(FileTransferMode.Move, "a.txt", "b.txt");
		_tree.FailWhen = (verb, path) => verb == "move" && path == _tree.PathOf("d/a.txt");

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.AreSequenceEqual(["d/a.txt", "d/b.txt"], Files());

		_tree.FailWhen = null;
		Assert.AreEqual(UndoOutcome.Applied, (await History.UndoAsync()).Outcome);
		Assert.AreSequenceEqual(["a.txt", "b.txt"], Files());
	}

	[TestMethod]
	public async Task RedoAsync_OfAMoveThatLostAnItem_IsRefusedAndKeepsTheStep()
	{
		_ = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");
		_ = await TransferAsync(FileTransferMode.Move, "a.txt", "b.txt");
		_ = await History.UndoAsync();
		Lose("a.txt");

		UndoResult redo = await History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Refused, redo.Outcome);
		Assert.Contains("Move a.txt: \"a.txt\" is gone", redo.Message!);
		Assert.AreSequenceEqual(["b.txt"], Files());
		Assert.IsTrue(History.CanRedo);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task UndoAsync_WhileTheDriveIsAway_IsRefusedAndRunsOnceItIsBack(bool isDelete)
	{
		string first = _tree.AddFile("a.txt");
		string second = _tree.AddFile("b.txt");

		_ = isDelete
			? await _service.DeleteAsync([first, second], cancellationToken: CancellationToken.None)
			: await TransferAsync(FileTransferMode.Move, "a.txt", "b.txt");

		_tree.IsAway = true;
		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains($"The folder \"{Path.GetPathRoot(_tree.Root)}\" is gone", undo.Message!);
		Assert.IsTrue(History.CanUndo);

		_tree.IsAway = false;
		Assert.AreEqual(UndoOutcome.Applied, (await History.UndoAsync()).Outcome);
		Assert.AreSequenceEqual(["a.txt", "b.txt"], Files());
	}

	// The entry of the host tells nothing of the files, so what is in the way could be its own work, and a missing item is not.
	[TestMethod]
	public async Task AMissingItem_BesideAnEntryOfTheHost_EndsNeitherTheUndoNorTheStep()
	{
		bool isMarked = true;

		_ = _tree.AddFile("x/a.txt");
		_ = _tree.AddFile("x/b.txt");

		using (_tracker.BeginGroup("Move and mark"))
		{
			_ = await TransferAsync(FileTransferMode.Move, "x/a.txt", "x/b.txt");
			History.Record(UndoEntryFactory.Create("Mark", undo: () => isMarked = false, redo: () => isMarked = true));
		}

		Assert.AreEqual(UndoOutcome.Applied, (await History.UndoAsync()).Outcome);
		Lose("x/b.txt");

		UndoResult redo = await History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Refused, redo.Outcome, redo.Message);
		Assert.Contains("\"b.txt\" is gone", redo.Message!);
		Assert.IsFalse(isMarked);

		_ = _tree.AddFile("x/b.txt");
		Assert.AreEqual(UndoOutcome.Applied, (await History.RedoAsync()).Outcome);
		Lose("d/b.txt");

		UndoResult undo = await History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Incomplete, undo.Outcome, undo.Message);
		Assert.Contains("nothing undoes Move b.txt", undo.Message!);
		Assert.IsFalse(isMarked);
		Assert.AreSequenceEqual(["x/a.txt"], Files());
	}

	[TestMethod]
	public async Task AnOperationOnSeveralItems_IsOneStepOfItsAuthorOrAPartOfTheOpenGroup()
	{
		_ = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");
		string[] files = [_tree.PathOf("a.txt"), _tree.PathOf("b.txt")];

		_ = await _service.TransferAsync(files, _tree.AddFolder("d"), FileTransferMode.Copy, author: "ada", cancellationToken: CancellationToken.None);

		UndoStep step = History.UndoSteps.Single();
		Assert.AreEqual("Copy 2 items", step.Description);
		Assert.AreSequenceEqual(["ada"], step.Authors);

		using (_tracker.BeginGroup("Tidy up", author: "bob"))
			_ = await _service.TransferAsync(files, _tree.AddFolder("e"), FileTransferMode.Move, author: "ada", cancellationToken: CancellationToken.None);

		Assert.AreSequenceEqual(["Tidy up", "Copy 2 items"], [.. History.UndoSteps.Select(one => one.Description)]);
		Assert.AreSequenceEqual(["bob"], History.UndoSteps[0].Authors);
	}
}
