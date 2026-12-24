namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Covers what the undo of a creation needs: nothing in the created items but what the step itself left there.
/// </summary>
[TestClass]
public sealed class FileOperationServiceCreationUndoTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly UndoTracker _tracker = new();

	private FileOperationService CreateService() =>
		new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, history: _tracker.CreateHistory("tree"));

	private Task<FileOperationResult> CreateAsync(FileOperationService service, string rawInput, bool isFolder = false) =>
		service.CreateAsync(parentFolderPath: _tree.Root, rawInput, isFolder, cancellationToken: CancellationToken.None);

	[TestMethod]
	public async Task UndoAsync_WhenAFileOfSomeoneElseIsInACreatedFolder_IsRefusedAndRunsOnceItIsGone()
	{
		FileOperationService service = CreateService();

		_ = await CreateAsync(service, "a/b/c.txt");
		string foreign = _tree.AddFile("a/b/foreign.txt", length: 3);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.Contains("\"b\" is not empty", undo.Message!);
		Assert.AreSequenceEqual(["a", "a/b", "a/b/c.txt", "a/b/foreign.txt"], [.. _tree.Paths()]);

		_tree.Delete(foreign, onlyIfEmpty: false);
		undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
		Assert.IsEmpty(_tree.Paths());
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupWhoseCreatedFileWasFilledSince_IsRefusedBeforeAnySiblingRuns()
	{
		FileOperationService service = CreateService();
		UndoHistory other = _tracker.CreateHistory("text");
		int siblingUndos = 0;

		using (_tracker.BeginGroup("Extract file"))
		{
			_ = await CreateAsync(service, "x.txt");
			other.Record(UndoEntryFactory.Create("Edit", () => siblingUndos++, () => { }));
		}

		_ = _tree.AddFile("x.txt", length: 6);

		UndoResult undo = await other.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.Contains("\"x.txt\" is not empty", undo.Message!);
		Assert.AreEqual(0, siblingUndos);
		Assert.IsTrue(other.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupThatFilledItsOwnFile_RunsBecauseTheSiblingEmptiesIt()
	{
		FileOperationService service = CreateService();

		using (_tracker.BeginGroup("Extract file"))
		{
			_ = await CreateAsync(service, "x.txt");
			_ = _tree.AddFile("x.txt", length: 6);

			service.History.Record(
				UndoEntryFactory.Create("Fill", () => _ = _tree.AddFile("x.txt", length: 0), () => _ = _tree.AddFile("x.txt", length: 6))
			);
		}

		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);
		Assert.IsEmpty(_tree.Paths());

		Assert.AreEqual(UndoOutcome.Applied, (await service.History.RedoAsync()).Outcome);
		Assert.AreEqual(6, _tree.GetFileLength(_tree.PathOf("x.txt")));

		// The redo leaves a new file, whose content belongs to the step as before.
		UndoResult again = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, again.Outcome, again.Message);
		Assert.IsEmpty(_tree.Paths());

		_ = await service.History.RedoAsync();
		_ = _tree.AddFile("x.txt", length: 9);

		Assert.AreEqual(UndoOutcome.Refused, (await service.History.UndoAsync()).Outcome, "Somebody edited the file after the redo.");
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupThatFilledItsOwnFolder_RunsUnlessSomethingElseIsInIt()
	{
		FileOperationService service = CreateService();

		using (_tracker.BeginGroup("Add feature"))
		{
			_ = await CreateAsync(service, "feature", isFolder: true);
			_ = await CreateAsync(service, "feature/a.txt");
			_ = await CreateAsync(service, "feature/b.txt");
		}

		string foreign = _tree.AddFile("feature/foreign.txt");

		Assert.AreEqual(UndoOutcome.Refused, (await service.History.UndoAsync()).Outcome);
		Assert.HasCount(4, _tree.Paths());

		_tree.Delete(foreign, onlyIfEmpty: false);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
		Assert.IsEmpty(_tree.Paths());
	}

	[TestMethod]
	public async Task RevertAsync_OfAGroupThatFilledItsOwnFile_TakesTheFileBack()
	{
		FileOperationService service = CreateService();

		using UndoGroup group = _tracker.BeginGroup("Extract file");

		_ = await CreateAsync(service, "x.txt");
		_ = _tree.AddFile("x.txt", length: 6);
		service.History.Record(UndoEntryFactory.Create("Fill", () => _ = _tree.AddFile("x.txt", length: 0), () => { }));

		UndoResult reverted = await group.RevertAsync();

		Assert.AreEqual(UndoOutcome.Applied, reverted.Outcome, reverted.Message);
		Assert.IsEmpty(_tree.Paths());
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupWhoseOperationsBuildOnEachOther_ChecksEachPathWhenItsTurnComes()
	{
		FileOperationService service = CreateService();
		_ = _tree.AddFile("old.txt", length: 2);

		// At the end of the group, a.txt is another file than the one that the first operation created.
		using (_tracker.BeginGroup("Swap"))
		{
			_ = await CreateAsync(service, "a.txt");
			_ = await service.RenameAsync(_tree.PathOf("a.txt"), "b.txt", cancellationToken: CancellationToken.None);
			_ = await service.RenameAsync(_tree.PathOf("old.txt"), "a.txt", cancellationToken: CancellationToken.None);
		}

		for (int round = 0; round < 2; round++)
		{
			UndoResult undo = await service.History.UndoAsync();

			Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
			Assert.AreSequenceEqual(["old.txt"], [.. _tree.Paths()]);

			UndoResult redo = await service.History.RedoAsync();

			Assert.AreEqual(UndoOutcome.Applied, redo.Outcome, redo.Message);
			Assert.AreSequenceEqual(["a.txt", "b.txt"], [.. _tree.Paths()]);
		}
	}

	[TestMethod]
	public async Task RevertAsync_OfAGroupThatRenamedTheFileItCreated_TakesBothBack()
	{
		FileOperationService service = CreateService();

		using UndoGroup group = _tracker.BeginGroup("Add");

		_ = await CreateAsync(service, "a.txt");
		_ = await service.RenameAsync(_tree.PathOf("a.txt"), "b.txt", cancellationToken: CancellationToken.None);

		UndoResult reverted = await group.RevertAsync();

		Assert.AreEqual(UndoOutcome.Applied, reverted.Outcome, reverted.Message);
		Assert.IsEmpty(_tree.Paths());
	}

	[TestMethod]
	public async Task RevertAsync_WhenSomethingElseIsInTheCreatedFolder_IsRefusedAndKeepsTheStep()
	{
		FileOperationService service = CreateService();

		using UndoGroup group = _tracker.BeginGroup("Add");

		_ = await CreateAsync(service, "a/b.txt");
		_ = _tree.AddFile("a/foreign.txt");

		UndoResult reverted = await group.RevertAsync();

		Assert.AreEqual(UndoOutcome.Refused, reverted.Outcome, reverted.Message);
		Assert.HasCount(3, _tree.Paths());
		Assert.IsTrue(service.History.CanUndo);
	}

	[TestMethod]
	public async Task RedoAsync_OfAGroupWhoseSecondFileExistsAgain_IsRefusedBeforeTheFirstOneIsCreated()
	{
		FileOperationService service = CreateService();

		using (_tracker.BeginGroup("Add files"))
		{
			_ = await CreateAsync(service, "a.txt");
			_ = await CreateAsync(service, "b.txt");
		}

		_ = await service.History.UndoAsync();
		_ = _tree.AddFile("b.txt", length: 5);

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Refused, redo.Outcome, redo.Message);
		Assert.IsTrue(service.History.CanRedo);
		Assert.AreSequenceEqual(["b.txt"], [.. _tree.Paths()]);
	}
}
