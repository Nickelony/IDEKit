using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

// A replacing rename names the copy it set aside when a failed move leaves it there, and sets aside an item whose name
// takes the whole length of a path component.
public sealed partial class DocumentStoreTests
{
	private static string FindAside(string root) => Directory.EnumerateFileSystemEntries(root, "*.replaced").Single();

	[TestMethod]
	public async Task Rename_ReplacingAFile_WhenTheMoveThrowsAndThePutBackThrows_NamesWhereTheReplacedFileRemains()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new ScriptedMoveFileSystem { ThrowOnMoves = [2, 3] };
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

		string aside = FindAside(temp.Path);

		Assert.AreEqual(DocumentRenameOutcome.MoveStateUnknown, renamed.Outcome);
		Assert.Contains(aside, renamed.Failure!.Message);
		Assert.AreEqual("the only copy", File.ReadAllText(aside));
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _), "The document keeps its path.");
	}

	[TestMethod]
	public async Task Rename_ReplacingAFile_WhenTheMoveThrowsAndThePutBackWorks_FailsTheMoveAndKeepsTheDestination()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new ScriptedMoveFileSystem { ThrowOnMoves = [2] };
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

		Assert.AreEqual(DocumentRenameOutcome.MoveFailed, renamed.Outcome);
		Assert.AreEqual("a.txt, b.txt", Listing(temp.Path));
		Assert.AreEqual("the only copy", File.ReadAllText(destination));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolder_WhenTheMoveThrowsAndThePutBackThrows_NamesWhereTheReplacedFolderRemains()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new ScriptedMoveFileSystem { ThrowOnMoves = [2, 3] };
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "keep.txt"), "the only copy");

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		string aside = FindAside(temp.Path);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveStateUnknown, renamed.Outcome);
		Assert.Contains(aside, renamed.Failure!.Message);
		Assert.AreEqual("the only copy", File.ReadAllText(Path.Combine(aside, "keep.txt")));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolder_WhenTheMoveThrowsAndThePutBackWorks_FailsTheMoveAndKeepsTheDestination()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new ScriptedMoveFileSystem { ThrowOnMoves = [2] };
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "keep.txt"), "the only copy");

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, renamed.Outcome);
		Assert.AreEqual("the only copy", File.ReadAllText(Path.Combine(destination, "keep.txt")));
	}

	[TestMethod]
	public async Task Rename_ReplacingAFile_WhenTheMoveLeavesItsStateUnknown_NamesTheAsideCopy()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new ScriptedMoveFileSystem { UnknownOnMove = 2 };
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

		string aside = FindAside(temp.Path);

		Assert.AreEqual(DocumentRenameOutcome.MoveStateUnknown, renamed.Outcome);
		Assert.Contains("scripted: unknown", renamed.Failure!.Message, "The failure keeps the reason of the move.");
		Assert.Contains(aside, renamed.Failure.Message);
		Assert.AreEqual("the only copy", File.ReadAllText(aside));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolder_WhenTheMoveLeavesItsStateUnknown_NamesTheAsideCopy()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new ScriptedMoveFileSystem { UnknownOnMove = 2 };
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "keep.txt"), "the only copy");

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		string aside = FindAside(temp.Path);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveStateUnknown, renamed.Outcome);
		Assert.Contains("scripted: unknown", renamed.Failure!.Message);
		Assert.Contains(aside, renamed.Failure.Message);
		Assert.AreEqual("the only copy", File.ReadAllText(Path.Combine(aside, "keep.txt")));
	}

	[TestMethod]
	public async Task Rename_ReplacingAFileWithALongName_SetsItAsideAndReplacesIt()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, new string('b', 230) + ".txt");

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
		Assert.AreEqual("from a", File.ReadAllText(destination));
		Assert.AreEqual(1, Directory.GetFileSystemEntries(temp.Path).Length, "No set-aside copy stays behind.");
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolderWithALongName_SetsItAsideAndReplacesIt()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, new string('d', 235));

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "old.txt"), "old");

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual("util", File.ReadAllText(Path.Combine(destination, "util.txt")));
		Assert.AreEqual(1, Directory.GetFileSystemEntries(temp.Path).Length, "No set-aside copy stays behind.");
		Assert.IsFalse(File.Exists(Path.Combine(destination, "old.txt")));
	}

	// Throws on, or answers an unknown state for, chosen moves of a replacing rename, counted from one: the move that sets the
	// destination aside is the first, the move of the source the second, and the put-back the third.
	private sealed class ScriptedMoveFileSystem() : DocumentFileSystemDecorator(new LocalDocumentFileSystem())
	{
		private int _moves;

		public int[] ThrowOnMoves { get; init; } = [];

		public int UnknownOnMove { get; init; }

		public override Task<FileMoveResult> MoveAsync(
			string sourcePath,
			string destinationPath,
			FileStamp expectedSourceStamp,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken = default
		)
		{
			return Script() is { } scripted
				? Task.FromResult(scripted)
				: base.MoveAsync(sourcePath, destinationPath, expectedSourceStamp, identityPolicy, cancellationToken);
		}

		public override Task<FileMoveResult> MoveDirectoryAsync(
			string sourcePath,
			string destinationPath,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken = default
		)
		{
			return Script() is { } scripted
				? Task.FromResult(scripted)
				: base.MoveDirectoryAsync(sourcePath, destinationPath, identityPolicy, cancellationToken);
		}

		private FileMoveResult? Script()
		{
			int number = Interlocked.Increment(ref _moves);

			if (ThrowOnMoves.Contains(number))
				throw new IOException("scripted: the move failed");

			return number == UnknownOnMove
				? new FileMoveResult(
					FileMoveOutcome.MoveStateUnknown,
					Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.MoveStateUnknown, "scripted: unknown")
				)
				: null;
		}
	}
}
