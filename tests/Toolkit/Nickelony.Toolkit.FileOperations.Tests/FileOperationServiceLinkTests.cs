namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Undoes copies and creations on the real disk where a link took a place since. No link is followed, so nothing behind one
/// is lost, and neither is a copy that a link made the only one.
/// </summary>
[TestClass]
public sealed class FileOperationServiceLinkTests
{
	private readonly TemporaryFolder _directory = new("links-");
	private readonly List<string> _links = [];
	private readonly FileOperationService _service = new(LocalWritableFileTreeFileSystem.Instance);

	public FileOperationServiceLinkTests()
	{
		Write("lib/one.txt", "one");
		Write("lib/sub/two.txt", "two");
		Write("single.txt", "single");
		_ = Directory.CreateDirectory(PathOf("app"));
	}

	[TestCleanup]
	public void Cleanup()
	{
		_links.ForEach(TestLinks.Remove);
		_directory.Dispose();
	}

	[TestMethod]
	[DataRow("app/lib", "lib")]
	[DataRow("app/lib/sub", "lib/sub")]
	[DataRow("app/lib/sub", "app")]
	[DataRow("app", "")]
	public async Task UndoAsync_OfACopiedFolderWhoseItemIsALinkNow_IsRefusedAndKeepsWhatTheLinkLeadsTo(string link, string target)
	{
		await CopyAsync("lib");
		ReplaceByFolderLink(link, target);
		Write("lib/one.txt", "a day of work");

		await AssertRefusedAsync();

		Assert.AreEqual("a day of work", Read("lib/one.txt"));
		Assert.AreEqual("two", Read("lib/sub/two.txt"));
		Assert.IsNotNull(new DirectoryInfo(PathOf(link)).LinkTarget);
	}

	[TestMethod]
	[DataRow("lib", "app/lib", false)]
	[DataRow("lib", "app/lib", true)]
	[DataRow("lib/sub", "app/lib/sub", false)]
	[DataRow("lib/sub", "app/lib/sub", true)]
	public async Task UndoAsync_OfACopyThatItsOriginalLeadsTo_IsRefusedAndKeepsTheOnlyOneThereIs(string link, string target, bool isEdited)
	{
		await CopyAsync("lib");
		ReplaceByFolderLink(link, target);

		if (isEdited)
			Write("app/lib/sub/two.txt", "a day of work");

		await AssertRefusedAsync();

		Assert.AreEqual("one", Read("app/lib/one.txt"));
		Assert.AreEqual(isEdited ? "a day of work" : "two", Read("app/lib/sub/two.txt"));
	}

	[TestMethod]
	public async Task UndoAsync_OfACopiedFileThatItsOriginalLeadsTo_IsRefusedAndKeepsTheFile()
	{
		await CopyAsync("single.txt");
		File.Delete(PathOf("single.txt"));
		AddFileLink("single.txt", "app/single.txt");

		await AssertRefusedAsync();

		Assert.AreEqual("single", Read("app/single.txt"));
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyWhoseOriginalMovedBehindALink_DeletesTheCopyAlone()
	{
		await CopyAsync("lib");
		Directory.Move(PathOf("lib"), PathOf("elsewhere"));
		AddFolderLink("lib", "elsewhere");
		File.SetLastWriteTimeUtc(PathOf("app/lib/one.txt"), DateTime.UtcNow.AddHours(1));

		UndoResult undo = await _service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
		Assert.IsFalse(Directory.Exists(PathOf("app/lib")));
		Assert.AreEqual("one", Read("elsewhere/one.txt"));
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyOfAFileLink_DeletesTheCopyAndRedoesIt()
	{
		AddFileLink("link.txt", "single.txt");
		await CopyAsync("link.txt");

		UndoResult undo = await _service.History.UndoAsync();
		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);
		Assert.IsFalse(File.Exists(PathOf("app/link.txt")));

		UndoResult redo = await _service.History.RedoAsync();
		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome, redo.Message);
		Assert.AreEqual("single", Read("app/link.txt"));
		Assert.AreEqual("single", Read("single.txt"));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task UndoAsync_OfACreatedItemThatIsALinkToAnEmptyOneNow_IsRefusedAndKeepsTheLink(bool isFolder)
	{
		_ = await _service.CreateAsync(PathOf("app"), "new", isFolder);

		if (isFolder)
		{
			_ = Directory.CreateDirectory(PathOf("empty"));
			ReplaceByFolderLink("app/new", "empty");
		}
		else
		{
			Write("empty", "");
			File.Delete(PathOf("app/new"));
			AddFileLink("app/new", "empty");
		}

		await AssertRefusedAsync();

		Assert.IsNotNull(new FileInfo(PathOf("app/new")).LinkTarget);
	}

	[TestMethod]
	[DataRow(FileTransferMode.Copy)]
	[DataRow(FileTransferMode.Move)]
	public async Task TransferAsync_OfAFileOverAFileLink_TakesThePlaceOfTheLinkAndLeavesItsTarget(FileTransferMode mode)
	{
		AddFileLink("app/single.txt", "lib/one.txt");

		FileOperationService service = new(
			LocalWritableFileTreeFileSystem.Instance,
			conflictResolver: new SingleAnswerConflictResolver((_, _) => Task.FromResult(FileConflictPolicy.Overwrite))
		);

		FileOperationResult result = await service.TransferAsync([PathOf("single.txt")], PathOf("app"), mode);

		Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome, result.Message);
		Assert.AreEqual("one", Read("lib/one.txt"));
		Assert.AreEqual("single", Read("app/single.txt"));
		Assert.IsNull(new FileInfo(PathOf("app/single.txt")).LinkTarget);
		Assert.HasCount(1, Directory.GetFileSystemEntries(PathOf("app")));
	}

