namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Undoes copies on the real disk while another program works on them, which never costs that program its text.
/// </summary>
[TestClass]
public sealed class FileOperationServiceCopyUndoTests
{
	private const string NewerText = "the text of another program";

	private readonly ScriptedFileTreeFileSystem _fileSystem = new();
	private readonly TemporaryFolder _directory = new("copyundo-");
	private readonly List<string> _journal = [];
	private readonly RecordingParticipant _participant;
	private readonly UndoTracker _tracker = new();
	private readonly FileOperationService _service;

	public FileOperationServiceCopyUndoTests()
	{
		_participant = new RecordingParticipant("P", _journal);
		_service = new FileOperationService(_fileSystem, participants: [_participant], history: _tracker.GetOrCreateHistory("files"));

		Write("source/one.txt", "one");
		Write("source/two.txt", "two");
		Write("single.txt", "single");
		_ = Directory.CreateDirectory(PathOf("target"));
	}

	[TestCleanup]
	public void Cleanup() => _directory.Dispose();

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task UndoAsync_OfACopyThatAnotherProgramWroteWhileItWasMade_KeepsTheFile(bool isRedone)
	{
		_fileSystem.AfterCopy = isRedone ? null : WriteIntoTheCopy;
		await CopyAsync("source");

		if (isRedone)
		{
			_ = await _service.History.UndoAsync();
			_fileSystem.AfterCopy = WriteIntoTheCopy;
			_ = await _service.History.RedoAsync();
		}

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.AreEqual(NewerText, Read("target/source/one.txt"));
		Assert.AreEqual("two", Read("target/source/two.txt"));

		void WriteIntoTheCopy(string copy) => Write("target/source/one.txt", NewerText);
	}

	[TestMethod]
	[DataRow("single.txt", "target/single.txt")]
	[DataRow("source", "target/source/two.txt")]
	public async Task UndoAsync_OfACopyThatIsWrittenWhileAParticipantPrepares_KeepsTheFile(string source, string written)
	{
		await CopyAsync(source);

		_participant.Refusal = _ =>
		{
			Write(written, NewerText);
			return null;
		};

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.AreEqual(NewerText, Read(written));
	}

