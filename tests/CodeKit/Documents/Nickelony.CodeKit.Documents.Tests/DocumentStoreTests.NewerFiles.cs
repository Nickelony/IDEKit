using Nickelony.CodeKit.Documents.FileSystem;
using static Nickelony.CodeKit.Documents.Tests.FileSystemTestHelpers;

namespace Nickelony.CodeKit.Documents.Tests;

// Another program can write a file while the store moves it, and the store must not take that text for the one that the document knows.
public sealed partial class DocumentStoreTests
{
	[TestMethod]
	[DataRow(true, true)]
	[DataRow(true, false)]
	[DataRow(false, true)]
	[DataRow(false, false)]
	public async Task Save_AfterARenameWithinWhichAnotherProgramWroteTheFile_ReportsAConflictAndKeepsTheNewerText(bool isFolder, bool isBeforeTheMove)
	{
		using var temp = new TemporaryFolder();

		string sourceFolder = Path.Combine(temp.Path, "src");
		string source = Path.Combine(sourceFolder, "file.txt");
		string destination = isFolder ? Path.Combine(temp.Path, "dest", "file.txt") : Path.Combine(sourceFolder, "renamed.txt");

		Directory.CreateDirectory(sourceFolder);
		await File.WriteAllTextAsync(source, "older", TestContext.CancellationToken);

		var fileSystem = new LocalDocumentFileSystem(
			Primitives(
				moveFile: (from, to) =>
				{
					// The document is saved with the move of a staged file as well, which is no part of the rename.
					bool isRename = from == source;

					MoveWhileAnotherProgramWrites(() => File.Move(from, to, overwrite: false), isRename ? source : null);
				},

				moveDirectory: (from, to) => MoveWhileAnotherProgramWrites(() => Directory.Move(from, to), source)
			)
		);

		await using var store = new DocumentStore(fileSystem);
		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot moved = isFolder
			? (await store.RenameFolderAsync(new DocumentFolderRenameRequest(sourceFolder, Path.Combine(temp.Path, "dest")), TestContext.CancellationToken)).Snapshots.Single()
			: (await store.RenameAsync(new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, destination), TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(moved.Identity, "typed", moved.FileFormat)).Snapshot!;
		DocumentSaveResult saved = await store.SaveAsync(new DocumentSaveRequest(edited.Identity, edited.OnDiskStamp), TestContext.CancellationToken);

		Assert.AreEqual(DocumentSaveOutcome.ExternalFileConflict, saved.Outcome);
		Assert.AreEqual("newer", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));

		void MoveWhileAnotherProgramWrites(Action move, string? path)
		{
			if (path is not null && isBeforeTheMove)
				File.WriteAllText(path, "newer");

			move();

			if (path is not null && !isBeforeTheMove)
				File.WriteAllText(destination, "newer");
		}
	}
}