	[TestMethod]
	[DataRow("lib", FileTransferMode.Copy, "lib copy")]
	[DataRow("lib", FileTransferMode.Move, null)]
	[DataRow("single.txt", FileTransferMode.Copy, "single copy.txt")]
	[DataRow("single.txt", FileTransferMode.Move, null)]
	public async Task TransferAsync_IntoTheOwnFolderThroughALink_KeepsTheItemAndAsksNothing(string item, FileTransferMode mode, string? copy)
	{
		AddFolderLink("app/project", "");

		await AssertOnlyAddsAsync(PathOf(item), PathOf("app/project"), mode, copy);
	}

	[TestMethod]
	[DataRow("lib", FileTransferMode.Copy, "lib copy")]
	[DataRow("lib", FileTransferMode.Move, null)]
	[DataRow("single.txt", FileTransferMode.Copy, "single copy.txt")]
	[DataRow("single.txt", FileTransferMode.Move, null)]
	public async Task TransferAsync_OfALinkOntoWhatItLeadsTo_KeepsBothAndAsksNothing(string item, FileTransferMode mode, string? copy)
	{
		if (item == "lib")
			AddFolderLink("app/lib", "lib");
		else
			AddFileLink("app/single.txt", "single.txt");

		await AssertOnlyAddsAsync(PathOf($"app/{item}"), PathOf(""), mode, copy);

		Assert.IsNotNull(new FileInfo(PathOf($"app/{item}")).LinkTarget);
	}

	[TestMethod]
	[DataRow(FileTransferMode.Copy)]
	[DataRow(FileTransferMode.Move)]
	public async Task TransferAsync_OfAFolderIntoItselfThroughALink_IsRefusedAndAsksNothing(FileTransferMode mode)
	{
		Write("lib/sub/lib/three.txt", "three");
		AddFolderLink("app/project", "");

		FileOperationResult result = await CreateServiceThatMustNotAsk().TransferAsync([PathOf("lib")], PathOf("app/project/lib/sub"), mode);

		Assert.AreEqual(FileOperationOutcome.Refused, result.Outcome, result.Message);
		Assert.Contains("into itself", result.Message!);
		Assert.AreEqual("one", Read("lib/one.txt"));
		Assert.AreEqual("three", Read("lib/sub/lib/three.txt"));
	}

	[TestMethod]
	[DataRow(false, FileTransferMode.Copy)]
	[DataRow(false, FileTransferMode.Move)]
	[DataRow(true, FileTransferMode.Copy)]
	[DataRow(true, FileTransferMode.Move)]
	public async Task TransferAsync_WithOverwriteOfAFolderThatHoldsAnotherItem_KeepsTheItemAndCanBeUndone(bool isThroughALink, FileTransferMode mode)
	{
		Write("app/lib/note.txt", "note");
		AddFolderLink("project", "app");

		FileOperationService service = new(
			LocalWritableFileTreeFileSystem.Instance,
			conflictResolver: new SingleAnswerConflictResolver((_, _) => Task.FromResult(FileConflictPolicy.Overwrite))
		);

		string note = PathOf(isThroughALink ? "project/lib/note.txt" : "app/lib/note.txt");
		FileOperationResult result = await service.TransferAsync([PathOf("lib"), note], PathOf("app"), mode);

		Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome, result.Message);
		Assert.AreEqual("note", Read("app/note.txt"));
		Assert.AreEqual("one", Read("app/lib copy/one.txt"));

