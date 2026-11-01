using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Rename_SourceStampConflict_ReportsExternalFileConflictAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		FileStamp observedStamp = new(Exists: true, Length: 9, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "changed");

		fileSystem.MoveResult = new FileMoveResult(FileMoveOutcome.ExternalFileConflict, observedStamp);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(
				new(initial.DocumentKey, initial.DocumentId, initial.Version),
				initial.OnDiskStamp,
				TestPath("renamed.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(observedStamp, result.ObservedOnDiskStamp);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));

		// The failed move must release its destination reservation so the path can be opened later.
		Assert.AreEqual(
			DocumentOpenOutcome.Opened,
			(await store.OpenAsync(TestPath("renamed.lua"), s_openOptions, TestContext.CancellationToken)).Outcome
		);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameDirectory_GateContention_ReportsOperationInProgressAndReleasesAcquiredGates()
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

		// Hold the later document's gate with an in-flight commit so the directory rename acquires the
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

		DocumentDirectoryRenameResult rename = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.OperationInProgress, rename.Outcome);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await commit).Outcome);

		// The failed rename must release the gates it acquired; otherwise, the earlier document would
		// keep reporting OperationInProgress for later disk operations.
		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentId, first.Version), "after failed rename", first.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.Outcome);
	}

	[TestMethod]
	public async Task DeleteDirectory_StampMismatch_ReportsExternalFileConflictAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		FileStamp changedStamp = new(Exists: true, Length: 42, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "changed");

		fileSystem.CapturedStamps.Enqueue(changedStamp);

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ExternalFileConflict, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.DirectoryDeletes.Count);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentId, out _));
	}

	[TestMethod]
	public async Task DeleteDirectory_PreCanceledToken_ReportsCanceledWithoutDeleting()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			cancellation.Token
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		Assert.AreEqual(0, fileSystem.DirectoryDeletes.Count);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Rename_GateContention_ReportsOperationInProgressWithoutMoving()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold the document's disk gate with an in-flight commit so the file rename cannot begin.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), "edited", initial.FileFormat)
		);

		Task<DocumentCommitResult> commit = store.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentRenameResult rename = await store.RenameAsync(
			new DocumentRenameRequest(
				new(edited.Snapshot.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp,
				TestPath("renamed.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.OperationInProgress, rename.Outcome);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await commit).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task SaveAs_GateContention_ReportsOperationInProgressWithoutWriting()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = TestPath("folder", "destination.lua");

		// Hold the document's disk gate with an in-flight commit so the save-as cannot begin.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), "edited", initial.FileFormat)
		);

		Task<DocumentCommitResult> commit = store.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentSaveAsResult saveAs = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(edited.Snapshot.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp,
				destinationPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.OperationInProgress, saveAs.Outcome);

		// Only the in-flight commit wrote; the save-as did not start.
		Assert.AreEqual(1, fileSystem.ReplaceCount);
		Assert.IsFalse(store.TryGetSnapshot(destinationPath, out _));

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await commit).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Delete_GateContention_ReportsOperationInProgressWithoutDeleting()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold the document's disk gate with an in-flight commit so the delete cannot begin.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), "edited", initial.FileFormat)
		);

		Task<DocumentCommitResult> commit = store.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentDeleteResult delete = await store.DeleteAsync(
			new DocumentDeleteRequest(
				new(edited.Snapshot.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.OperationInProgress, delete.Outcome);
		Assert.AreEqual(0, fileSystem.Deletes.Count);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await commit).Outcome);
	}

	[TestMethod]
	public async Task RenameDirectory_PermissionFailureWhileCapturingDescendantStamps_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new UnauthorizedAccessException("The file could not be read.")));

		// The pre-move descendant capture is a read the store performs itself: a permission failure
		// there reports AccessDenied like the other read paths instead of the generic move failure.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentId, out _));
	}

	[TestMethod]
	public async Task DeleteDirectory_PermissionFailureWhileCapturingDescendantStamps_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new UnauthorizedAccessException("The file could not be read.")));

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.DirectoryDeletes.Count);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentId, out _));
	}
}
