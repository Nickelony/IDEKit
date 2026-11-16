using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	private static DocumentReleaseRequest ReleaseOf(DocumentSnapshot snapshot) => new(snapshot.Identity);

	private async Task<DocumentSnapshot> OpenSnapshotAsync(DocumentStore store, string path) =>
		(await store.OpenAsync(path, s_openOptions, TestContext.CancellationToken)).Snapshot!;

	[TestMethod]
	public async Task Release_OfAnOpenedDocument_StopsTrackingItAndALaterOpenReadsTheFileAgain()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		DocumentReleaseResult released = store.Release(ReleaseOf(opened));

		Assert.AreEqual(DocumentReleaseOutcome.Released, released.Outcome);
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

		store.Release(ReleaseOf(opened));

		DocumentMutationResult replaced = store.Replace(new DocumentReplaceRequest(opened.Identity, "late", opened.FileFormat));
		DocumentCommitResult committed = await store.CommitAsync(CreateCommitRequest(opened), TestContext.CancellationToken);
		DocumentReleaseResult again = store.Release(ReleaseOf(opened));

		Assert.AreEqual(DocumentMutationOutcome.DocumentNotFound, replaced.Outcome);
		Assert.AreEqual(DocumentCommitOutcome.DocumentNotFound, committed.Outcome);
		Assert.AreEqual(DocumentReleaseOutcome.DocumentNotFound, again.Outcome);
		Assert.IsNull(again.Snapshot);
	}

	[TestMethod]
	public async Task Release_WithTheIdentityOfAnEarlierInstance_ReportsStaleDocumentInstanceAndKeepsTheNewOne()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Release(ReleaseOf(first));

		DocumentSnapshot second = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentReleaseResult stale = store.Release(ReleaseOf(first));

		Assert.AreEqual(DocumentReleaseOutcome.StaleDocumentInstance, stale.Outcome);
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

		DocumentReleaseResult refused = store.Release(ReleaseOf(edited));

		Assert.AreEqual(DocumentReleaseOutcome.UnsavedChanges, refused.Outcome);
		Assert.AreEqual("logical", refused.Snapshot!.Content);
		Assert.IsTrue(refused.Snapshot.IsDirty);
		Assert.IsTrue(store.TryGetSnapshot(edited.DocumentUri, out _));

		DocumentCommitResult committed = await store.CommitAsync(CreateCommitRequest(edited), TestContext.CancellationToken);
		DocumentReleaseResult released = store.Release(ReleaseOf(committed.Snapshot!));

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreEqual(DocumentReleaseOutcome.Released, released.Outcome);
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

		DocumentReleaseResult released = store.Release(ReleaseOf(discarded));

		Assert.AreEqual(DocumentReleaseOutcome.Released, released.Outcome);
		Assert.AreEqual("disk", released.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Release_AfterAReplacementAdvancedTheVersion_ReportsStaleDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat));

		DocumentReleaseResult stale = store.Release(ReleaseOf(opened));

		Assert.AreEqual(DocumentReleaseOutcome.StaleDocument, stale.Outcome);
		Assert.AreEqual("logical", stale.Snapshot!.Content);
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileACommitIsInFlight_ReportsOperationInProgressAndKeepsTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		Task<DocumentCommitResult> commit = store.CommitAsync(CreateCommitRequest(edited), TestContext.CancellationToken);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentReleaseResult held = store.Release(ReleaseOf(edited));

		Assert.AreEqual(DocumentReleaseOutcome.OperationInProgress, held.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(edited.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		DocumentCommitResult committed = await commit;

		Assert.AreEqual(DocumentReleaseOutcome.Released, store.Release(ReleaseOf(committed.Snapshot!)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileASaveAsIsInFlight_ReportsOperationInProgressAndKeepsTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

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

		DocumentReleaseResult held = store.Release(ReleaseOf(opened));

		Assert.AreEqual(DocumentReleaseOutcome.OperationInProgress, held.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "saved")
			)
		);

		DocumentSaveAsResult saved = await saveAs;

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome);
		Assert.AreEqual(DocumentReleaseOutcome.Released, store.Release(ReleaseOf(saved.Snapshot!)).Outcome);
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

		Assert.AreEqual(DocumentReleaseOutcome.OperationInProgress, store.Release(ReleaseOf(opened)).Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, (await delete).Outcome);
		Assert.AreEqual(DocumentReleaseOutcome.DocumentNotFound, store.Release(ReleaseOf(opened)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileADirectoryDeleteCoversTheDocument_ReportsOperationInProgressAndKeepsTheOthers()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot inside = await OpenSnapshotAsync(store, TestPath("folder", "one.lua"));
		DocumentSnapshot outside = await OpenSnapshotAsync(store, TestPath("other", "two.lua"));

		Task<DocumentDirectoryDeleteResult> delete = store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		// The directory operation holds the gate of every document it covers, and a document outside it is released as usual.
		Assert.AreEqual(DocumentReleaseOutcome.OperationInProgress, store.Release(ReleaseOf(inside)).Outcome);
		Assert.AreEqual(DocumentReleaseOutcome.Released, store.Release(ReleaseOf(outside)).Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, (await delete).Outcome);
		Assert.IsEmpty(store.GetSnapshots());
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileADirectoryRenameCoversTheDocument_ReportsOperationInProgress()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot inside = await OpenSnapshotAsync(store, TestPath("folder", "one.lua"));

		Task<DocumentDirectoryRenameResult> rename = store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		Assert.AreEqual(DocumentReleaseOutcome.OperationInProgress, store.Release(ReleaseOf(inside)).Outcome);

		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));

		DocumentDirectoryRenameResult renamed = await rename;

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual(DocumentReleaseOutcome.Released, store.Release(ReleaseOf(renamed.Snapshots[0])).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Release_WhileTheOpenOfThePathIsLoading_ReportsDocumentNotFoundAndTheOpenCompletes()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Release(ReleaseOf(first));

		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;

		Task<DocumentOpenResult> reopen = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		await fileSystem.Reads.WhenReachedAsync(2);

		// The path is not tracked while its load is in flight, so the release of the earlier instance finds nothing to stop tracking.
		Assert.AreEqual(DocumentReleaseOutcome.DocumentNotFound, store.Release(ReleaseOf(first)).Outcome);

		pendingRead.SetResult(FileReadResult.FromContent("late", s_defaultFormat, first.OnDiskStamp));

		DocumentOpenResult reopened = await reopen;

		Assert.AreEqual(DocumentOpenOutcome.Opened, reopened.Outcome);
		Assert.AreEqual("late", reopened.Snapshot!.Content);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
	}

	[TestMethod]
	public async Task GetSnapshots_ReturnsEveryTrackedDocumentInIdOrderWhateverItsDirectory()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await OpenSnapshotAsync(store, TestPath("b", "two.lua"));
		await OpenSnapshotAsync(store, TestPath("a", "one.lua"));

		DocumentSnapshot released = await OpenSnapshotAsync(store, TestPath("c", "three.lua"));

		store.Release(ReleaseOf(released));

		Assert.AreSequenceEqual(
			[TestPath("a", "one.lua"), TestPath("b", "two.lua")],
			store.GetSnapshots().Select(snapshot => snapshot.DocumentUri.LocalPath)
		);
	}
}
