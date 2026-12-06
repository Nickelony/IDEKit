using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

// A replacing rename keeps the item it replaces until the move has succeeded, and puts it back when the move fails.
public sealed partial class DocumentStoreTests
{
	// The holder shares reading and writing but not deleting, so the file cannot be moved or replaced while it is held.
	private static FileStream Hold(string path) => new(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite);

	private static string Listing(string root)
	{
		IEnumerable<string> entries = Directory
			.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(root, path));

		return string.Join(", ", entries.Order());
	}

	[TestMethod]
	public async Task Rename_ReplacingAFileWhoseSourceAnotherProgramHolds_KeepsTheDestinationAndTheSource()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "the only copy");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;
		DocumentRenameResult renamed;

		using (Hold(source))
		{
			renamed = await store.RenameAsync(
				request: new DocumentRenameRequest(
					Identity: opened.Identity,
					ExpectedOnDiskStamp: opened.OnDiskStamp,
					DestinationPath: destination
				)
				{
					Overwrite = true,
				},

				cancellationToken: TestContext.CancellationToken
			);
		}

		Assert.AreEqual(DocumentRenameOutcome.MoveFailed, renamed.Outcome);
		Assert.AreEqual("the only copy", File.ReadAllText(destination), "A failed move leaves the replaced file where it was.");
		Assert.AreEqual("from a", File.ReadAllText(source));
		Assert.AreEqual("a.txt, b.txt", Listing(temp.Path));
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _), "The document stays at its path.");
	}

	[TestMethod]
	public async Task Rename_ReplacingAFile_LeavesNeitherTheReplacedFileNorATemporaryItem()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			request: new DocumentRenameRequest(
				Identity: opened.Identity,
				ExpectedOnDiskStamp: opened.OnDiskStamp,
				DestinationPath: destination
			)
			{
				Overwrite = true,
			},

			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual("b.txt", Listing(temp.Path));
		Assert.AreEqual("from a", File.ReadAllText(destination));
	}

	[TestMethod]
	public async Task Rename_ReplacingAFile_DeletesTheReplacedFileThroughTheFileSystem()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new RecordingReplaceFileSystem();
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		await store.RenameAsync(
			request: new DocumentRenameRequest(
				Identity: opened.Identity,
				ExpectedOnDiskStamp: opened.OnDiskStamp,
				DestinationPath: destination
			)
			{
				Overwrite = true,
			},

			cancellationToken: TestContext.CancellationToken
		);

		string deleted = Assert.ContainsSingle(fileSystem.DeletedPaths);

		Assert.AreEqual(temp.Path, Path.GetDirectoryName(deleted), "The aside copy sits beside the destination.");
		Assert.IsTrue(Path.GetFileName(deleted).StartsWith('.') && Path.GetFileName(deleted).EndsWith(".replaced", StringComparison.Ordinal));
	}

	[TestMethod]
	public async Task Rename_ReplacingAFile_WhoseReplacedCopyCannotBeDeleted_StillRenamesTheDocument()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new RecordingReplaceFileSystem { RefuseDeletes = true };
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			request: new DocumentRenameRequest(
				Identity: opened.Identity,
				ExpectedOnDiskStamp: opened.OnDiskStamp,
				DestinationPath: destination
			)
			{
				Overwrite = true,
			},

			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.Outcome, "The move took the path, so the rename took place.");
		Assert.AreEqual("from a", File.ReadAllText(destination));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(destination), out _));
	}

	[TestMethod]
	public async Task Rename_ReplacingAFile_WhenTheMoveAndThePutBackBothFail_NamesWhereTheReplacedFileRemains()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new RecordingReplaceFileSystem { FailMovesFrom = 2 };
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "the only copy");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			request: new DocumentRenameRequest(
				Identity: opened.Identity,
				ExpectedOnDiskStamp: opened.OnDiskStamp,
				DestinationPath: destination
			)
			{
				Overwrite = true,
			},

			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.MoveStateUnknown, renamed.Outcome);

		string aside = Directory.GetFiles(temp.Path, ".*.replaced").Single();

		Assert.AreEqual("the only copy", File.ReadAllText(aside));
		Assert.Contains(aside, renamed.Failure!.Message);
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _), "The document keeps its path.");
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolderWhoseSourceHoldsAFileAnotherProgramHolds_KeepsBothFolders()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(Path.Combine(destination, "deep"));

		string held = Path.Combine(source, "held.bin");

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(held, "held by another program");
		File.WriteAllText(Path.Combine(destination, "old.txt"), "old");
		File.WriteAllText(Path.Combine(destination, "deep", "keep.txt"), "the only copy");

		await store.OpenAsync(Path.Combine(source, "util.txt"), s_openOptions, TestContext.CancellationToken);

		DocumentFolderRenameResult renamed;

		using (Hold(held))
		{
			renamed = await store.RenameFolderAsync(
				new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
				TestContext.CancellationToken
			);
		}

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, renamed.Outcome);
		Assert.AreEqual("the only copy", File.ReadAllText(Path.Combine(destination, "deep", "keep.txt")));
		Assert.AreEqual("old", File.ReadAllText(Path.Combine(destination, "old.txt")));
		Assert.AreEqual("held.bin, util.txt", Listing(source));
		Assert.AreEqual("deep, deep\\keep.txt, old.txt", Listing(destination));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(Path.Combine(source, "util.txt")), out _), "The document stays in the source folder.");
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolderWhoseDestinationHoldsAFileAnotherProgramHolds_KeepsBothFolders()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(Path.Combine(destination, "zz"));

		string held = Path.Combine(destination, "zz", "held.bin");

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(held, "held by another program");

		for (int index = 0; index < 5; index++)
			File.WriteAllText(Path.Combine(destination, $"old{index}.txt"), "old");

		await store.OpenAsync(Path.Combine(source, "util.txt"), s_openOptions, TestContext.CancellationToken);

		DocumentFolderRenameResult renamed;

		using (Hold(held))
		{
			renamed = await store.RenameFolderAsync(
				new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
				TestContext.CancellationToken
			);
		}

		Assert.AreNotEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);

		Assert.AreEqual(
			"old0.txt, old1.txt, old2.txt, old3.txt, old4.txt, zz, zz\\held.bin",
			Listing(destination),
			"No file of the destination was deleted."
		);

		Assert.AreEqual("util.txt", Listing(source));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolder_LeavesNoTemporaryItemBehind()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "old.txt"), "old");

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual("library, library\\util.txt", Listing(temp.Path));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingFromASourceThatDoesNotExist_KeepsTheDestination()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(destination);
		File.WriteAllText(Path.Combine(destination, "keep.txt"), "the only copy");

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(Path.Combine(temp.Path, "no-such-folder"), destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, renamed.Outcome);
		Assert.AreEqual("the only copy", File.ReadAllText(Path.Combine(destination, "keep.txt")));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingFromASourceThatIsAFile_KeepsTheDestination()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string destination = Path.Combine(temp.Path, "library");
		string source = Path.Combine(temp.Path, "a-file");

		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(destination, "keep.txt"), "the only copy");
		File.WriteAllText(source, "file");

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, renamed.Outcome);
		Assert.AreEqual("the only copy", File.ReadAllText(Path.Combine(destination, "keep.txt")));
		Assert.AreEqual("file", File.ReadAllText(source));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingWithACaseOnlyChange_RenamesInPlace()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "src");
		string destination = Path.Combine(temp.Path, "SRC");

		Directory.CreateDirectory(source);
		File.WriteAllText(Path.Combine(source, "a.txt"), "a");

		await store.OpenAsync(Path.Combine(source, "a.txt"), s_openOptions, TestContext.CancellationToken);

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual("SRC, SRC\\a.txt", Listing(temp.Path));
	}

	// Counts and fails the operations of a replacing rename, to observe the order in which it settles the replaced file.
	private sealed class RecordingReplaceFileSystem() : DocumentFileSystemDecorator(new LocalDocumentFileSystem())
	{
		private int _moves;

		public List<string> DeletedPaths { get; } = [];

		public bool RefuseDeletes { get; init; }

		// The first move that fails; the moves after it fail too.
		public int FailMovesFrom { get; init; }

		public override Task<FileMoveResult> MoveAsync(
			string sourcePath,
			string destinationPath,
			FileStamp expectedSourceStamp,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken = default
		)
		{
			if (FailMovesFrom > 0 && Interlocked.Increment(ref _moves) >= FailMovesFrom)
				return Task.FromResult(new FileMoveResult(FileMoveOutcome.MoveFailed));

			return base.MoveAsync(sourcePath, destinationPath, expectedSourceStamp, identityPolicy, cancellationToken);
		}

		public override Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default)
		{
			DeletedPaths.Add(path);

			return RefuseDeletes
				? Task.FromResult(new FileDeleteResult(FileDeleteOutcome.DeleteFailed))
				: base.DeleteAsync(path, expectedStamp, cancellationToken);
		}

		public override Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default)
		{
			DeletedPaths.Add(path);

			return RefuseDeletes
				? Task.FromResult(new FileDeleteResult(FileDeleteOutcome.DeleteFailed))
				: base.DeleteDirectoryAsync(path, cancellationToken);
		}
	}
}
