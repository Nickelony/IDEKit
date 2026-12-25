using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

[TestClass]
public sealed class DocumentWritableFileTreeFileSystemTests
{
	[TestMethod]
	public void Constructor_NullCoordinator_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentWritableFileTreeFileSystem(null!));

	[TestMethod]
	public async Task Move_OfAFileThatADocumentTracks_RenamesTheDocumentAndItsView()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "alpha");
		string destination = Path.Combine(host.Folder, "b.txt");

		FakePublishingView view = new("view");

		await host.OpenAsync(source, view);
		await Task.Run(() => host.FileSystem.Move(source, destination, overwrite: false));

		Assert.IsFalse(host.IsTracked(source));
		Assert.IsTrue(host.IsTracked(destination));
		Assert.IsFalse(File.Exists(source));
		Assert.AreEqual("alpha", File.ReadAllText(destination));
		Assert.AreEqual(destination, view.DocumentPath, "The view follows the document to its new path.");
	}

	[TestMethod]
	public async Task Move_OfAFileThatHoldsUnsavedText_KeepsTheTextWithTheRenamedDocument()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "alpha");
		string destination = Path.Combine(host.Folder, "b.txt");

		await host.OpenAsync(source);
		await host.MakeUnsavedAsync(source, "alpha and more");
		await Task.Run(() => host.FileSystem.Move(source, destination, overwrite: false));

		Assert.IsTrue(host.Store.TryGetSnapshot(DocumentUri.FromLocalPath(destination), out DocumentSnapshot? renamed));
		Assert.AreEqual("alpha and more", renamed.Content);
		Assert.IsTrue(renamed.IsDirty);
	}

	[TestMethod]
	public async Task Move_OfAFileNoDocumentTracks_IsPlainDiskWork_AndTracksNothing()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "alpha");
		string destination = Path.Combine(host.Folder, "b.txt");

		await Task.Run(() => host.FileSystem.Move(source, destination, overwrite: false));

		Assert.IsTrue(File.Exists(destination));
		Assert.IsFalse(File.Exists(source));
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task Move_OfAFolderWithADocumentBelow_RekeysTheDocumentUnderTheNewFolder()
	{
		await using DocumentFileTestHost host = new();

		string file = host.Write(Path.Combine("lib", "util.txt"), "util");
		string lib = Path.Combine(host.Folder, "lib");
		string library = Path.Combine(host.Folder, "library");
		string movedFile = Path.Combine(library, "util.txt");

		FakePublishingView view = new("view");

		await host.OpenAsync(file, view);
		await Task.Run(() => host.FileSystem.Move(lib, library, overwrite: false));

		Assert.IsFalse(host.IsTracked(file));
		Assert.IsTrue(host.IsTracked(movedFile));
		Assert.IsFalse(Directory.Exists(lib));
		Assert.AreEqual(movedFile, view.DocumentPath);
	}

	[TestMethod]
	public async Task Move_OfAFolderWhoseViewCannotAcquireItsLease_FailsNamingTheLease_AndLeavesTheFolder()
	{
		await using DocumentFileTestHost host = new();

		string file = host.Write(Path.Combine("lib", "util.txt"), "util");
		string lib = Path.Combine(host.Folder, "lib");
		string library = Path.Combine(host.Folder, "library");

		await host.OpenAsync(file, new FakePublishingView("view") { RefusesLease = true });

		IOException failure = await Assert.ThrowsExactlyAsync<IOException>(() =>
			Task.Run(() => host.FileSystem.Move(lib, library, overwrite: false))
		);

		Assert.Contains("lease", failure.Message);
		Assert.DoesNotContain("not published", failure.Message);
		Assert.IsTrue(Directory.Exists(lib));
		Assert.IsTrue(host.IsTracked(file));
	}

	[TestMethod]
	public async Task Move_OfAFolderWithNoDocumentBelow_IsPlainDiskWork()
	{
		await using DocumentFileTestHost host = new();

		_ = host.Write(Path.Combine("lib", "util.txt"), "util");

		string lib = Path.Combine(host.Folder, "lib");
		string library = Path.Combine(host.Folder, "library");

		await Task.Run(() => host.FileSystem.Move(lib, library, overwrite: false));

		Assert.IsTrue(File.Exists(Path.Combine(library, "util.txt")));
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task Move_OfAnUntrackedFile_OntoAFileADocumentShows_FailsWithAnIOException_AndChangesNothing()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "from a");
		string destination = host.Write("b.txt", "from b");

		await host.OpenAsync(destination);

		await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Move(source, destination, overwrite: true)));

		Assert.AreEqual("from a", File.ReadAllText(source));
		Assert.AreEqual("from b", File.ReadAllText(destination));
		Assert.IsTrue(host.IsTracked(destination));
	}

	[TestMethod]
	public async Task Move_OfAnUntrackedFolder_OntoAFolderWithADocumentBelow_FailsWithAnIOException_AndChangesNothing()
	{
		await using DocumentFileTestHost host = new();

		string plain = host.Write(Path.Combine("plain", "plain.txt"), "plain");
		string kept = host.Write(Path.Combine("library", "deep", "keep.txt"), "the only copy");

		await host.OpenAsync(kept);
		await host.MakeUnsavedAsync(kept, "the only copy, edited");

		string plainFolder = Path.Combine(host.Folder, "plain");
		string library = Path.Combine(host.Folder, "library");

		await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Move(plainFolder, library, overwrite: true)));

		Assert.IsTrue(File.Exists(plain));
		Assert.AreEqual("the only copy", File.ReadAllText(kept));
		Assert.IsTrue(host.IsTracked(kept));
	}

	[TestMethod]
	public async Task Move_OfAnUntrackedFile_OntoAFileNoDocumentShows_ReplacesItAsPlainDiskWork()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "from a");
		string destination = host.Write("b.txt", "from b");

		await Task.Run(() => host.FileSystem.Move(source, destination, overwrite: true));

		Assert.AreEqual("from a", File.ReadAllText(destination));
		Assert.IsFalse(File.Exists(source));
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task Move_OfADocumentThatReplacesAFile_RenamesTheDocumentOntoItAndKeepsItsUnsavedText()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "from a");
		string destination = host.Write(Path.Combine("sub", "a.txt"), "from the folder");

		FakePublishingView view = new("view");

		DocumentSnapshot opened = await host.OpenAsync(source, view);

		await host.MakeUnsavedAsync(source, "from a, edited");

		await Task.Run(() => host.FileSystem.Move(source, destination, overwrite: true));

		Assert.IsFalse(host.IsTracked(source));
		Assert.IsTrue(host.Store.TryGetSnapshot(DocumentUri.FromLocalPath(destination), out DocumentSnapshot? moved));
		Assert.AreEqual(opened.DocumentKey, moved.DocumentKey);
		Assert.AreEqual("from a, edited", moved.Content);
		Assert.IsTrue(moved.IsDirty);
		Assert.IsFalse(File.Exists(source));
		Assert.AreEqual("from a", File.ReadAllText(destination));
		Assert.AreEqual(destination, view.DocumentPath, "The view follows the document onto the replaced path.");
	}

	[TestMethod]
	public async Task Move_OfADocumentOntoAFileAnotherDocumentShows_FailsWithAnIOException_AndChangesNothing()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "alpha");
		string destination = host.Write("b.txt", "beta");

		await host.OpenAsync(source);

		await host.OpenAsync(destination);

		await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Move(source, destination, overwrite: true)));

		Assert.IsTrue(host.IsTracked(source));
		Assert.AreEqual("alpha", File.ReadAllText(source));
		Assert.AreEqual("beta", File.ReadAllText(destination));
	}

	[TestMethod]
	public async Task Move_OfAFolderWithADocumentBelow_ThatReplacesAFolder_RekeysTheDocumentUnderIt()
	{
		await using DocumentFileTestHost host = new();

		string file = host.Write(Path.Combine("lib", "util.txt"), "util");
		string stale = host.Write(Path.Combine("library", "old.txt"), "old");
		string lib = Path.Combine(host.Folder, "lib");
		string library = Path.Combine(host.Folder, "library");
		string movedFile = Path.Combine(library, "util.txt");

		FakePublishingView view = new("view");

		await host.OpenAsync(file, view);
		await Task.Run(() => host.FileSystem.Move(lib, library, overwrite: true));

		Assert.IsFalse(host.IsTracked(file));
		Assert.IsTrue(host.IsTracked(movedFile));
		Assert.IsFalse(Directory.Exists(lib));
		Assert.IsFalse(File.Exists(stale), "The replaced folder is gone with everything below it.");
		Assert.AreEqual(movedFile, view.DocumentPath);
	}

	[TestMethod]
	public async Task Move_OfADocumentThatReplacesAFile_WhenAnotherProgramHoldsTheSource_KeepsTheReplacedFile()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "alpha");
		string destination = host.Write(Path.Combine("sub", "a.txt"), "the only copy of the replaced file");

		await host.OpenAsync(source, new FakePublishingView("view"));

		// The holder shares reading and writing but not deleting, so the source cannot be moved while it is held.
		using (new FileStream(path: source, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite))
			await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Move(source, destination, overwrite: true)));

		Assert.AreEqual("the only copy of the replaced file", File.ReadAllText(destination));
		Assert.AreEqual("alpha", File.ReadAllText(source));
		Assert.IsTrue(host.IsTracked(source));
	}

	[TestMethod]
	public async Task Move_OfAFolderWithADocumentBelow_ThatReplacesAFolder_WhenAnotherProgramHoldsAFileBelowTheSource_KeepsTheReplacedFolder()
	{
		await using DocumentFileTestHost host = new();

		string file = host.Write(Path.Combine("lib", "util.txt"), "util");
		string held = host.Write(Path.Combine("lib", "held.bin"), "held by another program");
		string kept = host.Write(Path.Combine("library", "deep", "keep.txt"), "the only copy");

		await host.OpenAsync(file, new FakePublishingView("view"));

		using (new FileStream(path: held, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite))
		{
			await Assert.ThrowsExactlyAsync<IOException>(() =>
				Task.Run(() => host.FileSystem.Move(Path.Combine(host.Folder, "lib"), Path.Combine(host.Folder, "library"), overwrite: true))
			);
		}

		Assert.AreEqual("the only copy", File.ReadAllText(kept));
		Assert.IsTrue(File.Exists(file));
		Assert.IsTrue(host.IsTracked(file));
	}

	[TestMethod]
	public async Task Move_OfADocumentOntoAnExistingFile_FailsWithAnIOException_AndChangesNothing()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "alpha");
		string destination = host.Write("b.txt", "beta");

		await host.OpenAsync(source);

		IOException failure = await Assert.ThrowsExactlyAsync<IOException>(() =>
			Task.Run(() => host.FileSystem.Move(source, destination, overwrite: false))
		);

		Assert.Contains("a.txt", failure.Message);

		Assert.IsTrue(host.IsTracked(source));
		Assert.AreEqual("alpha", File.ReadAllText(source));
		Assert.AreEqual("beta", File.ReadAllText(destination));
	}

	[TestMethod]
	public async Task Delete_OfAFileThatADocumentTracks_RemovesTheDocumentAndClosesItsView()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");
		FakePublishingView view = new("view");

		await host.OpenAsync(path, view);
		await Task.Run(() => host.FileSystem.Delete(path, onlyIfEmpty: false));

		Assert.IsFalse(File.Exists(path));
		Assert.IsFalse(host.IsTracked(path));
		Assert.IsTrue(view.IsClosed);
	}

	[TestMethod]
	public async Task Delete_OfAFileNoDocumentTracks_IsPlainDiskWork()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");

		await Task.Run(() => host.FileSystem.Delete(path, onlyIfEmpty: false));

		Assert.IsFalse(File.Exists(path));
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task Delete_OfAFolderWithDocumentsBelow_RemovesThemAndClosesTheirViews()
	{
		await using DocumentFileTestHost host = new();

		string first = host.Write(Path.Combine("lib", "a.txt"), "a");
		string second = host.Write(Path.Combine("lib", "deep", "b.txt"), "b");
		string lib = Path.Combine(host.Folder, "lib");

		FakePublishingView firstView = new("first");
		FakePublishingView secondView = new("second");

		await host.OpenAsync(first, firstView);
		await host.OpenAsync(second, secondView);
		await Task.Run(() => host.FileSystem.Delete(lib, onlyIfEmpty: false));

		Assert.IsFalse(Directory.Exists(lib));
		Assert.IsEmpty(host.Store.GetSnapshots());
		Assert.IsTrue(firstView.IsClosed);
		Assert.IsTrue(secondView.IsClosed);
	}

	[TestMethod]
	public async Task Delete_OfAFolderWithNoDocumentBelow_IsPlainDiskWork()
	{
		await using DocumentFileTestHost host = new();

		_ = host.Write(Path.Combine("lib", "a.txt"), "a");

		string lib = Path.Combine(host.Folder, "lib");

		await Task.Run(() => host.FileSystem.Delete(lib, onlyIfEmpty: false));

		Assert.IsFalse(Directory.Exists(lib));
	}

	[TestMethod]
	public async Task Delete_OnlyIfEmpty_OfANonEmptyFile_FailsAndKeepsTheDocument()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");

		await host.OpenAsync(path);

		IOException failure = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Delete(path, onlyIfEmpty: true)));

		Assert.Contains("not empty", failure.Message);

		Assert.IsTrue(File.Exists(path));
		Assert.IsTrue(host.IsTracked(path));
	}

	[TestMethod]
	public async Task Move_WithMessages_WordsTheRefusalOfAMoveOntoAFileADocumentShows()
	{
		await using DocumentFileTestHost host = new(
			messages: DocumentFileOperationMessages.Default with { MoveReplacesDocumentFormat = "{0} ersetzt {1}, das ein Dokument zeigt." }
		);

		string source = host.Write("a.txt", "alpha");
		string destination = host.Write("b.txt", "beta");

		await host.OpenAsync(destination);

		IOException failure = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Move(source, destination, overwrite: true)));

		Assert.AreEqual("a.txt ersetzt b.txt, das ein Dokument zeigt.", failure.Message);
	}

	[TestMethod]
	public async Task Move_OfADocumentThatTheStoreRefusedWithoutAReason_ReportsTheNoReasonTextWithTheOutcome()
	{
		await using DocumentFileTestHost host = new(
			messages: DocumentFileOperationMessages.Default with { MoveFailedFormat = "{0} blieb: {1}", NoReasonFormat = "Grund unbekannt: {0}" }
		);

		string source = host.Write("a.txt", "alpha");
		string destination = host.Write("b.txt", "beta");

		await host.OpenAsync(source);

		IOException failure = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Move(source, destination, overwrite: false)));

		Assert.AreEqual("a.txt blieb: Grund unbekannt: DestinationExists", failure.Message);
	}

	// A file watcher reloads a document whenever its file changed, so an operation can come in that moment.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AMoveDuringAReload_WaitsAndTakesTheNewerTextAlong(bool isFolder)
	{
		GatedReadDocumentFileSystem files = new();
		await using DocumentFileTestHost host = new(documentFileSystem: files);

		string file = host.Write(Path.Combine("lib", "a.txt"), "alpha");
		string source = isFolder ? Path.GetDirectoryName(file)! : file;
		string destination = Path.Combine(host.Folder, "moved");

		await RunDuringAReloadAsync(host, files, file, () => host.FileSystem.Move(source, destination, overwrite: false), "alpha of another program");

		Assert.IsFalse(File.Exists(file));
		Assert.AreEqual("alpha of another program", File.ReadAllText(isFolder ? Path.Combine(destination, "a.txt") : destination));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ADeleteDuringAReload_WaitsForTheReload(bool isFolder)
	{
		GatedReadDocumentFileSystem files = new();
		await using DocumentFileTestHost host = new(documentFileSystem: files);

		string file = host.Write(Path.Combine("lib", "a.txt"), "alpha");
		string target = isFolder ? Path.GetDirectoryName(file)! : file;

		await RunDuringAReloadAsync(host, files, file, () => host.FileSystem.Delete(target, onlyIfEmpty: false), newText: null);

		Assert.IsFalse(File.Exists(file));
		Assert.IsFalse(host.IsTracked(file));
	}

	// The text that the reload brought came after the question for the delete, so nobody agreed to lose it.
	[TestMethod]
	[DataRow("file")]
	[DataRow("empty file")]
	[DataRow("folder")]
	public async Task ADeleteDuringAReloadThatBringsNewerText_IsRefusedAndKeepsTheText(string kind)
	{
		GatedReadDocumentFileSystem files = new();
		await using DocumentFileTestHost host = new(documentFileSystem: files);

		string file = host.Write(Path.Combine("lib", "a.txt"), kind == "empty file" ? string.Empty : "alpha");
		string target = kind == "folder" ? Path.GetDirectoryName(file)! : file;

		IOException refusal = await Assert.ThrowsExactlyAsync<IOException>(
			() =>
				RunDuringAReloadAsync(
					host,
					files,
					file,
					() => host.FileSystem.Delete(target, onlyIfEmpty: kind == "empty file"),
					"alpha of another program"
				)
		);

		Assert.Contains(kind == "empty file" ? "is not empty" : "it changed in the meantime", refusal.Message);
		Assert.AreEqual("alpha of another program", File.ReadAllText(file));
		Assert.IsTrue(host.IsTracked(file));
	}

	// A folder holds more than the documents that the store tracks, and the delete takes all of it.
	[TestMethod]
	[DataRow("changed")]
	[DataRow("added")]
	[DataRow("added below")]
	public async Task AFolderDeleteDuringAReload_WithANewerFileThatNoDocumentTracks_IsRefusedAndKeepsTheFile(string kind)
	{
		GatedReadDocumentFileSystem files = new();
		await using DocumentFileTestHost host = new(documentFileSystem: files);

		string file = host.Write(Path.Combine("lib", "a.txt"), "alpha");
		string lib = Path.GetDirectoryName(file)!;

		if (kind == "changed")
			_ = host.Write(Path.Combine("lib", "b.txt"), "beta");

		_ = Directory.CreateDirectory(Path.Combine(lib, "sub"));

		string newer = Path.Combine(lib, kind == "added below" ? Path.Combine("sub", "b.txt") : "b.txt");

		_ = await Assert.ThrowsExactlyAsync<IOException>(
			() =>
				RunDuringAReloadAsync(
					host,
					files,
					file,
					() => host.FileSystem.Delete(lib, onlyIfEmpty: false),
					newText: null,
					whileWaiting: () => File.WriteAllText(newer, "work of another program")
				)
		);

		Assert.AreEqual("work of another program", File.ReadAllText(newer));
		Assert.IsTrue(File.Exists(file));
	}

	// The store reads the documents once more before it deletes the folder, and the first attempt already takes that time.
	[TestMethod]
	public async Task AFolderDelete_WithAFileThatNoDocumentTracksAndThatChangesWhileADocumentIsRead_IsRefusedAndKeepsTheFile()
	{
		ScriptedStampDocumentFileSystem files = new();
		await using DocumentFileTestHost host = new(documentFileSystem: files);

		string file = host.Write(Path.Combine("lib", "a.txt"), "alpha");
		string other = host.Write(Path.Combine("lib", "b.txt"), "beta");

		_ = await host.OpenAsync(file);
		files.BeforeStamp = () => File.WriteAllText(other, "work of another program");

		_ = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Delete(Path.GetDirectoryName(file)!, onlyIfEmpty: false)));

		Assert.AreEqual("work of another program", File.ReadAllText(other));
		Assert.IsTrue(File.Exists(file));
	}

	[TestMethod]
	[DataRow("copy")]
	[DataRow("creation")]
	[DataRow("folder copy")]
	public async Task TheUndoOfAnItemThatGetsNewerTextWhileItWaits_IsRefusedAndKeepsTheText(string kind)
	{
		GatedReadDocumentFileSystem files = new();
		await using DocumentFileTestHost host = new(documentFileSystem: files);

		UndoHistory history = new UndoTracker().CreateHistory("explorer");
		FileOperationService service = new(host.FileSystem, history: history);

		string file = host.Write(Path.Combine("lib", "a.txt"), "alpha");
		string lib = Path.GetDirectoryName(file)!;
		string sub = Path.Combine(host.Folder, "sub");

		_ = Directory.CreateDirectory(sub);

		string target;

		switch (kind)
		{
			case "copy":
				_ = await service.TransferAsync([file], sub, FileTransferMode.Copy);
				target = Path.Combine(sub, "a.txt");

				break;

			case "creation":
				_ = await service.CreateAsync(sub, "new.txt", isFolder: false);
				target = Path.Combine(sub, "new.txt");

				break;

			default:
				_ = await service.TransferAsync([lib], sub, FileTransferMode.Copy);
				target = Path.Combine(sub, "lib", "a.txt");

				break;
		}

		UndoResult? result = null;

		await RunDuringAReloadAsync(host, files, target, () => result = history.UndoAsync().AsTask().GetAwaiter().GetResult(), "work of another program");

		Assert.AreEqual(UndoOutcome.Refused, result!.Outcome);
		Assert.AreEqual("work of another program", File.ReadAllText(target));
		Assert.IsTrue(history.CanUndo);
	}

	// Holds the reload of a document while the action starts, and changes the files as another program does while the action waits.
	private static async Task RunDuringAReloadAsync(
		DocumentFileTestHost host,
		GatedReadDocumentFileSystem files,
		string path,
		Action action,
		string? newText,
		Action? whileWaiting = null
	)
	{
		DocumentSnapshot snapshot = await host.OpenAsync(path);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

		files.Hold = release.Task;
		Task reload = host.Coordinator.ReloadAsync(new DocumentReloadRequest(snapshot.Identity));

		var run = Task.Run(action);

		await Task.Delay(millisecondsDelay: 100);

		if (newText is not null)
			File.WriteAllText(path, newText);

		whileWaiting?.Invoke();
		release.SetResult();

		await reload;
		await run;
	}

	[TestMethod]
	public async Task Delete_WithMessages_WordsTheFailureOfANonEmptyFileAndOfAViewWithAnUnpublishedEdit()
	{
		await using DocumentFileTestHost host = new(
			messages: DocumentFileOperationMessages.Default with
			{
				FileNotEmptyFormat = "Die Datei \"{0}\" ist nicht leer.",
				DeleteUnpublishedFormat = "\"{0}\" bleibt, weil eine Ansicht Aenderungen haelt.",
			}
		);

		string path = host.Write("a.txt", "alpha");
		FakePublishingView view = new("view");

		await host.OpenAsync(path, view);

		IOException notEmpty = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Delete(path, onlyIfEmpty: true)));

		Assert.AreEqual($"Die Datei \"{path}\" ist nicht leer.", notEmpty.Message);

		view.Type("alpha and more");

		IOException unpublished = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Delete(path, onlyIfEmpty: false)));

		Assert.AreEqual("\"a.txt\" bleibt, weil eine Ansicht Aenderungen haelt.", unpublished.Message);
	}

	[TestMethod]
	public async Task Delete_OnlyIfEmpty_OfAnEmptyFileThatADocumentTracks_RemovesBoth()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", string.Empty);

		await host.OpenAsync(path);
		await Task.Run(() => host.FileSystem.Delete(path, onlyIfEmpty: true));

		Assert.IsFalse(File.Exists(path));
		Assert.IsFalse(host.IsTracked(path));
	}

	[TestMethod]
	public async Task Delete_OnlyIfEmpty_OfAFolderWithAFile_FailsWithoutTouchingTheDocuments()
	{
		await using DocumentFileTestHost host = new();

		string file = host.Write(Path.Combine("lib", "a.txt"), "a");
		string lib = Path.Combine(host.Folder, "lib");

		await host.OpenAsync(file);

		_ = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Delete(lib, onlyIfEmpty: true)));

		Assert.IsTrue(host.IsTracked(file));
	}

	[TestMethod]
	public async Task Delete_OfADocumentWhoseViewHoldsAnEditItHasNotPublished_FailsAndKeepsTheFile()
	{
		await using DocumentFileTestHost host = new();

		string path = host.Write("a.txt", "alpha");
		FakePublishingView view = new("view");

		await host.OpenAsync(path, view);

		view.Type("alpha and more");

		IOException failure = await Assert.ThrowsExactlyAsync<IOException>(() => Task.Run(() => host.FileSystem.Delete(path, onlyIfEmpty: false)));

		Assert.Contains("not published", failure.Message);

		Assert.IsTrue(File.Exists(path));
		Assert.IsFalse(view.IsClosed);
	}

	[TestMethod]
	public async Task TheOtherMembers_ForwardToTheInnerFileSystem()
	{
		await using DocumentFileTestHost host = new();

		string folder = Path.Combine(host.Folder, "made");
		string file = Path.Combine(folder, "a.txt");
		string copy = Path.Combine(folder, "copy.txt");

		host.FileSystem.CreateDirectory(folder);
		host.FileSystem.CreateFile(file);
		File.WriteAllText(file, "alpha");
		host.FileSystem.Copy(file, copy, overwrite: false);

		Assert.IsTrue(host.FileSystem.DirectoryExists(folder));
		Assert.IsTrue(host.FileSystem.FileExists(copy));
		Assert.AreEqual(5L, host.FileSystem.GetFileLength(copy));
		Assert.AreEqual("alpha", host.FileSystem.ReadText(copy));
		Assert.AreEqual(File.GetLastWriteTimeUtc(copy), host.FileSystem.GetLastWriteTimeUtc(copy));
		Assert.HasCount(2, host.FileSystem.ReadDirectory(folder));
		Assert.AreEqual(File.GetAttributes(copy), host.FileSystem.GetAttributes(copy));
		Assert.AreEqual(copy, host.FileSystem.GetPathOnDisk(folder, "copy.txt"));
	}

	[TestMethod]
	public async Task AServiceBuiltOnTheFileSystem_RenamesAnOpenDocumentThroughAFileOperation()
	{
		await using DocumentFileTestHost host = new();

		string source = host.Write("a.txt", "alpha");
		string destination = Path.Combine(host.Folder, "renamed.txt");

		FakePublishingView view = new("view");
		FileOperationService service = new(host.FileSystem, participants: [host.Participant]);

		await host.OpenAsync(source, view);

		FileOperationResult result = await service.RenameAsync(source, "renamed.txt", cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome);
		Assert.IsTrue(host.IsTracked(destination));
		Assert.AreEqual(destination, view.DocumentPath);
	}
}
