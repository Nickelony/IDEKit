using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>Pins the success set that each store result names in its <c>Succeeded</c> predicate.</summary>
[TestClass]
public sealed class DocumentResultSucceededTests
{
	private static readonly DocumentRequestIdentity s_identity = default;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Open_SucceededIsOpenedOrAlreadyOpen()
	{
		AssertSuccessSet<DocumentOpenOutcome>(
			outcome => new DocumentOpenResult(outcome, Snapshot: null).Succeeded,
			DocumentOpenOutcome.Opened,
			DocumentOpenOutcome.AlreadyOpen
		);
	}

	[TestMethod]
	public void Save_SucceededIsSaved()
	{
		AssertSuccessSet<DocumentSaveOutcome>(
			outcome => new DocumentSaveResult(outcome, s_identity, Snapshot: null).Succeeded,
			DocumentSaveOutcome.Saved
		);
	}

	[TestMethod]
	public void SaveAs_SucceededIsSavedAs()
	{
		AssertSuccessSet<DocumentSaveAsOutcome>(
			outcome => new DocumentSaveAsResult(outcome, s_identity, Snapshot: null).Succeeded,
			DocumentSaveAsOutcome.SavedAs
		);
	}

	[TestMethod]
	public void Rename_SucceededIsRenamedOrUnchanged()
	{
		AssertSuccessSet<DocumentRenameOutcome>(
			outcome => new DocumentRenameResult(outcome, s_identity, Snapshot: null).Succeeded,
			DocumentRenameOutcome.Renamed,
			DocumentRenameOutcome.Unchanged
		);
	}

	[TestMethod]
	public void Delete_SucceededIsDeleted()
	{
		AssertSuccessSet<DocumentDeleteOutcome>(
			outcome => new DocumentDeleteResult(outcome, s_identity, Snapshot: null).Succeeded,
			DocumentDeleteOutcome.Deleted
		);
	}

	[TestMethod]
	public void Reload_SucceededIsReloadedOrUnchanged_AndNotFileMissing()
	{
		AssertSuccessSet<DocumentReloadOutcome>(
			outcome => new DocumentReloadResult(outcome, s_identity, Snapshot: null).Succeeded,
			DocumentReloadOutcome.Reloaded,
			DocumentReloadOutcome.Unchanged
		);
	}

	[TestMethod]
	public void FolderRename_SucceededIsRenamedOrUnchanged()
	{
		AssertSuccessSet<DocumentFolderRenameOutcome>(
			outcome => new DocumentFolderRenameResult(outcome, "source", "destination", []).Succeeded,
			DocumentFolderRenameOutcome.Renamed,
			DocumentFolderRenameOutcome.Unchanged
		);
	}

	[TestMethod]
	public void FolderDelete_SucceededIsDeleted()
	{
		AssertSuccessSet<DocumentFolderDeleteOutcome>(
			outcome => new DocumentFolderDeleteResult(outcome, "folder", []).Succeeded,
			DocumentFolderDeleteOutcome.Deleted
		);
	}

	[TestMethod]
	public void Close_SucceededIsClosed()
	{
		AssertSuccessSet<DocumentCloseOutcome>(
			outcome => new DocumentCloseResult(outcome, s_identity, Snapshot: null).Succeeded,
			DocumentCloseOutcome.Closed
		);
	}

	[TestMethod]
	public void ConflictResolution_SucceededIsResolvedWithDiskOrResolvedWithLogical()
	{
		AssertSuccessSet<DocumentConflictResolutionOutcome>(
			outcome => new DocumentConflictResolutionResult(outcome, DocumentConflictResolutionMode.ResolveWithDisk, s_identity, Snapshot: null).Succeeded,
			DocumentConflictResolutionOutcome.ResolvedWithDisk,
			DocumentConflictResolutionOutcome.ResolvedWithLogical
		);
	}

	[TestMethod]
	public async Task ASuccessfulStoreResult_CarriesTheSnapshotThatItsPredicateAnnounces()
	{
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult untitled = store.CreateUntitled("one");

		// CreateUntitled returns Opened today, so the predicate holds and the snapshot is set without a null-forgiving operator.
		Assert.IsTrue(untitled.Succeeded);
		Assert.AreEqual("one", untitled.Snapshot.Content);
	}

	[TestMethod]
	public async Task EveryOperationOfARealStore_ThatSucceeds_CarriesItsSnapshot()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("one.txt");

