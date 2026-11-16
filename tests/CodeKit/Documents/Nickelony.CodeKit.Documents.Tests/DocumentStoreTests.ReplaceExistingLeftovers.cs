using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

// A replacing rename deletes the copy it set aside, clears the read-only attribute that refuses that delete, and names
// the copy on the result when it stays.
public sealed partial class DocumentStoreTests
{
	private static void ClearReadOnlyBelow(string root)
	{
		foreach (string path in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
			File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
	}

	[TestMethod]
	public async Task Rename_ReplacingAReadOnlyFile_DeletesTheReplacedFileAndLeavesNothingBehind()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "locked.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "locked");

		File.SetAttributes(destination, FileAttributes.ReadOnly);

		try
		{
			DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

			DocumentRenameResult renamed = await store.RenameAsync(
				request: new DocumentRenameRequest(Identity: opened.Identity, ExpectedOnDiskStamp: opened.OnDiskStamp, DestinationPath: destination, ReplaceExisting: true),
				cancellationToken: TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.Outcome);
			Assert.AreEqual("locked.txt", Listing(temp.Path), "No set-aside copy stays behind.");
			Assert.AreEqual("from a", File.ReadAllText(destination));
			Assert.IsNull(renamed.LeftoverPath);
		}
		finally
		{
			ClearReadOnlyBelow(temp.Path);
		}
	}

	[TestMethod]
	public async Task RenameDirectory_ReplacingADirectoryHoldingAReadOnlyFile_DeletesTheWholeReplacedDirectory()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(Path.Combine(destination, "deep"));

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "a-first.txt"), "old");
		File.WriteAllText(Path.Combine(destination, "deep", "ro.txt"), "read-only");

		File.SetAttributes(Path.Combine(destination, "deep", "ro.txt"), FileAttributes.ReadOnly);

		try
		{
			DocumentDirectoryRenameResult renamed = await store.RenameDirectoryAsync(
				new DocumentDirectoryRenameRequest(source, destination, ReplaceExisting: true),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.Outcome);
			Assert.AreEqual("library, library\\util.txt", Listing(temp.Path));
			Assert.IsNull(renamed.LeftoverPath);
		}
		finally
		{
			ClearReadOnlyBelow(temp.Path);
		}
	}

	[TestMethod]
	public async Task RenameDirectory_ReplacingADirectoryThatIsReadOnlyItself_DeletesIt()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.SetAttributes(destination, File.GetAttributes(destination) | FileAttributes.ReadOnly);

		try
		{
			DocumentDirectoryRenameResult renamed = await store.RenameDirectoryAsync(
				new DocumentDirectoryRenameRequest(source, destination, ReplaceExisting: true),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.Outcome);
			Assert.AreEqual("library, library\\util.txt", Listing(temp.Path));
			Assert.IsNull(renamed.LeftoverPath);
		}
		finally
		{
			ClearReadOnlyBelow(temp.Path);
		}
	}

	[TestMethod]
	public async Task Rename_ReplacingAFile_WhoseReplacedCopyCannotBeDeleted_NamesTheLeftoverOnTheResult()
	{
		using var temp = new TemporaryDirectory();
		var fileSystem = new RecordingReplaceFileSystem { RefuseDeletes = true };
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			request: new DocumentRenameRequest(Identity: opened.Identity, ExpectedOnDiskStamp: opened.OnDiskStamp, DestinationPath: destination, ReplaceExisting: true),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.Outcome);
		Assert.IsNotNull(renamed.LeftoverPath);
		Assert.AreEqual(temp.Path, Path.GetDirectoryName(renamed.LeftoverPath));
		Assert.AreEqual("from b", File.ReadAllText(renamed.LeftoverPath), "The leftover is the replaced file.");
		Assert.AreEqual("from a", File.ReadAllText(destination));
	}

	[TestMethod]
	public async Task RenameDirectory_ReplacingADirectory_WhoseReplacedCopyCannotBeDeleted_NamesTheLeftoverOnTheResult()
	{
		using var temp = new TemporaryDirectory();
		var fileSystem = new RecordingReplaceFileSystem { RefuseDeletes = true };
		await using var store = new DocumentStore(fileSystem);

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "old.txt"), "old");

		DocumentDirectoryRenameResult renamed = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(source, destination, ReplaceExisting: true),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.Outcome);
		Assert.IsNotNull(renamed.LeftoverPath);
		Assert.AreEqual(temp.Path, Path.GetDirectoryName(renamed.LeftoverPath));
		Assert.AreEqual("old", File.ReadAllText(Path.Combine(renamed.LeftoverPath, "old.txt")), "The leftover is the replaced folder.");
		Assert.AreEqual("util", File.ReadAllText(Path.Combine(destination, "util.txt")));
	}
}
