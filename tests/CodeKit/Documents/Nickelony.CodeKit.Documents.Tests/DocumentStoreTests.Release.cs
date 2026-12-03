using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	private static DocumentCloseRequest ReleaseOf(DocumentSnapshot snapshot) => new(snapshot.Identity);

	private async Task<DocumentSnapshot> OpenSnapshotAsync(DocumentStore store, string path) =>
		(await store.OpenAsync(path, s_openOptions, TestContext.CancellationToken)).Snapshot!;

	[TestMethod]
	public async Task Release_OfAnOpenedDocument_StopsTrackingItAndALaterOpenReadsTheFileAgain()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		DocumentCloseResult released = store.Close(ReleaseOf(opened));

		Assert.AreEqual(DocumentCloseOutcome.Closed, released.Outcome);
		Assert.AreEqual(opened.Identity, released.RequestedIdentity);
		Assert.AreEqual(opened.DocumentKey, released.Snapshot!.DocumentKey);
		Assert.AreEqual("disk", released.Snapshot.Content);
		Assert.IsFalse(store.TryGetSnapshot(opened.DocumentUri, out _));
		Assert.IsEmpty(store.GetSnapshots());

		DocumentOpenResult reopened = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, reopened.Outcome);
		Assert.AreNotEqual(opened.DocumentKey, reopened.Snapshot!.DocumentKey);
		Assert.AreEqual(2, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task Release_ThenARequestWithTheReleasedIdentity_ReportsDocumentNotFound()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Close(ReleaseOf(opened));

		DocumentMutationResult replaced = store.Replace(new DocumentReplaceRequest(opened.Identity, "late", opened.FileFormat));
		DocumentSaveResult committed = await store.SaveAsync(CreateCommitRequest(opened), TestContext.CancellationToken);
		DocumentCloseResult again = store.Close(ReleaseOf(opened));

		Assert.AreEqual(DocumentMutationOutcome.DocumentNotFound, replaced.Outcome);
		Assert.AreEqual(DocumentSaveOutcome.DocumentNotFound, committed.Outcome);
		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, again.Outcome);
		Assert.IsNull(again.Snapshot);
	}

	[TestMethod]
	public async Task Release_WithTheIdentityOfAnEarlierInstance_ReportsStaleDocumentInstanceAndKeepsTheNewOne()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Close(ReleaseOf(first));

		DocumentSnapshot second = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentCloseResult stale = store.Close(ReleaseOf(first));

		Assert.AreEqual(DocumentCloseOutcome.StaleInstance, stale.Outcome);
		Assert.AreEqual(second.DocumentKey, stale.Snapshot!.DocumentKey);
		Assert.IsTrue(store.TryGetSnapshot(second.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Release_OfADocumentWithUnsavedChanges_ReportsUnsavedChangesUntilTheCommit()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		DocumentCloseResult refused = store.Close(ReleaseOf(edited));

		Assert.AreEqual(DocumentCloseOutcome.UnsavedChanges, refused.Outcome);
		Assert.AreEqual("logical", refused.Snapshot!.Content);
		Assert.IsTrue(refused.Snapshot.IsDirty);
		Assert.IsTrue(store.TryGetSnapshot(edited.DocumentUri, out _));

		DocumentSaveResult committed = await store.SaveAsync(CreateCommitRequest(edited), TestContext.CancellationToken);
		DocumentCloseResult released = store.Close(ReleaseOf(committed.Snapshot!));

		Assert.AreEqual(DocumentSaveOutcome.Saved, committed.Outcome);
		Assert.AreEqual(DocumentCloseOutcome.Closed, released.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(edited.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Release_AfterTheChangesWereDiscarded_ReleasesTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;
		DocumentSnapshot discarded = store.Discard(new DocumentDiscardRequest(edited.Identity)).Snapshot!;

		DocumentCloseResult released = store.Close(ReleaseOf(discarded));

		Assert.AreEqual(DocumentCloseOutcome.Closed, released.Outcome);
		Assert.AreEqual("disk", released.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Release_AfterAReplacementAdvancedTheVersion_ReportsStaleDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat));

		DocumentCloseResult stale = store.Close(ReleaseOf(opened));

		Assert.AreEqual(DocumentCloseOutcome.StaleVersion, stale.Outcome);
		Assert.AreEqual("logical", stale.Snapshot!.Content);
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileACommitIsInFlight_ReportsOperationInProgressAndKeepsTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		Task<DocumentSaveResult> commit = store.SaveAsync(CreateCommitRequest(edited), TestContext.CancellationToken);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentCloseResult held = store.Close(ReleaseOf(edited));

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, held.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(edited.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		DocumentSaveResult committed = await commit;

		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(ReleaseOf(committed.Snapshot!)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileASaveAsIsInFlight_ReportsOperationInProgressAndKeepsTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		fileSystem.CapturedStamps.Enqueue(opened.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		Task<DocumentSaveAsResult> saveAs = store.SaveAsAsync(
			new DocumentSaveAsRequest(opened.Identity, opened.OnDiskStamp, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentCloseResult held = store.Close(ReleaseOf(opened));

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, held.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "saved")
			)
		);

		DocumentSaveAsResult saved = await saveAs;

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome);
		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(ReleaseOf(saved.Snapshot!)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileADeleteIsInFlight_ReportsOperationInProgressAndTheDeleteRemovesTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(opened.Identity, opened.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, store.Close(ReleaseOf(opened)).Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, (await delete).Outcome);
		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, store.Close(ReleaseOf(opened)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileAFolderDeleteCoversTheDocument_ReportsOperationInProgressAndKeepsTheOthers()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot inside = await OpenSnapshotAsync(store, TestPath("folder", "one.lua"));
		DocumentSnapshot outside = await OpenSnapshotAsync(store, TestPath("other", "two.lua"));

		Task<DocumentFolderDeleteResult> delete = store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		// The directory operation holds the gate of every document it covers, and a document outside it is released as usual.
		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, store.Close(ReleaseOf(inside)).Outcome);
		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(ReleaseOf(outside)).Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, (await delete).Outcome);
		Assert.IsEmpty(store.GetSnapshots());
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileAFolderRenameCoversTheDocument_ReportsOperationInProgress()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot inside = await OpenSnapshotAsync(store, TestPath("folder", "one.lua"));

		Task<DocumentFolderRenameResult> rename = store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, store.Close(ReleaseOf(inside)).Outcome);

		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));

		DocumentFolderRenameResult renamed = await rename;

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(ReleaseOf(renamed.Snapshots[0])).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileTheOpenOfThePathIsLoading_ReportsDocumentNotFoundAndTheOpenCompletes()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Close(ReleaseOf(first));

		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;

		Task<DocumentOpenResult> reopen = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		await fileSystem.Reads.WhenReachedAsync(2);

		// The path is not tracked while its load is in flight, so the release of the earlier instance finds nothing to stop tracking.
		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, store.Close(ReleaseOf(first)).Outcome);

		pendingRead.SetResult(FileReadResult.FromContent("late", s_defaultFormat, first.OnDiskStamp));

		DocumentOpenResult reopened = await reopen;

		Assert.AreEqual(DocumentOpenOutcome.Opened, reopened.Outcome);
		Assert.AreEqual("late", reopened.Snapshot!.Content);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
	}

	[TestMethod]
	public async Task GetSnapshots_ReturnsEveryTrackedDocumentInIdOrderWhateverItsFolder()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await OpenSnapshotAsync(store, TestPath("b", "two.lua"));
		await OpenSnapshotAsync(store, TestPath("a", "one.lua"));

		DocumentSnapshot released = await OpenSnapshotAsync(store, TestPath("c", "three.lua"));

		store.Close(ReleaseOf(released));

		Assert.AreSequenceEqual(
			[TestPath("a", "one.lua"), TestPath("b", "two.lua")],
			store.GetSnapshots().Select(snapshot => snapshot.DocumentUri.LocalPath)
		);
	}
}
