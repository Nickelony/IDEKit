using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_OpenDuringMove_WaitsForCompletionAndReadsTheVacatedSourcePath()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot tracked = (await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentFolderRenameResult> rename = store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		// An open for a path inside the moving directory publishes no load while the rename holds its
		// reservation: the open runs synchronously up to the wait, so the read count is unchanged.
		Task<DocumentOpenResult> lateOpen = store.OpenAsync(TestPath("folder", "late.lua"), s_openOptions, TestContext.CancellationToken);
		Assert.AreEqual(1, fileSystem.ReadCount);

		// The directory moved away with the file, so the resumed open reads the vacated source path as
		// missing and creates a new document there, while the tracked document is rebased.
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));
		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));

		DocumentFolderRenameResult result = await rename;
		DocumentOpenResult newcomer = await lateOpen;

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, result.Outcome);
		Assert.HasCount(1, result.Snapshots);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("moved", "tracked.lua")), out DocumentSnapshot? rebased));
		Assert.AreEqual(tracked.DocumentKey, rebased!.DocumentKey);
		Assert.AreEqual(DocumentOpenOutcome.Opened, newcomer.Outcome);
		Assert.AreEqual(TestPath("folder", "late.lua"), newcomer.Snapshot!.DocumentUri.LocalPath);
		Assert.AreEqual(FileStamp.Missing, newcomer.Snapshot.OnDiskStamp);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_CanceledWhileDraining_ReportsCanceledWithCurrentSnapshots()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot tracked = (await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold a subtree load open so the rename parks in its drain phase.
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;
		Task<DocumentOpenResult> lateOpen = store.OpenAsync(TestPath("folder", "late.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(2);

		using var cancellation = new CancellationTokenSource();

		Task<DocumentFolderRenameResult> rename = store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			cancellation.Token
		);

		cancellation.Cancel();

		DocumentFolderRenameResult result = await rename;

		// Cancellation before the capture phase reports the currently tracked descendants, and the
		// directory reservation is released so the pending load can complete.
		Assert.AreEqual(DocumentFolderRenameOutcome.Canceled, result.Outcome);
		Assert.HasCount(1, result.Snapshots);
		Assert.AreEqual(tracked.DocumentKey, result.Snapshots[0].DocumentKey);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);

		pendingRead.SetResult(fileSystem.CreateReadResult());

		Assert.AreEqual(DocumentOpenOutcome.Opened, (await lateOpen).Outcome);
		Assert.IsTrue(store.TryGetSnapshot(tracked.DocumentUri, out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_InFlightSubtreeOpen_DrainsBeforeTheMove()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken);

		// The second load is held open so the rename starts while the subtree open is in flight.
		var lateStamp = new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "late");
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;
		Task<DocumentOpenResult> lateOpen = store.OpenAsync(TestPath("folder", "late.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(2);

		// The in-flight load is drained before the physical move, so the directory move has not started
		// while the read is pending.
		Task<DocumentFolderRenameResult> rename = store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);

		// The drained document lands under the source path first and is then rebased with its siblings;
		// its stamp is queued so the pre-move validation observes the state the open captured.
		fileSystem.CapturedStamps.Enqueue(lateStamp);
		pendingRead.SetResult(FileReadResult.FromContent("late-content", s_defaultFormat, lateStamp));

		DocumentFolderRenameResult result = await rename;
		DocumentOpenResult newcomer = await lateOpen;

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(1, fileSystem.MoveDirectoryCount);
		Assert.HasCount(2, result.Snapshots);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("moved", "tracked.lua")), out _));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("moved", "late.lua")), out DocumentSnapshot? rebased));
		Assert.AreEqual(newcomer.Snapshot!.DocumentKey, rebased!.DocumentKey);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_FileRenameIntoTheMovingFolder_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot inside = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot outside = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentFolderRenameResult> renameDirectory = store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		// A destination inside the moving subtree is busy for the whole directory operation: the file
		// rename must not land a file in a directory that is about to be vacated.
		DocumentRenameResult rename = await store.RenameAsync(
			new DocumentRenameRequest(
				new(outside.DocumentKey, outside.DocumentUri, outside.Version),
				outside.OnDiskStamp,
				TestPath("folder", "script.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.DestinationBusy, rename.Outcome);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(outside.DocumentUri, out _));
		Assert.IsTrue(store.TryGetSnapshot(inside.DocumentUri, out _));

		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));
		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, (await renameDirectory).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_SaveAsIntoTheMovingFolder_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;
		await using var store = new DocumentStore(fileSystem);
		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);
		DocumentSnapshot outside = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentFolderRenameResult> renameDirectory = store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		DocumentSaveAsResult saveAs = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(outside.DocumentKey, outside.DocumentUri, outside.Version),
				outside.OnDiskStamp,
				TestPath("folder", "copy.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationBusy, saveAs.Outcome);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(store.TryGetSnapshot(outside.DocumentUri, out _));

		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));
		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, (await renameDirectory).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_DestinationInsideAnInFlightFolderDelete_ReportsDestinationBusyAndReservesNothing()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;

		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);
		await store.OpenAsync(TestPath("other", "two.lua"), s_openOptions, TestContext.CancellationToken);

		Task<DocumentFolderDeleteResult> delete = store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		// The delete collected its subtree before this rename started, so a rename whose destination lies
		// inside that subtree would reserve paths the delete never sees and then run against the same
		// directory. It reports busy and touches nothing.
		DocumentFolderRenameResult busy = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("other"), TestPath("folder", "moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationBusy, busy.Outcome);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("other", "two.lua")), out _));

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, (await delete).Outcome);

		// The rejected rename left no destination reservation behind, so the same rename succeeds once the
		// delete has finished.
		DocumentFolderRenameResult retry = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("other"), TestPath("folder", "moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, retry.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("folder", "moved", "two.lua")), out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_DestinationInsideAnInFlightFolderRename_ReportsDestinationBusyAndReservesNothing()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;

		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);
		await store.OpenAsync(TestPath("other", "two.lua"), s_openOptions, TestContext.CancellationToken);

		Task<DocumentFolderRenameResult> first = store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		DocumentFolderRenameResult busy = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("other"), TestPath("folder", "inner")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationBusy, busy.Outcome);
		Assert.AreEqual(1, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("other", "two.lua")), out _));

		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));
		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, (await first).Outcome);

		// The source path is free again after the first rename, and the rejected one reserved nothing.
		fileSystem.PendingMoveDirectory = null;

		DocumentFolderRenameResult retry = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("other"), TestPath("folder", "inner")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, retry.Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_SourceWithNoTrackedDocumentsIntoAnInFlightFolder_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		Task<DocumentFolderDeleteResult> delete = store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		// No tracked document moves, so only the destination directory itself can show the overlap.
		DocumentFolderRenameResult busy = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("untracked"), TestPath("folder", "inner")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationBusy, busy.Outcome);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, (await delete).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_RebasedPathInsideADeeperInFlightFolderDelete_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		await store.OpenAsync(TestPath("other", "sub", "two.lua"), s_openOptions, TestContext.CancellationToken);

		// The delete tracks no document, and the destination directory lies outside its subtree, so
		// only the rebased path of the moving document shows that the rename lands inside it.
		Task<DocumentFolderDeleteResult> delete = store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder", "sub")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		DocumentFolderRenameResult busy = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("other"), TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.DestinationBusy, busy.Outcome);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("other", "sub", "two.lua")), out _));

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, (await delete).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameFolder_DestinationInsideItsOwnSource_IsNotReportedBusyByItsOwnReservation()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { MoveDirectoryResult = new(FileMoveOutcome.MoveFailed) };
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		// The rename's own reservation covers the destination, and the file system, not the busy check,
		// rejects a move into the directory being moved.
		DocumentFolderRenameResult result = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(TestPath("folder"), TestPath("folder", "inner")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual(1, fileSystem.MoveDirectoryCount);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteFolder_OpenDuringDelete_WaitsForCompletionAndReadsTheDeletedPath()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		Task<DocumentFolderDeleteResult> delete = store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		// An open for a path inside the directory publishes no load while the delete holds its
		// reservation: the open runs synchronously up to the wait, so the read count is unchanged.
		Task<DocumentOpenResult> lateOpen = store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken);
		Assert.AreEqual(1, fileSystem.ReadCount);

		// The deleted path holds no file, so the resumed open creates a new document for it.
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));
		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentFolderDeleteResult result = await delete;
		DocumentOpenResult newcomer = await lateOpen;

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, result.Outcome);
		Assert.HasCount(1, result.Snapshots);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("folder", "one.lua")), out _));
		Assert.AreEqual(DocumentOpenOutcome.Opened, newcomer.Outcome);
		Assert.AreEqual(FileStamp.Missing, newcomer.Snapshot!.OnDiskStamp);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("folder", "two.lua")), out DocumentSnapshot? created));
		Assert.AreEqual(newcomer.Snapshot.DocumentKey, created!.DocumentKey);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteFolder_InFlightSubtreeOpen_DrainsBeforeTheDelete()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		// The second load is held open so the delete starts while the subtree open is in flight.
		var lateStamp = new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "late");
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;
		Task<DocumentOpenResult> lateOpen = store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(2);

		// The in-flight load is drained before the physical delete, so the directory delete has not
		// started while the read is pending.
		Task<DocumentFolderDeleteResult> delete = store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(0, fileSystem.DirectoryDeletes.Count);

		// The drained document lands under the directory first and is then removed from tracking with
		// its siblings; the stamps are queued in capture order (one.lua, then two.lua) so the
		// pre-delete validation observes the captured state.
		fileSystem.CapturedStamps.Enqueue(fileSystem.CreateReadResult().OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(lateStamp);

		pendingRead.SetResult(FileReadResult.FromContent("late-content", s_defaultFormat, lateStamp));

		DocumentFolderDeleteResult result = await delete;
		DocumentOpenResult newcomer = await lateOpen;

		Assert.AreEqual(DocumentFolderDeleteOutcome.Deleted, result.Outcome);
		Assert.HasCount(2, result.Snapshots);
		Assert.AreEqual(DocumentOpenOutcome.Opened, newcomer.Outcome);
		Assert.IsEmpty(store.GetSnapshotsUnderFolder(TestPath("folder")));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteFolder_ThrowingPostGateSetup_ReportsFailureWithoutLeakingGatesOrReservations()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot tracked = (await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The post-gate setup publishes the descendant delete reservations after every gate is acquired;
		// make it throw so the driver's gate-release path runs with ownership still held by the operation.
		store.TestHooks.FolderOperationPostGateSetup = () => throw new InvalidOperationException("setup failed");

		DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		// The failure maps to the operation's fault outcome, and neither the acquired gates nor the
		// published delete reservations may stay behind: a gated delete on the tracked descendant must complete
		// instead of reporting OperationInProgress for the life of the store.
		Assert.AreEqual(DocumentFolderDeleteOutcome.DeleteFailed, result.Outcome);

		store.TestHooks.FolderOperationPostGateSetup = null;

		DocumentDeleteResult delete = await store.DeleteAsync(
			new DocumentDeleteRequest(new(tracked.DocumentKey, tracked.DocumentUri, tracked.Version), tracked.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, delete.Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteFolder_DisposedBeforeTheLifetimeLink_ReportsCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		try
		{
			await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken);

			// Disposal completes synchronously - nothing is in flight - in the window between the
			// directory operation publishing its reservation and linking to the lifetime token, so the
			// lifetime the link would read is already disposed.
			store.TestHooks.FolderOperationBeforeLifetimeLink = () => store.DisposeAsync().AsTask().GetAwaiter().GetResult();

			DocumentFolderDeleteResult result = await store.DeleteFolderAsync(
				new DocumentFolderDeleteRequest(TestPath("folder")),
				TestContext.CancellationToken
			);

			// The disposed lifetime maps to the documented cancellation outcome instead of the
			// fault an ObjectDisposedException from the link would produce.
			Assert.AreEqual(DocumentFolderDeleteOutcome.Canceled, result.Outcome);
		}
		finally
		{
			await store.DisposeAsync();
		}
	}
}