		while (service.History.CanUndo)
			Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync()).Outcome);

		Assert.AreEqual("note", Read("app/lib/note.txt"));
		Assert.AreEqual("one", Read("lib/one.txt"));
		Assert.HasCount(1, Directory.GetFileSystemEntries(PathOf("app")));
	}

	[TestMethod]
	public void Move_OfAFileLinkOverWhatItLeadsTo_FailsAndKeepsBoth()
	{
		AddFileLink("app/link.txt", "single.txt");

		IOException failure = Assert.ThrowsExactly<IOException>(() =>
			LocalWritableFileTreeFileSystem.Instance.Move(PathOf("app/link.txt"), PathOf("single.txt"), overwrite: true)
		);

		Assert.Contains("already exists", failure.Message);
		Assert.AreEqual("single", Read("single.txt"));
		Assert.AreEqual("single", Read("app/link.txt"));
	}

	[TestMethod]
	public void Move_OfAFileLinkOverAnotherLinkToTheSameFile_TakesItsPlace()
	{
		AddFileLink("app/link.txt", "single.txt");
		AddFileLink("lib/link.txt", "single.txt");

		LocalWritableFileTreeFileSystem.Instance.Move(PathOf("app/link.txt"), PathOf("lib/link.txt"), overwrite: true);

		Assert.IsFalse(File.Exists(PathOf("app/link.txt")));
		Assert.AreEqual("single", Read("lib/link.txt"));
	}

	private static FileOperationService CreateServiceThatMustNotAsk()
	{
		return new FileOperationService(
			LocalWritableFileTreeFileSystem.Instance,
			conflictResolver: new SingleAnswerConflictResolver((_, _) => throw new AssertFailedException("Nothing is in the way."))
		);
	}

	private async Task AssertOnlyAddsAsync(string source, string folder, FileTransferMode mode, string? copy)
	{
		FileOperationResult result = await CreateServiceThatMustNotAsk().TransferAsync([source], folder, mode);

		Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome, result.Message);
		Assert.HasCount(copy is null ? 0 : 1, result.CompletedSteps);
		Assert.AreEqual("one", Read("lib/one.txt"));
		Assert.AreEqual("single", Read("single.txt"));

		if (copy is not null)
			Assert.AreEqual(copy == "lib copy" ? "one" : "single", Read(copy == "lib copy" ? "lib copy/one.txt" : copy));
	}

	private async Task AssertRefusedAsync()
	{
		UndoResult undo = await _service.History.UndoAsync();
		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, undo.Message);
	}

	private async Task CopyAsync(string source)
	{
		FileOperationResult copied = await _service.TransferAsync([PathOf(source)], PathOf("app"), FileTransferMode.Copy);
		Assert.AreEqual(FileOperationOutcome.Completed, copied.Outcome, copied.Message);
	}

	private string PathOf(string relative) => LocalPath.Normalize(Path.Combine(_directory.Path, relative));

	private string Read(string relative) => File.ReadAllText(PathOf(relative));

	private void Write(string relative, string text)
	{
		_ = Directory.CreateDirectory(Path.GetDirectoryName(PathOf(relative))!);
		File.WriteAllText(PathOf(relative), text);
	}

	private void ReplaceByFolderLink(string link, string target)
	{
		Directory.Delete(PathOf(link), recursive: true);
		AddFolderLink(link, target);
	}

	private void AddFolderLink(string link, string target)
	{
		_links.Add(PathOf(link));

		if (!TestLinks.TryCreateFolderLink(PathOf(link), PathOf(target)))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");
	}

	private void AddFileLink(string link, string target)
	{
		_links.Add(PathOf(link));

		if (!TestLinks.TryCreateFileLink(PathOf(link), PathOf(target)))
			Assert.Inconclusive("The session may create no symbolic link.");
	}
}
