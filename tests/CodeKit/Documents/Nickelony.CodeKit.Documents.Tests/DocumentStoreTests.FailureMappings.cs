using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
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
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(observedStamp, result.ObservedOnDiskStamp);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		// The failed move must release its destination reservation so the path can be opened later.
		Assert.AreEqual(
			DocumentOpenOutcome.Opened,
			(await store.OpenAsync(TestPath("renamed.lua"), s_openOptions, TestContext.CancellationToken)).Outcome
		);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_GateContention_ReportsOperationInProgressAndReleasesAcquiredGates()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "a.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot second = (await store.OpenAsync(TestPath("folder", "b.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold the later document's gate with an in-flight save so the directory rename acquires the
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

		DocumentFolderRenameResult rename = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.OperationInProgress, rename.Outcome);

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, (await save).Outcome);

		// The failed rename must release the gates it acquired; otherwise, the earlier document would
		// keep reporting OperationInProgress for later disk operations.
		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentUri, first.Version), "after failed rename", first.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.Outcome);
	}

	[TestMethod]
	public async Task DeleteFolder_StampMismatch_ReportsExternalFileConflictAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		FileStamp changedStamp = new(Exists: true, Length: 42, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "changed");

		fileSystem.CapturedStamps.Enqueue(changedStamp);

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ExternalFileConflict, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.DirectoryDeletes.Count);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
	}

	[TestMethod]
	public async Task DeleteFolder_PreCanceledToken_ReportsCanceledWithoutDeleting()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(new DocumentFolderDeleteRequest(TestPath("folder")), cancellation.Token);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Canceled, result.Outcome);
		Assert.AreEqual(0, fileSystem.DirectoryDeletes.Count);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Rename_GateContention_ReportsOperationInProgressWithoutMoving()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold the document's disk gate with an in-flight save so the file rename cannot begin.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "edited", initial.FileFormat)
		);

		Task<DocumentSaveResult> save = store.SaveAsync(
			new DocumentSaveRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentRenameResult rename = await store.RenameAsync(
			new DocumentRenameRequest(
				new(edited.Snapshot.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp,
				TestPath("renamed.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.OperationInProgress, rename.Outcome);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, (await save).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task SaveAs_GateContention_ReportsOperationInProgressWithoutWriting()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = TestPath("folder", "destination.lua");

		// Hold the document's disk gate with an in-flight save so the save-as cannot begin.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "edited", initial.FileFormat)
		);

		Task<DocumentSaveResult> save = store.SaveAsync(
			new DocumentSaveRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentSaveAsResult saveAs = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(edited.Snapshot.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp,
				destinationPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.OperationInProgress, saveAs.Outcome);

		// Only the in-flight save wrote; the save-as did not start.
		Assert.AreEqual(1, fileSystem.ReplaceCount);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(destinationPath), out _));

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, (await save).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Delete_GateContention_ReportsOperationInProgressWithoutDeleting()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold the document's disk gate with an in-flight save so the delete cannot begin.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "edited", initial.FileFormat)
		);

		Task<DocumentSaveResult> save = store.SaveAsync(
			new DocumentSaveRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentDeleteResult delete = await store.DeleteAsync(
			new DocumentDeleteRequest(
				new(edited.Snapshot.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.OperationInProgress, delete.Outcome);
		Assert.AreEqual(0, fileSystem.Deletes.Count);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, (await save).Outcome);
	}

	[TestMethod]
	public async Task RenameFolder_PermissionFailureWhileCapturingDescendantStamps_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new UnauthorizedAccessException("The file could not be read.")));

		// The pre-move descendant capture is a read the store performs itself: a permission failure
		// there reports AccessDenied like the other read paths instead of the generic move failure.
		DocumentFolderRenameResult result = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Save_ThrownPermissionFailure_ReportsAccessDeniedAndKeepsTheLogicalText()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat) { WriteException = new UnauthorizedAccessException("The file is read-only.") };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentSaveResult result = await store.SaveAsync(CreateSaveRequest(RequireSnapshot(changed)), TestContext.CancellationToken);

		Assert.AreEqual(DocumentSaveOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(result.Failure.Exception);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task SaveAs_ThrownPermissionFailure_ReportsAccessDeniedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = Path.Combine(Path.GetDirectoryName(initial.DocumentUri.LocalPath)!, "destination.lua");

		fileSystem.PendingReplacement = Task.FromException<FileWriteResult>(new UnauthorizedAccessException("The destination is read-only."));
		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_ThrownPermissionFailure_ReportsAccessDeniedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat) { ThrowOnMove = true, ThrownException = new UnauthorizedAccessException("Denied.") };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(
				new(initial.DocumentKey, initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				TestPath("folder", "renamed.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Delete_ThrownPermissionFailure_ReportsAccessDeniedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ThrowOnDelete = true, ThrownException = new UnauthorizedAccessException("Denied.") };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult result = await store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out _));
	}

	[TestMethod]
	public async Task DeleteFolder_PermissionFailureWhileCapturingDescendantStamps_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new UnauthorizedAccessException("The file could not be read.")));

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.DirectoryDeletes.Count);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
	}
}
