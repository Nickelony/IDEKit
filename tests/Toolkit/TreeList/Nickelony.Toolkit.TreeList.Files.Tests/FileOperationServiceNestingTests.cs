namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileOperationServiceNestingTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly List<string> _journal = [];
	private readonly List<FoldersChangedEventArgs> _changes = [];

	private FileOperationService CreateService(bool withParticipant = false)
	{
		FileOperationService service = new(
			fileSystem: _tree,
			namePolicy: FileNamePolicy.Windows,
			participants: withParticipant ? [new RecordingParticipant("docs", _journal)] : null,
			nesting: new FileNestingPolicy(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive)
		);

		service.FoldersChanged += (_, e) => _changes.Add(e);

		return service;
	}

	[TestMethod]
	public async Task RenameAsync_OfAFile_RenamesTheNestedFilesAndTheUndoPutsThemAllBack()
	{
		string parent = _tree.AddFile("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile("Index.razor");

		FileOperationService service = CreateService();

		FileOperationResult result = await service.RenameAsync(parent, "Clicker.razor", CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		CollectionAssert.AreEqual(new[] { "Clicker.razor", "Clicker.razor.cs", "Index.razor" }, _tree.Paths().ToArray());

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		CollectionAssert.AreEqual(new[] { "Counter.razor", "Counter.razor.cs", "Index.razor" }, _tree.Paths().ToArray());

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		CollectionAssert.AreEqual(new[] { "Clicker.razor", "Clicker.razor.cs", "Index.razor" }, _tree.Paths().ToArray());
	}

	[TestMethod]
	public async Task RenameAsync_TellsTheParticipantsAboutEveryRenamedFile()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		_ = await CreateService(withParticipant: true).RenameAsync(parent, "Clicker.razor", CancellationToken.None);

		CollectionAssert.AreEqual(
			new[]
			{
				"docs prepare Move Clicker.razor",
				"docs complete Move Clicker.razor",
				"docs prepare Move Clicker.razor.cs",
				"docs complete Move Clicker.razor.cs",
			},

			_journal.ToArray()
		);
	}

	[TestMethod]
	public async Task RenameAsync_ReportsTheMoveOfEveryFileToTheTree()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		_ = await CreateService().RenameAsync(parent, "Clicker.razor", CancellationToken.None);

		FoldersChangedEventArgs change = _changes.Single();

		CollectionAssert.AreEquivalent(new[] { _tree.PathOf("Clicker.razor"), _tree.PathOf("Clicker.razor.cs") }, change.CreatedPaths.ToArray());
		CollectionAssert.AreEquivalent(new[] { parent, _tree.PathOf("Counter.razor.cs") }, change.DeletedPaths.ToArray());
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheNewNameOfANestedFileIsTaken_RenamesTheRestAndKeepsThatFile()
	{
		string parent = _tree.AddFile("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile("Clicker.razor.cs");

		FileOperationResult result = await CreateService().RenameAsync(parent, "Clicker.razor", CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		CollectionAssert.AreEqual(new[] { "Clicker.razor", "Clicker.razor.cs", "Counter.razor.cs" }, _tree.Paths().ToArray());
	}

	[TestMethod]
	public async Task RenameAsync_OfACaseOnlyChange_RenamesTheNestedFilesToo()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		FileOperationResult result = await CreateService().RenameAsync(parent, "counter.razor", CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		CollectionAssert.AreEqual(new[] { "counter.razor", "counter.razor.cs" }, _tree.Paths().ToArray());
	}
}