		File.WriteAllText(path, "one");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult opened = await store.OpenAsync(path, cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(opened.Succeeded);
		Assert.IsNotNull(opened.Snapshot);

		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Snapshot.Identity, "two", opened.Snapshot.FileFormat)).Snapshot!;

		DocumentReloadResult unchanged = await store.ReloadAsync(new DocumentReloadRequest(opened.Snapshot.Identity), TestContext.CancellationToken);

		// A dirty document with an unchanged file reloads as unchanged, or reports its unsaved text; either way the predicate agrees with the outcome.
		Assert.AreEqual(unchanged.Outcome is DocumentReloadOutcome.Reloaded or DocumentReloadOutcome.Unchanged, unchanged.Succeeded);

		DocumentSaveResult saved = await store.SaveAsync(new DocumentSaveRequest(edited.Identity, edited.OnDiskStamp), TestContext.CancellationToken);

		Assert.IsTrue(saved.Succeeded);
		Assert.IsFalse(saved.Snapshot.IsDirty);

		DocumentRenameResult renamed = await store.RenameAsync(
			new DocumentRenameRequest(saved.Snapshot.Identity, saved.Snapshot.OnDiskStamp, temp.GetFilePath("renamed.txt")),
			TestContext.CancellationToken
		);

		Assert.IsTrue(renamed.Succeeded);
		Assert.AreEqual(temp.GetFilePath("renamed.txt"), renamed.Snapshot.DocumentUri.LocalPath);

		DocumentSaveAsResult savedAs = await store.SaveAsAsync(
			new DocumentSaveAsRequest(renamed.Snapshot.Identity, renamed.Snapshot.OnDiskStamp, temp.GetFilePath("copy.txt")),
			TestContext.CancellationToken
		);

		Assert.IsTrue(savedAs.Succeeded);
		Assert.AreEqual(temp.GetFilePath("copy.txt"), savedAs.Snapshot.DocumentUri.LocalPath);

		DocumentDeleteResult deleted = await store.DeleteAsync(
			new DocumentDeleteRequest(savedAs.Snapshot.Identity, savedAs.Snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.IsTrue(deleted.Succeeded);
		Assert.AreEqual(temp.GetFilePath("copy.txt"), deleted.Snapshot.DocumentUri.LocalPath);
	}

	[TestMethod]
	public async Task AResolvedConflict_AClosedDocument_AndADeletedFolder_CarryWhatTheirPredicatesAnnounce()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("one.txt");

		File.WriteAllText(path, "one");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult opened = await store.OpenAsync(path, cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(opened.Succeeded);

		DocumentSnapshot dirty = store.Replace(new DocumentReplaceRequest(opened.Snapshot.Identity, "two", opened.Snapshot.FileFormat)).Snapshot!;

		File.WriteAllText(path, "changed on disk");

		DocumentReloadResult conflict = await store.ReloadAsync(new DocumentReloadRequest(dirty.Identity), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, conflict.Outcome);
		Assert.IsFalse(conflict.Succeeded);

		DocumentConflictResolutionResult resolved = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(dirty.Identity, conflict.ObservedOnDiskStamp!.Value, DocumentConflictResolutionMode.ResolveWithDisk),
			TestContext.CancellationToken
		);

		Assert.IsTrue(resolved.Succeeded);
		Assert.AreEqual("changed on disk", resolved.Snapshot.Content);

		DocumentCloseResult closed = store.Close(new DocumentCloseRequest(resolved.Snapshot.Identity));

		Assert.IsTrue(closed.Succeeded);
		Assert.AreEqual(path, closed.Snapshot.DocumentUri.LocalPath);

		// A second close finds no document, which is no success.
		Assert.IsFalse(store.Close(new DocumentCloseRequest(resolved.Snapshot.Identity)).Succeeded);

		string folder = temp.GetFilePath("folder");

		Directory.CreateDirectory(folder);

		DocumentFolderDeleteResult deleted = await store.DeleteFolderAsync(new DocumentFolderDeleteRequest(folder), TestContext.CancellationToken);

		Assert.IsTrue(deleted.Succeeded);
		Assert.IsFalse(Directory.Exists(folder));
	}

	private static void AssertSuccessSet<TOutcome>(Func<TOutcome, bool> succeeded, params TOutcome[] expected)
		where TOutcome : struct, Enum
	{
		foreach (TOutcome outcome in Enum.GetValues<TOutcome>())
			Assert.AreEqual(expected.Contains(outcome), succeeded(outcome), outcome.ToString());
	}
}
