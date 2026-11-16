using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task RenameDirectory_OfDocumentsThatWereNeverSaved_RetargetsThemAsAFileRenameDoes()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "new-folder");
		string destination = Path.Combine(temp.Path, "other-folder");

		DocumentSnapshot first = (
			await store.OpenAsync(Path.Combine(source, "draft.txt"), s_openOptions with { CreateIfMissing = true }, TestContext.CancellationToken)
		).Snapshot!;

		DocumentSnapshot second = (
			await store.OpenAsync(Path.Combine(source, "sub", "two.txt"), s_openOptions with { CreateIfMissing = true }, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDirectoryRenameResult renamed = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(source, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual(2, renamed.Snapshots.Count);

		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(Path.Combine(destination, "draft.txt")), out DocumentSnapshot? movedFirst));
		Assert.AreEqual(first.DocumentKey, movedFirst.DocumentKey);
		Assert.AreEqual(FileStamp.Missing, movedFirst.OnDiskStamp);

		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(Path.Combine(destination, "sub", "two.txt")), out DocumentSnapshot? movedSecond));
		Assert.AreEqual(second.DocumentKey, movedSecond.DocumentKey);

		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(Path.Combine(source, "draft.txt")), out _));
		Assert.IsFalse(Directory.Exists(source));
		Assert.IsFalse(Directory.Exists(destination), "Nothing was on disk, so nothing moved.");
	}

	[TestMethod]
	public async Task RenameDirectory_OfDocumentsThatWereNeverSaved_ToADirectoryThatExists_ReportsTheDestinationAndChangesNothing()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "new-folder");
		string destination = Path.Combine(temp.Path, "existing-folder");

		Directory.CreateDirectory(destination);

		DocumentSnapshot draft = (
			await store.OpenAsync(Path.Combine(source, "draft.txt"), s_openOptions with { CreateIfMissing = true }, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDirectoryRenameResult renamed = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(source, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationExists, renamed.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(draft.DocumentUri, out DocumentSnapshot? kept));
		Assert.AreEqual(draft.DocumentKey, kept.DocumentKey);
	}

	[TestMethod]
	public async Task RenameDirectory_OfAMissingDirectoryWithoutTrackedDocuments_StillFailsToMove()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentDirectoryRenameResult renamed = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(Path.Combine(temp.Path, "missing"), Path.Combine(temp.Path, "other")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.MoveFailed, renamed.Outcome);
	}
}
