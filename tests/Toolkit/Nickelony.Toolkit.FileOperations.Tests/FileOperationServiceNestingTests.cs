namespace Nickelony.Toolkit.FileOperations.Tests;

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

		FileOperationResult result = await service.RenameAsync(parent, "Clicker.razor", cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["Clicker.razor", "Clicker.razor.cs", "Index.razor"], [.. _tree.Paths()]);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreSequenceEqual(["Counter.razor", "Counter.razor.cs", "Index.razor"], [.. _tree.Paths()]);

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		Assert.AreSequenceEqual(["Clicker.razor", "Clicker.razor.cs", "Index.razor"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task RenameAsync_TellsTheParticipantsAboutEveryRenamedFile()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		_ = await CreateService(withParticipant: true).RenameAsync(parent, "Clicker.razor", cancellationToken: CancellationToken.None);

		Assert.AreSequenceEqual(
			[
				"docs prepare Move Clicker.razor",
				"docs complete Move Clicker.razor",
				"docs prepare Move Clicker.razor.cs",
				"docs complete Move Clicker.razor.cs",
			],

			[.. _journal]
		);
	}

	[TestMethod]
	public async Task RenameAsync_ReportsTheMoveOfEveryFileToTheTree()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		_ = await CreateService().RenameAsync(parent, "Clicker.razor", cancellationToken: CancellationToken.None);

		FoldersChangedEventArgs change = _changes.Single();

		Assert.AreSequenceEqual(
			[_tree.PathOf("Clicker.razor"), _tree.PathOf("Clicker.razor.cs")],
			[.. change.CreatedPaths],
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		Assert.AreSequenceEqual(
			[parent, _tree.PathOf("Counter.razor.cs")],
			[.. change.DeletedPaths],
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheNewNameOfANestedFileIsTaken_RenamesTheRestAndKeepsThatFile()
	{
		string parent = _tree.AddFile("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile("Clicker.razor.cs");

		FileOperationResult result = await CreateService().RenameAsync(parent, "Clicker.razor", cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["Clicker.razor", "Clicker.razor.cs", "Counter.razor.cs"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task RenameAsync_OfACaseOnlyChange_RenamesTheNestedFilesToo()
	{
		string parent = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		FileOperationResult result = await CreateService().RenameAsync(parent, "counter.razor", cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["counter.razor", "counter.razor.cs"], [.. _tree.Paths()]);
	}
}
