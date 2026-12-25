using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Delete_BlocksLogicalReplacementUntilDeletionCompletes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		DocumentMutationResult replacement = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "later", initial.FileFormat)
		);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, replacement.Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Delete_ForwardsTheExpectedStampToTheFileSystem()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		// The caller's stamp is the delete precondition; the file system must receive exactly that
		// value so a file that changed since the snapshot is never deleted silently.
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.Outcome);
		Assert.AreEqual(snapshot.OnDiskStamp, fileSystem.LastDeleteExpectedStamp);
	}

	[TestMethod]
	public async Task Delete_PathOccupiedByADirectory_ReportsIsDirectoryAndKeepsTracking()
	{
		using var temp = new TemporaryFolder();
		var fileSystem = new LocalDocumentFileSystem();
		await using var store = new DocumentStore(fileSystem);

		string documentPath = Path.Combine(temp.Path, "notes.txt");
		DocumentSnapshot opened = (await store.OpenAsync(documentPath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The tracked path is a not-yet-written document and a directory now occupies it. The delete
		// must report the path-kind failure instead of untracking the document as if it were deleted.
		Directory.CreateDirectory(documentPath);

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(opened.DocumentKey, opened.DocumentUri, opened.Version), opened.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.IsDirectory, result.Failure?.Code);
		Assert.IsTrue(Directory.Exists(documentPath));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(documentPath), out _));
	}

	[TestMethod]
	public async Task DeleteFolder_WithoutTrackedDescendants_StillDeletesTheFolder()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("empty")),
			TestContext.CancellationToken
		);

		// A folder without tracked documents is still a recursive file-system delete; only the
		// tracking cleanup has nothing to do.
		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.AreEqual(TestPath("empty"), fileSystem.LastDirectoryDeletePath);
	}

	[TestMethod]
	public async Task GetSnapshotsUnderFolder_TrailingSeparator_ReturnsTheSameSnapshots()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		IReadOnlyList<DocumentSnapshot> plain = store.GetSnapshotsUnderFolder(TestPath("folder"));
		IReadOnlyList<DocumentSnapshot> trailing = store.GetSnapshotsUnderFolder(TestPath("folder") + Path.DirectorySeparatorChar);

		// A trailing separator normalizes to the same directory identity, so both spellings list the
		// same tracked descendants.
		Assert.HasCount(1, plain);
		Assert.HasCount(1, trailing);
		Assert.AreEqual(plain[0].DocumentUri, trailing[0].DocumentUri);
	}

	[TestMethod]
	public async Task DeleteAndFolderDelete_Failures_MapToOutcomes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot file = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.DeleteOutcome = FileDeleteOutcome.DeleteFailed;

		DocumentDeleteResult delete = await store.DeleteAsync(
			new DocumentDeleteRequest(new(file.DocumentKey, file.DocumentUri, file.Version), file.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, delete.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(file.DocumentUri, out _));

		fileSystem.DeleteOutcome = FileDeleteOutcome.Deleted;
		fileSystem.DirectoryDeleteOutcome = FileDeleteOutcome.DeleteFailed;

		DocumentSnapshot directoryFile = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentFolderDeleteResult directoryDelete = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.DeleteFailed, directoryDelete.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(directoryFile.DocumentUri, out _));
	}

	[TestMethod]
	public async Task DeleteFolder_PassesNormalizedFolderIdToTheFileSystem()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder", ".")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, result.Outcome);
		Assert.AreEqual(TestPath("folder"), fileSystem.LastDirectoryDeletePath);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteFolder_GateContention_LeavesEarlierDocumentsReplaceable()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "a.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot second = (await store.OpenAsync(TestPath("folder", "b.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold the later document's gate with an in-flight save so the directory delete acquires the
		// earlier document's gate and then fails on the later one.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(second.DocumentKey, second.DocumentUri, second.Version), "edited", second.FileFormat)
		);

		Task<DocumentSaveResult> save = store.SaveAsync(
			new DocumentSaveRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentFolderDeleteResult delete = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.OperationInProgress, delete.Outcome);

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, (await save).Outcome);

		// The failed delete must not leave the earlier document's delete reservation behind; otherwise, it
		// rejects every later Replace with OperationInProgress.
		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentUri, first.Version), "after failed delete", first.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteFolder_ContentionWithAFileDelete_DoesNotCompleteTheFileDeleteReservation()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot descendant = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A file delete holds the descendant's gate and reserves the document.
		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(descendant.DocumentKey, descendant.DocumentUri, descendant.Version), descendant.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		// The directory delete collects the same descendant, fails to acquire its gate, and must not
		// complete the file delete's reservation.
		DocumentFolderDeleteResult directoryDelete = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.OperationInProgress, directoryDelete.Outcome);

		// The descendant still reports the in-flight file delete instead of accepting the edit.
		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(
				new(descendant.DocumentKey, descendant.DocumentUri, descendant.Version),
				"during the file delete",
				descendant.FileFormat
			)
		);

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, replaced.Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		await delete;
	}

	[TestMethod]
	public async Task GetSnapshotsUnderFolder_DoesNotMatchSiblingWithSharedPrefix()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("a", "one.lua"), s_openOptions, TestContext.CancellationToken);
		await store.OpenAsync(TestPath("ab", "two.lua"), s_openOptions, TestContext.CancellationToken);

		IReadOnlyList<DocumentSnapshot> underA = store.GetSnapshotsUnderFolder(TestPath("a"));

		Assert.HasCount(1, underA);
		Assert.AreEqual(Path.GetFullPath(TestPath("a", "one.lua")), underA[0].DocumentUri.LocalPath);
	}

	[TestMethod]
	public async Task GetSnapshotsUnderFolder_IncludesADocumentTrackedAtTheFolderId()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot atDirectory = (await store.OpenAsync(TestPath("folder"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot descendant = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		IReadOnlyList<DocumentSnapshot> snapshots = store.GetSnapshotsUnderFolder(TestPath("folder"));

		// A document tracked at the exact directory id is included, matching the subtree operations that
		// reach it too.
		Assert.HasCount(2, snapshots);
		Assert.AreEqual(atDirectory.DocumentUri, snapshots[0].DocumentUri, "The directory id sorts before its descendant.");
		Assert.AreEqual(descendant.DocumentUri, snapshots[1].DocumentUri);
	}

	[TestMethod]
	public async Task DeleteFolder_AllTrackedDescendants_AreRemovedFromTracking()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot second = (await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Every tracked descendant is part of the recursive delete because it applies to the whole
		// directory on disk.
		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, result.Outcome);
		Assert.HasCount(2, result.Snapshots);
		Assert.IsFalse(store.TryGetSnapshot(first.DocumentUri, out _));
		Assert.IsFalse(store.TryGetSnapshot(second.DocumentUri, out _));
		Assert.IsEmpty(store.GetSnapshotsUnderFolder(TestPath("folder")));
	}

	[TestMethod]
	public async Task Delete_CanceledFileSystemDelete_ReportsCanceledAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { DeleteOutcome = FileDeleteOutcome.Canceled };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Delete_ThrowingFileSystem_ReportsDeleteFailedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.DeleteFailed, result.Failure?.Code);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Delete_PreCanceledDelete_ReportsCanceledAndKeepsTracking()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			cancellation.Token
		);

		Assert.AreEqual(DocumentDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out _));
	}

	[TestMethod]
	public async Task DeleteFolder_CanceledFileSystemDelete_ReportsCanceledAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { DirectoryDeleteOutcome = FileDeleteOutcome.Canceled };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out _));
	}

	[TestMethod]
	public async Task DeleteFolder_ThrowingFileSystem_ReportsDeleteFailedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDirectoryDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.DeleteFailed, result.Failure?.Code);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Delete_FailedDelete_ReleasesTheDeleteReservationSoTheDocumentIsEditableAgain()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult deleted = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		// The failed delete completed its reservation: a replacement is accepted again instead of reporting an operation in progress.
		DocumentMutationResult replacement = store.Replace(
			new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "later", snapshot.FileFormat)
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, deleted.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replacement.Outcome);
	}

	[TestMethod]
	public async Task DeleteFolder_InFlight_BlocksLogicalReplacementOfEveryDescendantUntilItCompletes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot second = (await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentFolderDeleteResult> delete = store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		DocumentMutationResult firstReplacement = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentUri, first.Version), "later", first.FileFormat)
		);

		DocumentMutationResult secondReplacement = store.Replace(
			new DocumentReplaceRequest(new(second.DocumentKey, second.DocumentUri, second.Version), "later", second.FileFormat)
		);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentFolderDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, firstReplacement.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, secondReplacement.Outcome);
		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, deleted.Outcome);
	}

	[TestMethod]
	public async Task DeleteFolder_FailedDelete_ReleasesTheDeleteReservationsSoTheDescendantsAreEditableAgain()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDirectoryDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot second = (await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentFolderDeleteResult deleted = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		DocumentMutationResult firstReplacement = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentUri, first.Version), "later", first.FileFormat)
		);

		DocumentMutationResult secondReplacement = store.Replace(
			new DocumentReplaceRequest(new(second.DocumentKey, second.DocumentUri, second.Version), "later", second.FileFormat)
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.DeleteFailed, deleted.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Changed, firstReplacement.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Changed, secondReplacement.Outcome);
	}

	[TestMethod]
	public async Task DeleteFolder_WithADocumentThatTheRequestDoesNotExpect_IsRefusedAndDeletesNothing()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot second = (await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentFolderDeleteResult unexpected = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")) { ExpectedDocuments = [first.Identity] },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.StaleVersion, unexpected.Outcome);
		Assert.HasCount(2, unexpected.Snapshots);

		DocumentSnapshot edited = store.Replace(new DocumentReplaceRequest(second.Identity, "newer", second.FileFormat)).Snapshot!;

		DocumentFolderDeleteResult stale = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")) { ExpectedDocuments = [first.Identity, second.Identity] },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.StaleVersion, stale.Outcome);
		Assert.HasCount(2, store.GetSnapshots());

		DocumentFolderDeleteResult expected = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")) { ExpectedDocuments = [first.Identity, edited.Identity] },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, expected.Outcome);
		Assert.IsEmpty(store.GetSnapshots());
	}

	[TestMethod]
	public async Task DeleteFolder_WhosePreconditionDeclines_DeletesNothingAndRunsOnceItHolds()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		_ = await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		DocumentFolderDeleteResult declined = await DeleteAsync(isUnchanged: false);

		Assert.AreEqual(DocumentFolderDeleteOutcome.ExternalFileConflict, declined.Outcome);
		Assert.IsNotNull(declined.Failure);
		Assert.IsNull(fileSystem.LastDirectoryDeletePath);
		Assert.HasCount(1, store.GetSnapshots());

		DocumentFolderDeleteResult deleted = await DeleteAsync(isUnchanged: true);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, deleted.Outcome);
		Assert.IsEmpty(store.GetSnapshots());

		Task<DocumentFolderDeleteResult> DeleteAsync(bool isUnchanged) =>
			store.DeleteFolderAsync(
				new DocumentFolderDeleteRequest(TestPath("folder")) { CheckPreconditionAsync = _ => Task.FromResult(isUnchanged) },
				TestContext.CancellationToken
			);
	}
}