	[TestMethod]
	public async Task UndoAsync_OfTwoCopies_WhereOneIsWrittenWhileTheOtherIsDeleted_KeepsBothAndTheStep()
	{
		await CopyAsync("single.txt", "source");
		WriteBeforeADelete("target/single.txt");

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.AreEqual(NewerText, Read("target/single.txt"));
		Assert.AreEqual("one", Read("target/source/one.txt"));
		Assert.IsTrue(_service.History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfACopiedFolderThatIsWrittenWhileItIsDeleted_KeepsTheFileAndRunsOnceItIsGone()
	{
		await CopyAsync("source");
		string? written = null;

		_fileSystem.BeforeDelete = deleted =>
		{
			written ??= PathOf(Path.GetFileName(deleted) == "one.txt" ? "target/source/two.txt" : "target/source/one.txt");
			File.WriteAllText(written, NewerText);
		};

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.AreEqual(NewerText, File.ReadAllText(written!));

		_fileSystem.BeforeDelete = null;
		File.Delete(written!);

		Assert.AreEqual(UndoOutcome.Applied, (await _service.History.UndoAsync()).Outcome);
		Assert.IsFalse(Directory.Exists(PathOf("target/source")));
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyThatHasItsTextAgainWithAnotherTime_DeletesIt()
	{
		await CopyAsync("source");

		Write("target/source/one.txt", NewerText);
		Assert.AreEqual(UndoOutcome.Refused, (await _service.History.UndoAsync()).Outcome);

		Write("target/source/one.txt", "one");
		File.SetLastWriteTimeUtc(PathOf("target/source/one.txt"), DateTime.UtcNow.AddHours(1));

		Assert.AreEqual(UndoOutcome.Applied, (await _service.History.UndoAsync()).Outcome);
		Assert.IsFalse(Directory.Exists(PathOf("target/source")));
	}

	[TestMethod]
	public async Task UndoAsync_OfACopiedFolderThatSomebodyPutALinkInto_IsRefusedAndDeletesNothing()
	{
		await CopyAsync("source");
		AddLink("target/source/link");

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.AreEqual("one", Read("target/source/one.txt"));
		Assert.IsNotNull(new DirectoryInfo(PathOf("target/source/link")).LinkTarget);
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupWhoseCreatedFolderHoldsALink_IsRefusedBeforeAnySiblingRuns()
	{
		using (_tracker.BeginGroup("Template"))
		{
			_ = await _service.CreateAsync(PathOf("target"), "folder", isFolder: true);
			_ = await _service.CreateAsync(PathOf("target"), "file.txt", isFolder: false);
		}

		AddLink("target/folder/link");

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.IsTrue(File.Exists(PathOf("target/file.txt")));
	}

	[TestMethod]
	public async Task UndoAsync_WhereAParticipantTellsThatACopyCannotGo_IsRefusedBeforeAnyStepRuns()
	{
		await CopyAsync("single.txt", "source");
		Write("source/one.txt", NewerText);
		_journal.Clear();
		_participant.CheckRefusal = (step, _) => Path.GetFileName(step.TargetPath) == "single.txt" ? "in use" : null;

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
		Assert.EndsWith("in use", undo.Message);
		Assert.IsEmpty(_journal);
		Assert.AreEqual("one", Read("target/source/one.txt"));

		_participant.CheckRefusal = (_, _) => null;
		Assert.AreEqual(UndoOutcome.Applied, (await _service.History.UndoAsync()).Outcome);
	}

	[TestMethod]
	public async Task UndoAndRedo_AskAParticipantWithWhatTheStepsBeforeLeave()
	{
		using (_tracker.BeginGroup("Copy and rename"))
		{
			await CopyAsync("single.txt");
			_ = await _service.RenameAsync(PathOf("target/single.txt"), "renamed.txt");
		}

		List<string> asked = [];

		_participant.CheckRefusal = (step, files) =>
		{
			string? source = files.Find(step.SourcePath ?? step.TargetPath)?.DiskPath;
			asked.Add($"{step.Kind} {Path.GetFileName(step.TargetPath)} from {Path.GetFileName(source)}");
			return null;
		};

		Assert.AreEqual(UndoOutcome.Applied, (await _service.History.UndoAsync()).Outcome);
		Assert.AreSequenceEqual(["Move single.txt from renamed.txt", "Delete single.txt from renamed.txt"], asked);

		asked.Clear();
		Assert.AreEqual(UndoOutcome.Applied, (await _service.History.RedoAsync()).Outcome);
		Assert.AreSequenceEqual(["Copy single.txt from single.txt", "Move renamed.txt from "], asked);
	}

	[TestMethod]
	[DataRow("source/two.txt", "source")]
	[DataRow("other.txt", "other.txt")]
	public async Task UndoAsync_WhereACopyIsVetoed_FailsRatherThanCopyAnOriginalThatChanged(string changed, string named)
	{
		Write("other.txt", "other");
		await CopyAsync("single.txt", "source", "other.txt");
		Write(changed, NewerText);
		Veto(FileOperationStepKind.Delete, "single.txt");

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, undo.Outcome, undo.Message);
		Assert.Contains($"\"{named}\" changed after it was copied.", undo.Message);
		Assert.IsFalse(File.Exists(PathOf($"target/{changed}")));
		Assert.AreEqual("single", Read("target/single.txt"));
	}

	[TestMethod]
	public async Task UndoAsync_WhereACopyIsVetoed_FailsWhenTheOriginalChangesAfterTheCopyWentAway()
	{
		await CopyAsync("single.txt", "source");

		_participant.Refusal = step =>
		{
			if (Path.GetFileName(step.TargetPath) != "single.txt")
				return null;

			Write("source/one.txt", NewerText);
			return "vetoed";
		};

		Assert.AreEqual(UndoOutcome.Failed, (await _service.History.UndoAsync()).Outcome);
		Assert.IsFalse(Directory.Exists(PathOf("target/source")));
	}

	[TestMethod]
	public async Task UndoAsync_WhereACopyIsVetoed_BringsTheOthersBackAndTheNextRunsAreOrdinaryOnes()
	{
		await CopyAsync("single.txt", "source");
		Veto(FileOperationStepKind.Delete, "single.txt");

		Assert.AreEqual(UndoOutcome.Refused, (await _service.History.UndoAsync()).Outcome);
		Assert.AreEqual("one", Read("target/source/one.txt"));

		_participant.Refusal = _ => null;
		Assert.AreEqual(UndoOutcome.Applied, (await _service.History.UndoAsync()).Outcome);

		Veto(FileOperationStepKind.Copy, "source");
		Assert.AreEqual(UndoOutcome.Refused, (await _service.History.RedoAsync()).Outcome);
		Assert.IsFalse(File.Exists(PathOf("target/single.txt")));

		// A redo that the user asks for copies what the original holds by then.
		_participant.Refusal = _ => null;
		Write("single.txt", NewerText);
		UndoResult redo = await _service.History.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome, redo.Message);
		Assert.AreEqual(NewerText, Read("target/single.txt"));
	}

	private void Veto(FileOperationStepKind kind, string name) =>
		_participant.Refusal = step => step.Kind == kind && Path.GetFileName(step.TargetPath) == name ? "vetoed" : null;

	private string PathOf(string relative) => LocalPath.Normalize(Path.Combine(_directory.Path, relative));

	private string Read(string relative) => File.ReadAllText(PathOf(relative));

	private void Write(string relative, string text)
	{
		_ = Directory.CreateDirectory(Path.GetDirectoryName(PathOf(relative))!);
		File.WriteAllText(PathOf(relative), text);
	}

	private void WriteBeforeADelete(string relative)
	{
		_fileSystem.BeforeDelete = _ =>
		{
			_fileSystem.BeforeDelete = null;
			Write(relative, NewerText);
		};
	}

	private void AddLink(string relative)
	{
		if (!TestLinks.TryCreateFolderLink(PathOf(relative), PathOf("source")))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");
	}

	private async Task CopyAsync(params string[] sources)
	{
		FileOperationResult copied = await _service.TransferAsync([.. sources.Select(PathOf)], PathOf("target"), FileTransferMode.Copy);
		Assert.AreEqual(FileOperationOutcome.Completed, copied.Outcome, copied.Message);
	}
}
