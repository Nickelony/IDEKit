using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

// A replacing rename carries a tracked document onto the path of an item that an overwrite deletes.
public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public void RenameRequests_OverwriteIsAnOptionalInitMemberBesideThePositionalOnes()
	{
		var identity = new DocumentRequestIdentity(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of(TestPath("a.txt")), 1);

		var file = new DocumentRenameRequest(identity, FileStamp.Missing, TestPath("b.txt"));
		var folder = new DocumentFolderRenameRequest(TestPath("a"), TestPath("b"));

		(DocumentRequestIdentity _, FileStamp _, string destinationPath) = file;
		(string sourceFolderPath, string _) = folder;

		Assert.IsFalse(file.Overwrite);
		Assert.IsFalse(folder.Overwrite);
		Assert.IsTrue((file with { Overwrite = true }).Overwrite);
		Assert.IsTrue((folder with { Overwrite = true }).Overwrite);
		Assert.AreEqual(TestPath("b.txt"), destinationPath);
		Assert.AreEqual(TestPath("a"), sourceFolderPath);
	}

	[TestMethod]
	public async Task Rename_ReplacingAnExistingFile_DeletesItAndMovesTheDocumentOntoItsPath()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot typed = RequireSnapshot(store.Replace(new DocumentReplaceRequest(opened.Identity, "from a, typed", opened.FileFormat)));

		DocumentRenameResult renamed = await store.RenameAsync(
			request: new DocumentRenameRequest(
				Identity: typed.Identity,
				ExpectedOnDiskStamp: typed.OnDiskStamp,
				DestinationPath: destination
			)
			{
				Overwrite = true,
			},

			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual(opened.DocumentKey, renamed.Snapshot!.DocumentKey);
		Assert.AreEqual("from a, typed", renamed.Snapshot.Content);
		Assert.IsTrue(renamed.Snapshot.IsDirty);
		Assert.IsFalse(File.Exists(source));
		Assert.AreEqual("from a", File.ReadAllText(destination));
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(source), out _));
	}

	[TestMethod]
	public async Task Rename_WithoutReplaceExisting_ReportsAnExistingDestinationAndKeepsBothFiles()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			request: new DocumentRenameRequest(Identity: opened.Identity, ExpectedOnDiskStamp: opened.OnDiskStamp, DestinationPath: destination),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.DestinationExists, renamed.Outcome);
		Assert.AreEqual("from b", File.ReadAllText(destination));
		Assert.IsTrue(File.Exists(source));
	}

	[TestMethod]
	public async Task Rename_ReplacingAFileWhoseSourceChanged_ReportsTheConflictAndDeletesNothing()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		File.WriteAllText(source, "changed by another program");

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

		Assert.AreEqual(DocumentRenameOutcome.ExternalFileConflict, renamed.Outcome);
		Assert.AreEqual("from b", File.ReadAllText(destination), "A stale request replaces nothing.");
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_ReplacingTheFileOfAnotherTrackedDocument_ReportsDestinationTracked()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "b.txt");

		File.WriteAllText(source, "from a");
		File.WriteAllText(destination, "from b");

		DocumentSnapshot opened = (await store.OpenAsync(source, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		await store.OpenAsync(destination, s_openOptions, TestContext.CancellationToken);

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

		Assert.AreEqual(DocumentRenameOutcome.DestinationTracked, renamed.Outcome);
		Assert.AreEqual("from b", File.ReadAllText(destination));
		Assert.IsTrue(File.Exists(source));
	}

	[TestMethod]
	public async Task Rename_ReplacingADirectory_ReportsDestinationExistsAndKeepsIt()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "a.txt");
		string destination = Path.Combine(temp.Path, "folder");

		File.WriteAllText(source, "from a");
		Directory.CreateDirectory(destination);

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

		Assert.AreEqual(DocumentRenameOutcome.DestinationExists, renamed.Outcome);
		Assert.IsTrue(Directory.Exists(destination));
		Assert.IsTrue(File.Exists(source));
	}

	[TestMethod]
	public async Task Rename_ReplacingWithACaseOnlyChange_NeverDeletesTheSourceItself()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "readme.txt");
		string destination = Path.Combine(temp.Path, "README.txt");

		File.WriteAllText(source, "text");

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

		Assert.AreEqual("text", File.ReadAllText(Directory.GetFiles(temp.Path).Single()));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAnExistingFolder_DeletesItAndRebasesTheDocuments()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "old.txt"), "old");

		DocumentSnapshot opened = (await store.OpenAsync(Path.Combine(source, "util.txt"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(Path.Combine(destination, "util.txt")), out DocumentSnapshot? moved));
		Assert.AreEqual(opened.DocumentKey, moved.DocumentKey);
		Assert.IsFalse(File.Exists(Path.Combine(destination, "old.txt")));
		Assert.IsFalse(Directory.Exists(source));
	}

	[TestMethod]
	public async Task RenameFolder_WithoutReplaceExisting_ReportsAnExistingDestinationAndKeepsIt()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "old.txt"), "old");

		await store.OpenAsync(Path.Combine(source, "util.txt"), s_openOptions, TestContext.CancellationToken);

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationExists, renamed.Outcome);
		Assert.IsTrue(File.Exists(Path.Combine(destination, "old.txt")));
		Assert.IsTrue(Directory.Exists(source));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAFolderThatHoldsATrackedDocument_ReportsDestinationTracked()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "lib");
		string destination = Path.Combine(temp.Path, "library");

		Directory.CreateDirectory(source);
		Directory.CreateDirectory(destination);

		File.WriteAllText(Path.Combine(source, "util.txt"), "util");
		File.WriteAllText(Path.Combine(destination, "old.txt"), "old");

		await store.OpenAsync(Path.Combine(source, "util.txt"), s_openOptions, TestContext.CancellationToken);

		await store.OpenAsync(Path.Combine(destination, "old.txt"), s_openOptions, TestContext.CancellationToken);

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationTracked, renamed.Outcome);
		Assert.IsTrue(File.Exists(Path.Combine(destination, "old.txt")));
		Assert.IsTrue(Directory.Exists(source));
	}

	[TestMethod]
	public async Task RenameFolder_ReplacingAnAncestorOfTheSource_ReportsDestinationExistsAndDeletesNothing()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string parent = Path.Combine(temp.Path, "parent");
		string source = Path.Combine(parent, "child");

		Directory.CreateDirectory(source);
		File.WriteAllText(Path.Combine(source, "util.txt"), "util");

		await store.OpenAsync(Path.Combine(source, "util.txt"), s_openOptions, TestContext.CancellationToken);

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, parent) { Overwrite = true },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationExists, renamed.Outcome);
		Assert.IsTrue(File.Exists(Path.Combine(source, "util.txt")), "Deleting the destination would have deleted the source.");
	}
}
