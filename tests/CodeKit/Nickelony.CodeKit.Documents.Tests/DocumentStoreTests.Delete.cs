using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents;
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
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		DocumentMutationResult replacement = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), "later", initial.FileFormat)
		);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, replacement.Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(initial.DocumentId, out _));
	}

	[TestMethod]
	public async Task Delete_ForwardsTheExpectedStampToTheFileSystem()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), snapshot.OnDiskStamp),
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
		using var temp = new TemporaryDirectory();
		var fileSystem = new LocalDocumentFileSystem();
		await using var store = new DocumentStore(fileSystem);

		string documentPath = Path.Combine(temp.Path, "notes.txt");
		DocumentSnapshot opened = (await store.OpenAsync(documentPath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The tracked path is a not-yet-written document and a directory now occupies it. The delete
		// must report the path-kind failure instead of untracking the document as if it were deleted.
		Directory.CreateDirectory(documentPath);

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(opened.DocumentKey, opened.DocumentId, opened.Version), opened.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.IsDirectory, result.Failure?.Code);
		Assert.IsTrue(Directory.Exists(documentPath));
		Assert.IsTrue(store.TryGetSnapshot(documentPath, out _));
	}

	[TestMethod]
	public async Task DeleteDirectory_WithoutTrackedDescendants_StillDeletesTheDirectory()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("empty")),
			TestContext.CancellationToken
		);

		// A folder without tracked documents is still a recursive file-system delete; only the
		// tracking cleanup has nothing to do.
		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.AreEqual(TestPath("empty"), fileSystem.LastDirectoryDeletePath);
	}

	[TestMethod]
	public async Task GetSnapshotsUnderDirectory_TrailingSeparator_ReturnsTheSameSnapshots()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		IReadOnlyList<DocumentSnapshot> plain = store.GetSnapshotsUnderDirectory(TestPath("folder"));
		IReadOnlyList<DocumentSnapshot> trailing = store.GetSnapshotsUnderDirectory(TestPath("folder") + Path.DirectorySeparatorChar);

		// A trailing separator normalizes to the same directory identity, so both spellings list the
		// same tracked descendants.
		Assert.HasCount(1, plain);
		Assert.HasCount(1, trailing);
		Assert.AreEqual(plain[0].DocumentId, trailing[0].DocumentId);
	}

	[TestMethod]
	public async Task DeleteAndDirectoryDelete_Failures_MapToOutcomes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot file = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.DeleteOutcome = FileDeleteOutcome.DeleteFailed;

		DocumentDeleteResult delete = await store.DeleteAsync(
			new DocumentDeleteRequest(new(file.DocumentKey, file.DocumentId, file.Version), file.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, delete.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(file.DocumentId, out _));

		fileSystem.DeleteOutcome = FileDeleteOutcome.Deleted;
		fileSystem.DirectoryDeleteOutcome = FileDeleteOutcome.DeleteFailed;

		DocumentSnapshot directoryFile = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDirectoryDeleteResult directoryDelete = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.DeleteFailed, directoryDelete.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(directoryFile.DocumentId, out _));
	}

	[TestMethod]
	public async Task DeleteDirectory_PassesNormalizedDirectoryIdToTheFileSystem()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder", ".")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.AreEqual(TestPath("folder"), fileSystem.LastDirectoryDeletePath);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteDirectory_GateContention_LeavesEarlierDocumentsReplaceable()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "a.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentSnapshot second = (
			await store.OpenAsync(TestPath("folder", "b.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		// Hold the later document's gate with an in-flight commit so the directory delete acquires the
		// earlier document's gate and then fails on the later one.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(second.DocumentKey, second.DocumentId, second.Version), "edited", second.FileFormat)
		);

		Task<DocumentCommitResult> commit = store.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentDirectoryDeleteResult delete = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.OperationInProgress, delete.Outcome);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await commit).Outcome);

		// The failed delete must not leave the earlier document's delete reservation behind; otherwise, it
		// rejects every later Replace with OperationInProgress.
		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentId, first.Version), "after failed delete", first.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteDirectory_ContentionWithAFileDelete_DoesNotCompleteTheFileDeleteReservation()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot descendant = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		// A file delete holds the descendant's gate and reserves the document.
		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(descendant.DocumentKey, descendant.DocumentId, descendant.Version), descendant.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		// The directory delete collects the same descendant, fails to acquire its gate, and must not
		// complete the file delete's reservation.
		DocumentDirectoryDeleteResult directoryDelete = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.OperationInProgress, directoryDelete.Outcome);

		// The descendant still reports the in-flight file delete instead of accepting the edit.
		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(
				new(descendant.DocumentKey, descendant.DocumentId, descendant.Version),
				"during the file delete",
				descendant.FileFormat
			)
		);

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, replaced.Outcome);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		await delete;
	}

	[TestMethod]
	public async Task GetSnapshotsUnderDirectory_DoesNotMatchSiblingWithSharedPrefix()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("a", "one.lua"), s_openOptions, TestContext.CancellationToken);
		await store.OpenAsync(TestPath("ab", "two.lua"), s_openOptions, TestContext.CancellationToken);

		IReadOnlyList<DocumentSnapshot> underA = store.GetSnapshotsUnderDirectory(TestPath("a"));

		Assert.HasCount(1, underA);
		Assert.AreEqual(Path.GetFullPath(TestPath("a", "one.lua")), underA[0].DocumentId);
	}

	[TestMethod]
	public async Task GetSnapshotsUnderDirectory_IncludesADocumentTrackedAtTheDirectoryId()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot atDirectory = (await store.OpenAsync(TestPath("folder"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot descendant = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		IReadOnlyList<DocumentSnapshot> snapshots = store.GetSnapshotsUnderDirectory(TestPath("folder"));

		// A document tracked at the exact directory id is included, matching the subtree operations that
		// reach it too.
		Assert.HasCount(2, snapshots);
		Assert.AreEqual(atDirectory.DocumentId, snapshots[0].DocumentId, "The directory id sorts before its descendant.");
		Assert.AreEqual(descendant.DocumentId, snapshots[1].DocumentId);
	}

	[TestMethod]
	public async Task DeleteDirectory_AllTrackedDescendants_AreRemovedFromTracking()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentSnapshot second = (
			await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		// Every tracked descendant is part of the recursive delete because it applies to the whole
		// directory on disk.
		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.HasCount(2, result.Snapshots);
		Assert.IsFalse(store.TryGetSnapshot(first.DocumentId, out _));
		Assert.IsFalse(store.TryGetSnapshot(second.DocumentId, out _));
		Assert.IsEmpty(store.GetSnapshotsUnderDirectory(TestPath("folder")));
	}

	[TestMethod]
	public async Task Delete_CanceledFileSystemDelete_ReportsCanceledAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { DeleteOutcome = FileDeleteOutcome.Canceled };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentId, out _));
	}

	[TestMethod]
	public async Task Delete_ThrowingFileSystem_ReportsDeleteFailedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.DeleteFailed, result.Failure?.Code);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentId, out _));
	}

	[TestMethod]
	public async Task Delete_PreCanceledDelete_ReportsCanceledAndKeepsTracking()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), snapshot.OnDiskStamp),
			cancellation.Token
		);

		Assert.AreEqual(DocumentDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentId, out _));
	}

	[TestMethod]
	public async Task DeleteDirectory_CanceledFileSystemDelete_ReportsCanceledAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { DirectoryDeleteOutcome = FileDeleteOutcome.Canceled };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentId, out _));
	}

	[TestMethod]
	public async Task DeleteDirectory_ThrowingFileSystem_ReportsDeleteFailedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDirectoryDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.DeleteFailed, result.Failure?.Code);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentId, out _));
	}

	[TestMethod]
	public async Task Delete_FailedDelete_ReleasesTheDeleteReservationSoTheDocumentIsEditableAgain()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDeleteResult deleted = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		// The failed delete completed its reservation: a replacement is accepted again instead of reporting an operation in progress.
		DocumentMutationResult replacement = store.Replace(
			new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), "later", snapshot.FileFormat)
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, deleted.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replacement.Outcome);
	}

	[TestMethod]
	public async Task DeleteDirectory_InFlight_BlocksLogicalReplacementOfEveryDescendantUntilItCompletes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentSnapshot second = (
			await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		Task<DocumentDirectoryDeleteResult> delete = store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		DocumentMutationResult firstReplacement = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentId, first.Version), "later", first.FileFormat)
		);

		DocumentMutationResult secondReplacement = store.Replace(
			new DocumentReplaceRequest(new(second.DocumentKey, second.DocumentId, second.Version), "later", second.FileFormat)
		);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDirectoryDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, firstReplacement.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, secondReplacement.Outcome);
		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, deleted.Outcome);
	}

	[TestMethod]
	public async Task DeleteDirectory_FailedDelete_ReleasesTheDeleteReservationsSoTheDescendantsAreEditableAgain()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDirectoryDelete = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentSnapshot second = (
			await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentDirectoryDeleteResult deleted = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		DocumentMutationResult firstReplacement = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentId, first.Version), "later", first.FileFormat)
		);

		DocumentMutationResult secondReplacement = store.Replace(
			new DocumentReplaceRequest(new(second.DocumentKey, second.DocumentId, second.Version), "later", second.FileFormat)
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.DeleteFailed, deleted.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Changed, firstReplacement.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Changed, secondReplacement.Outcome);
	}
}
