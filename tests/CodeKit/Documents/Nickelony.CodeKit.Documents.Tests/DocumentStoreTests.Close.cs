using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	private static DocumentCloseRequest CloseOf(DocumentSnapshot snapshot) => new(snapshot.Identity);

	private async Task<DocumentSnapshot> OpenSnapshotAsync(DocumentStore store, string path) =>
		(await store.OpenAsync(path, s_openOptions, TestContext.CancellationToken)).Snapshot!;

	[TestMethod]
	public async Task Close_OfAnOpenedDocument_StopsTrackingItAndALaterOpenReadsTheFileAgain()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		DocumentCloseResult closed = store.Close(CloseOf(opened));

		Assert.AreEqual(DocumentCloseOutcome.Closed, closed.Outcome);
		Assert.AreEqual(opened.Identity, closed.RequestedIdentity);
		Assert.AreEqual(opened.DocumentKey, closed.Snapshot!.DocumentKey);
		Assert.AreEqual("disk", closed.Snapshot.Content);
		Assert.IsFalse(store.TryGetSnapshot(opened.DocumentUri, out _));
		Assert.IsEmpty(store.GetSnapshots());

		DocumentOpenResult reopened = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, reopened.Outcome);
		Assert.AreNotEqual(opened.DocumentKey, reopened.Snapshot!.DocumentKey);
		Assert.AreEqual(2, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task Close_ThenARequestWithTheClosedIdentity_ReportsDocumentNotFound()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Close(CloseOf(opened));

		DocumentMutationResult replaced = store.Replace(new DocumentReplaceRequest(opened.Identity, "late", opened.FileFormat));
		DocumentSaveResult saveResult = await store.SaveAsync(CreateSaveRequest(opened), TestContext.CancellationToken);
		DocumentCloseResult again = store.Close(CloseOf(opened));

		Assert.AreEqual(DocumentMutationOutcome.DocumentNotFound, replaced.Outcome);
		Assert.AreEqual(DocumentSaveOutcome.DocumentNotFound, saveResult.Outcome);
		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, again.Outcome);
		Assert.IsNull(again.Snapshot);
	}

	[TestMethod]
	public async Task Close_WithTheIdentityOfAnEarlierInstance_ReportsStaleInstanceAndKeepsTheNewOne()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Close(CloseOf(first));

		DocumentSnapshot second = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentCloseResult stale = store.Close(CloseOf(first));

		Assert.AreEqual(DocumentCloseOutcome.StaleInstance, stale.Outcome);
		Assert.AreEqual(second.DocumentKey, stale.Snapshot!.DocumentKey);
		Assert.IsTrue(store.TryGetSnapshot(second.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Close_OfADirtyDocumentThatDiscardsItsChanges_ClosesInOneStepAndKeepsTheSnapshotBeforeTheRemoval()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		DocumentCloseResult closed = store.Close(new DocumentCloseRequest(edited.Identity) { DiscardUnsavedChanges = true });

		Assert.AreEqual(DocumentCloseOutcome.Closed, closed.Outcome);
		Assert.AreEqual("logical", closed.Snapshot!.Content);
		Assert.IsTrue(closed.Snapshot.IsDirty);
		Assert.IsFalse(store.TryGetSnapshot(edited.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.ReplaceCount, "The close writes nothing to disk.");
	}

	[TestMethod]
	public async Task Close_OfADirtyDocumentThatDiscardsItsChanges_StillChecksTheVersionTheCallerSaw()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "first", opened.FileFormat)).Snapshot!;

		store.Replace(new DocumentReplaceRequest(edited.Identity, "second", opened.FileFormat));

		DocumentCloseResult stale = store.Close(new DocumentCloseRequest(edited.Identity) { DiscardUnsavedChanges = true });

		Assert.AreEqual(DocumentCloseOutcome.StaleVersion, stale.Outcome);
		Assert.AreEqual("second", stale.Snapshot!.Content);
		Assert.IsTrue(store.TryGetSnapshot(edited.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Close_OfADocumentThatAFileOperationHolds_ReportsOperationInProgressEvenWhenItDiscardsItsChanges()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		Task<DocumentSaveResult> save = store.SaveAsync(CreateSaveRequest(edited), TestContext.CancellationToken);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentCloseResult refused = store.Close(new DocumentCloseRequest(edited.Identity) { DiscardUnsavedChanges = true });

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, refused.Outcome);

		pendingReplacement.SetResult(new FileWriteResult(FileWriteOutcome.Replaced, edited.OnDiskStamp));
		await save;
	}

	[TestMethod]
	public async Task Close_OfADirtyDocumentWithoutTheFlag_KeepsRefusingWithUnsavedChanges()
	{
		await using var store = new DocumentStore(new FakeFileSystem("disk", s_defaultFormat));

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		Assert.IsFalse(new DocumentCloseRequest(edited.Identity).DiscardUnsavedChanges);
		Assert.AreEqual(DocumentCloseOutcome.UnsavedChanges, store.Close(new DocumentCloseRequest(edited.Identity)).Outcome);
	}

	[TestMethod]
	public async Task Close_OfADocumentWithUnsavedChanges_ReportsUnsavedChangesUntilTheSave()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		DocumentCloseResult refused = store.Close(CloseOf(edited));

		Assert.AreEqual(DocumentCloseOutcome.UnsavedChanges, refused.Outcome);
		Assert.AreEqual("logical", refused.Snapshot!.Content);
		Assert.IsTrue(refused.Snapshot.IsDirty);
		Assert.IsTrue(store.TryGetSnapshot(edited.DocumentUri, out _));

		DocumentSaveResult saveResult = await store.SaveAsync(CreateSaveRequest(edited), TestContext.CancellationToken);
		DocumentCloseResult closed = store.Close(CloseOf(saveResult.Snapshot!));

		Assert.AreEqual(DocumentSaveOutcome.Saved, saveResult.Outcome);
		Assert.AreEqual(DocumentCloseOutcome.Closed, closed.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(edited.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Close_AfterTheChangesWereDiscarded_ClosesTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;
		DocumentSnapshot discarded = store.Discard(new DocumentDiscardRequest(edited.Identity)).Snapshot!;

		DocumentCloseResult closed = store.Close(CloseOf(discarded));

		Assert.AreEqual(DocumentCloseOutcome.Closed, closed.Outcome);
		Assert.AreEqual("disk", closed.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Close_AfterAReplacementAdvancedTheVersion_ReportsStaleVersion()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat));

		DocumentCloseResult stale = store.Close(CloseOf(opened));

		Assert.AreEqual(DocumentCloseOutcome.StaleVersion, stale.Outcome);
		Assert.AreEqual("logical", stale.Snapshot!.Content);
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Close_WhileASaveIsInFlight_ReportsOperationInProgressAndKeepsTheDocument()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("script.lua"));
		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(opened.Identity, "logical", opened.FileFormat)).Snapshot!;

		Task<DocumentSaveResult> save = store.SaveAsync(CreateSaveRequest(edited), TestContext.CancellationToken);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentCloseResult held = store.Close(CloseOf(edited));

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, held.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(edited.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		DocumentSaveResult saveResult = await save;

		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(CloseOf(saveResult.Snapshot!)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Close_WhileASaveAsIsInFlight_ReportsOperationInProgressAndKeepsTheDocument()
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

		DocumentCloseResult held = store.Close(CloseOf(opened));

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
		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(CloseOf(saved.Snapshot!)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Close_WhileADeleteIsInFlight_ReportsOperationInProgressAndTheDeleteRemovesTheDocument()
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

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, store.Close(CloseOf(opened)).Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, (await delete).Outcome);
		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, store.Close(CloseOf(opened)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Close_WhileAFolderDeleteCoversTheDocument_ReportsOperationInProgressAndKeepsTheOthers()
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

		// The directory operation holds the gate of every document it covers, and a document outside it is closed as usual.
		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, store.Close(CloseOf(inside)).Outcome);
		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(CloseOf(outside)).Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, (await delete).Outcome);
		Assert.IsEmpty(store.GetSnapshots());
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Close_WhileAFolderRenameCoversTheDocument_ReportsOperationInProgress()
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

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, store.Close(CloseOf(inside)).Outcome);

		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));

		DocumentFolderRenameResult renamed = await rename;

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual(DocumentCloseOutcome.Closed, store.Close(CloseOf(renamed.Snapshots[0])).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Close_WhileTheOpenOfThePathIsLoading_ReportsDocumentNotFoundAndTheOpenCompletes()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = await OpenSnapshotAsync(store, TestPath("script.lua"));

		store.Close(CloseOf(first));

		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;

		Task<DocumentOpenResult> reopen = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		await fileSystem.Reads.WhenReachedAsync(2);

		// The path is not tracked while its load is in flight, so the close of the earlier instance finds nothing to stop tracking.
		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, store.Close(CloseOf(first)).Outcome);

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

		DocumentSnapshot closed = await OpenSnapshotAsync(store, TestPath("c", "three.lua"));

		store.Close(CloseOf(closed));

		Assert.AreSequenceEqual(
			[TestPath("a", "one.lua"), TestPath("b", "two.lua")],
			store.GetSnapshots().Select(snapshot => snapshot.DocumentUri.LocalPath)
		);
	}

	[TestMethod]
	public async Task TryGetSnapshot_OfAKey_FindsTheDocumentUnderItsNewNameAndNotOnceItIsClosed()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot other = await OpenSnapshotAsync(store, TestPath("other.lua"));
		DocumentSnapshot opened = await OpenSnapshotAsync(store, TestPath("folder", "old.lua"));

		_ = await store.RenameAsync(
			new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, TestPath("folder", "new.lua")),
			TestContext.CancellationToken
		);

		_ = await store.RenameFolderAsync(new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")), TestContext.CancellationToken);

		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentKey, out DocumentSnapshot? moved));
		Assert.AreEqual(TestPath("moved", "new.lua"), moved.DocumentUri.LocalPath);

		store.Close(CloseOf(moved));

		Assert.IsFalse(store.TryGetSnapshot(opened.DocumentKey, out _));
		Assert.IsTrue(store.TryGetSnapshot(other.DocumentKey, out _));
	}
}
