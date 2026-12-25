namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileOperationServiceTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly List<FoldersChangedEventArgs> _changes = [];

	private FileOperationService CreateService(IFileConflictResolver? resolver = null, IReadOnlyList<IFileOperationParticipant>? participants = null)
	{
		FileOperationService service = new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, participants, conflictResolver: resolver);
		service.FoldersChanged += (_, e) => _changes.Add(e);

		return service;
	}

	[TestMethod]
	public async Task CreateAsync_CreatesTheNestedItemsAndTellsTheTree()
	{
		FileOperationService service = CreateService();

		FileOperationResult result = await service.CreateAsync(
			parentFolderPath: _tree.Root,
			rawInput: "a/b/c.txt",
			isFolder: false,
			cancellationToken: CancellationToken.None
		);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["a", "a/b", "a/b/c.txt"], [.. _tree.Paths()]);

		Assert.HasCount(1, _changes);
		Assert.IsTrue(_changes[0].CreatedPaths.Contains(_tree.PathOf("a/b/c.txt")));
		Assert.IsEmpty(_changes[0].DeletedPaths);
	}

	[TestMethod]
	public async Task TheOperations_WithoutAToken_RunToTheEnd()
	{
		FileOperationService service = CreateService();
		string target = _tree.AddFolder("target");

		FileOperationResult created = await service.CreateAsync(_tree.Root, "a.txt", isFolder: false);
		FileOperationResult renamed = await service.RenameAsync(_tree.PathOf("a.txt"), "b.txt");
		FileOperationResult copied = await service.TransferAsync([_tree.PathOf("b.txt")], target, FileTransferMode.Copy);
		FileOperationResult deleted = await service.DeleteAsync([_tree.PathOf("b.txt")]);
		FileOperationResult permanent = await service.DeletePermanentlyAsync([_tree.PathOf("target/b.txt")]);

		Assert.IsTrue(created.Succeeded && renamed.Succeeded && copied.Succeeded && deleted.Succeeded && permanent.Succeeded);
		Assert.AreSequenceEqual(["target"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task TheOperations_WithANullArgument_ThrowArgumentNullException()
	{
		FileOperationService service = CreateService();

		// Four members throw at the call and TransferAsync faults its task, which an awaiting caller cannot tell apart.
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.CreateAsync(null!, "a.txt", isFolder: false));
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.CreateAsync(_tree.Root, null!, isFolder: false));
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.RenameAsync(null!, "b.txt"));
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.RenameAsync(_tree.Root, null!));
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.TransferAsync(null!, _tree.Root, FileTransferMode.Copy));
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.TransferAsync([], null!, FileTransferMode.Copy));
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.DeleteAsync(null!));
		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await service.DeletePermanentlyAsync(null!));
	}

	[TestMethod]
	public async Task UndoAsync_OfACreation_RemovesTheCreatedItemsAndRedoCreatesThemAgain()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a/b/c.txt", isFolder: false, cancellationToken: CancellationToken.None);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.IsEmpty(_tree.Paths());

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		Assert.AreSequenceEqual(["a", "a/b", "a/b/c.txt"], [.. _tree.Paths()]);
		Assert.HasCount(3, _changes);
	}

	[TestMethod]
	public async Task UndoAsync_OfACreationWhoseFileWasEdited_IsRefusedAndKeepsTheFile()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "note.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_ = _tree.AddFile("note.txt", length: 12);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.IsTrue(service.History.CanUndo);

		Assert.AreSequenceEqual(["note.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task RenameAsync_RenamesAndUndoMovesBack()
	{
		FileOperationService service = CreateService();
		string file = _tree.AddFile("a.txt");

		FileOperationResult result = await service.RenameAsync(file, "b.txt", cancellationToken: CancellationToken.None);
		UndoResult undo = await service.History.UndoAsync();

		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);

		Assert.AreSequenceEqual(["a.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task RenameAsync_ThatOnlyChangesTheCase_KeepsTheItemAndChangesItsSpelling()
	{
		FileOperationService service = CreateService();
		string file = _tree.AddFile("a.txt");

		FileOperationResult result = await service.RenameAsync(file, "A.txt", cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["A.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task UndoAsync_OfARenameThatOnlyChangedTheCase_RestoresTheSpellingAndRedoChangesItAgain()
	{
		FileOperationService service = CreateService();
		string file = _tree.AddFile("a.txt");

		_ = await service.RenameAsync(file, "A.txt", cancellationToken: CancellationToken.None);

		Assert.IsTrue(service.History.CanUndo);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreSequenceEqual(["a.txt"], [.. _tree.Paths()]);

		UndoResult redo = await service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		Assert.AreSequenceEqual(["A.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task UndoAsync_OfACaseOnlyRenameWhoseItemWasDeletedOutside_IsRefusedWithoutNamingTheTemporaryName()
	{
		FileOperationService service = CreateService();
		string file = _tree.AddFile("a.txt");

		_ = await service.RenameAsync(file, "A.txt", cancellationToken: CancellationToken.None);
		_tree.Delete(_tree.PathOf("A.txt"), onlyIfEmpty: false);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.AreEqual("\"A.txt\" is gone.", undo.Message);
		Assert.IsFalse(service.History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfARenameWhoseOldNameWasTakenMeanwhile_IsRefused()
	{
		FileOperationService service = CreateService();
		string file = _tree.AddFile("a.txt");

		_ = await service.RenameAsync(file, "b.txt", cancellationToken: CancellationToken.None);
		_ = _tree.AddFile("a.txt");

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.AreEqual("\"a.txt\" already exists.", undo.Message);
		Assert.IsTrue(service.History.CanUndo);
	}

	[TestMethod]
	public async Task TransferAsync_MovesAndUndoMovesBack()
	{
		FileOperationService service = CreateService();

		string file = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		FileOperationResult result = await service.TransferAsync(
			sourcePaths: [file],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: CancellationToken.None
		);

		Assert.AreSequenceEqual(["target", "target/a.txt"], [.. _tree.Paths()]);
		_ = await service.History.UndoAsync();

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["a.txt", "target"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task TransferAsync_Copies_AndUndoDeletesTheCopy()
	{
		FileOperationService service = CreateService();

		string file = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = await service.TransferAsync(
			sourcePaths: [file],
			destinationFolderPath: target,
			mode: FileTransferMode.Copy,
			cancellationToken: CancellationToken.None
		);

		Assert.AreSequenceEqual(["a.txt", "target", "target/a.txt"], [.. _tree.Paths()]);
		_ = await service.History.UndoAsync();

		Assert.AreSequenceEqual(["a.txt", "target"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task UndoAsync_OfACopiedFolderThatWasNotTouched_DeletesTheWholeCopy()
	{
		FileOperationService service = CreateService();
		string folder = _tree.AddFolder("X");

		_ = _tree.AddFile("X/a.txt", length: 3);
		_ = _tree.AddFile("X/inner/b.txt", length: 4);

		string target = _tree.AddFolder("T");

		_ = await service.TransferAsync(
			sourcePaths: [folder],
			destinationFolderPath: target,
			mode: FileTransferMode.Copy,
			cancellationToken: CancellationToken.None
		);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreSequenceEqual(["T", "X", "X/a.txt", "X/inner", "X/inner/b.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyWhoseFolderGainedAFile_IsRefusedAndKeepsTheWork()
	{
		FileOperationService service = CreateService();
		string folder = _tree.AddFolder("X");

		_ = _tree.AddFile("X/a.txt", length: 3);

		string target = _tree.AddFolder("T");

		_ = await service.TransferAsync(
			sourcePaths: [folder],
			destinationFolderPath: target,
			mode: FileTransferMode.Copy,
			cancellationToken: CancellationToken.None
		);

		_ = _tree.AddFile("T/X/my-work.txt", length: 40);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("T/X/my-work.txt", _tree.Paths());
		Assert.Contains("T/X/a.txt", _tree.Paths());
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyWhoseFileWasEditedToTheSameLength_IsRefused()
	{
		FileOperationService service = CreateService();

		string file = _tree.AddFile("a.txt", length: 5);
		string target = _tree.AddFolder("T");

		_ = await service.TransferAsync(
			sourcePaths: [file],
			destinationFolderPath: target,
			mode: FileTransferMode.Copy,
			cancellationToken: CancellationToken.None
		);

		_tree.Touch("T/a.txt");

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("T/a.txt", _tree.Paths());
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyThatWasRedone_GuardsTheRecreatedCopy()
	{
		FileOperationService service = CreateService();

		string file = _tree.AddFile("a.txt", length: 5);
		string target = _tree.AddFolder("T");

		_ = await service.TransferAsync(
			sourcePaths: [file],
			destinationFolderPath: target,
			mode: FileTransferMode.Copy,
			cancellationToken: CancellationToken.None
		);

		_ = await service.History.UndoAsync();
		_ = await service.History.RedoAsync();

		_tree.Touch("T/a.txt");

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.Contains("T/a.txt", _tree.Paths());
	}

	[TestMethod]
	public async Task TransferAsync_AsksTheResolverOnceForAllConflictsAndAppliesItsAnswer()
	{
		ScriptedConflictResolver resolver = new(FileConflictPolicy.Skip);
		FileOperationService service = CreateService(resolver);

		string a = _tree.AddFile("a.txt");
		string b = _tree.AddFile("b.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");
		_ = _tree.AddFile("target/b.txt");

		FileOperationResult result = await service.TransferAsync(
			sourcePaths: [a, b],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: CancellationToken.None
		);

		Assert.HasCount(1, resolver.Asked);
		Assert.HasCount(2, resolver.Asked[0]);
		Assert.IsEmpty(result.CompletedSteps);

		Assert.AreEqual(
			2,
			_tree.Paths().Count(path => path.EndsWith(".txt", StringComparison.Ordinal) && !path.StartsWith("target", StringComparison.Ordinal))
		);
	}

	[TestMethod]
	public async Task TransferAsync_WhenTheResolverCancels_ChangesNothing()
	{
		FileOperationService service = CreateService(new ScriptedConflictResolver(FileConflictPolicy.Cancel));

		string a = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");

		FileOperationResult result = await service.TransferAsync(
			sourcePaths: [a],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(FileOperationOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_tree.Log);
	}

	[TestMethod]
	public async Task TransferAsync_WithOverwrite_ReplacesAndEndsTheHistoryOfItsPaths()
	{
		FileOperationService service = CreateService(new ScriptedConflictResolver(FileConflictPolicy.Overwrite));
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "x.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		string a = Path.Combine(_tree.Root, "a.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt", length: 9);

		FileOperationResult result = await service.TransferAsync(
			sourcePaths: [a],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: CancellationToken.None
		);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["Create x.txt"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task TransferAsync_WithOverwriteForTwoItemsOfOneName_LosesNeitherOfThem()
	{
		ScriptedConflictResolver resolver = new(FileConflictPolicy.Overwrite);
		FileOperationService service = CreateService(resolver);

		string first = _tree.AddFile("x/a.txt", length: 1);
		string second = _tree.AddFile("y/a.txt", length: 2);
		string target = _tree.AddFolder("t");

		_ = _tree.AddFile("t/a.txt", length: 3);

		FileOperationResult result = await service.TransferAsync(
			sourcePaths: [first, second],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: CancellationToken.None
		);

		Assert.IsTrue(result.Succeeded);
		Assert.HasCount(2, resolver.Asked[0]);

		Assert.AreSequenceEqual(["t", "t/a copy.txt", "t/a.txt", "x", "y"], [.. _tree.Paths()]);

		Assert.AreEqual(1, _tree.GetFileLength(_tree.PathOf("t/a.txt")));
		Assert.AreEqual(2, _tree.GetFileLength(_tree.PathOf("t/a copy.txt")));
	}

	[TestMethod]
	public async Task DeleteAsync_DeletesPermanentlyAndEndsTheHistoryOfItsPaths()
	{
		FileOperationService service = CreateService();
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "x.txt", isFolder: false, cancellationToken: CancellationToken.None);
		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "src/a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		FileOperationResult result = await service.DeleteAsync([Path.Combine(_tree.Root, "src")], cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.IsFalse(_tree.Paths().Any(path => path.StartsWith("src", StringComparison.Ordinal)));
		Assert.AreSequenceEqual(["Create x.txt"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task AFailedOperation_DoesNotRecordHistoryOrRaiseTheEvent()
	{
		FileOperationService service = CreateService();
		_tree.FailWhen = (verb, path) => true;

		FileOperationResult result = await service.CreateAsync(
			parentFolderPath: _tree.Root,
			rawInput: "a.txt",
			isFolder: false,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(FileOperationOutcome.Failed, result.Outcome);
		Assert.AreEqual(0, service.History.UndoSteps.Count);
		Assert.IsEmpty(_changes);
	}

	[TestMethod]
	public async Task AHandlerOfFoldersChangedThatThrows_IsReportedAndChangesNoOutcome()
	{
		List<Exception> faults = [];
		FileOperationService service = new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, reportFault: faults.Add);
		int later = 0;

		service.FoldersChanged += (_, _) => throw new InvalidOperationException("view is gone");
		service.FoldersChanged += (_, _) => later++;

		FileOperationResult created = await service.CreateAsync(_tree.Root, "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Completed, created.Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.RedoAsync()).Outcome);

		Assert.IsTrue(service.History.CanUndo);
		Assert.AreEqual(3, later, "The other handlers follow every change.");
		Assert.AreSequenceEqual(["view is gone", "view is gone", "view is gone"], [.. faults.Select(fault => fault.Message)]);
	}

	[TestMethod]
	public async Task APartialOperation_RecordsWhatRanSoItCanBeUndone()
	{
		FileOperationService service = CreateService();
		_tree.FailWhen = (verb, path) => verb == "create-file";

		FileOperationResult result = await service.CreateAsync(
			parentFolderPath: _tree.Root,
			rawInput: "a/b.txt",
			isFolder: false,
			cancellationToken: CancellationToken.None
		);

		_tree.FailWhen = null;
		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.IsEmpty(_tree.Paths());
	}

	[TestMethod]
	public async Task AParticipant_FollowsAnOperationThatTheServiceRuns()
	{
		List<string> journal = [];
		FileOperationService service = CreateService(participants: [new RecordingParticipant("doc", journal)]);

		_ = await service.CreateAsync(parentFolderPath: _tree.Root, rawInput: "a.txt", isFolder: false, cancellationToken: CancellationToken.None);

		Assert.AreSequenceEqual(["doc prepare CreateFile a.txt", "doc complete CreateFile a.txt"], journal);
	}

	[TestMethod]
	public async Task AParticipantThatThrowsAfterTheDiskChanged_StillLeavesAnUndoEntryAndTellsTheTree()
	{
		List<string> journal = [];
		RecordingParticipant faulty = new("faulty", journal) { OnComplete = _ => throw new InvalidOperationException("store is closed") };
		FileOperationService service = CreateService(participants: [faulty]);
		string file = _tree.AddFile("a.txt");

		FileOperationResult result = await service.RenameAsync(file, "b.txt", cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.AreEqual("store is closed", result.Message);
		Assert.AreEqual(1, service.History.UndoSteps.Count);
		Assert.HasCount(1, _changes);

		Assert.AreSequenceEqual(["b.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task TransferAsync_WhenTheTokenIsCanceledInsideTheResolver_ReportsCanceledInsteadOfThrowing()
	{
		using CancellationTokenSource source = new();
		FileOperationService service = CreateService(new CancelingResolver(source));

		string a = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");

		FileOperationResult result = await service.TransferAsync(
			sourcePaths: [a],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: source.Token
		);

		Assert.AreEqual(FileOperationOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_tree.Log);
	}

	[TestMethod]
	public async Task TheUndoOfAMove_FollowsTheParticipantsToo()
	{
		List<string> journal = [];
		FileOperationService service = CreateService(participants: [new RecordingParticipant("doc", journal)]);

		string file = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = await service.TransferAsync(
			sourcePaths: [file],
			destinationFolderPath: target,
			mode: FileTransferMode.Move,
			cancellationToken: CancellationToken.None
		);

		journal.Clear();

		_ = await service.History.UndoAsync();

		Assert.AreSequenceEqual(["doc prepare Move a.txt", "doc complete Move a.txt"], journal);
	}

	private sealed class CancelingResolver(CancellationTokenSource source) : IFileConflictResolver
	{
		public Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken)
		{
			source.Cancel();
			throw new OperationCanceledException(cancellationToken);
		}
	}
}
