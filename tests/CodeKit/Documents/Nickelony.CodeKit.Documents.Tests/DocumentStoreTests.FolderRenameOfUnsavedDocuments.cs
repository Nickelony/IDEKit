using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task RenameFolder_OfDocumentsThatWereNeverSaved_RetargetsThemAsAFileRenameDoes()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "new-folder");
		string destination = Path.Combine(temp.Path, "other-folder");

		DocumentSnapshot first = (
			await store.OpenAsync(Path.Combine(source, "draft.txt"), s_openOptions with { CreateIfMissing = true }, TestContext.CancellationToken)
		).Snapshot!;

		DocumentSnapshot second = (
			await store.OpenAsync(
				Path.Combine(source, "sub", "two.txt"),

				s_openOptions with
				{
					CreateIfMissing = true,
				},

				TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);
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
	public async Task RenameFolder_OfDocumentsThatWereNeverSaved_ToAFolderThatExists_ReportsTheDestinationAndChangesNothing()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string source = Path.Combine(temp.Path, "new-folder");
		string destination = Path.Combine(temp.Path, "existing-folder");

		Directory.CreateDirectory(destination);

		DocumentSnapshot draft = (
			await store.OpenAsync(Path.Combine(source, "draft.txt"), s_openOptions with { CreateIfMissing = true }, TestContext.CancellationToken)
		).Snapshot!;

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(source, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationExists, renamed.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(draft.DocumentUri, out DocumentSnapshot? kept));
		Assert.AreEqual(draft.DocumentKey, kept.DocumentKey);
	}

	[TestMethod]
	public async Task RenameFolder_OfAMissingFolderWithoutTrackedDocuments_StillFailsToMove()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentFolderRenameResult renamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(Path.Combine(temp.Path, "missing"), Path.Combine(temp.Path, "other")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, renamed.Outcome);
	}
}
