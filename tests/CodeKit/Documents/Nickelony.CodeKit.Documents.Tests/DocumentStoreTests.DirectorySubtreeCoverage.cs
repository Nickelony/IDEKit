using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	// A document tracked at exactly the source directory id is part of the directory subtree, so a
	// rename rebases it onto the destination directory id rather than leaving a stale entry behind at
	// the vacated path.
	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameDirectory_DocumentAtTheExactDirectoryPath_IsRebasedWithTheSubtree()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot atDirectory = (await store.OpenAsync(TestPath("folder"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot descendant = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.HasCount(2, result.Snapshots);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("folder")), out _));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("moved")), out DocumentSnapshot? rebasedAtDirectory));
		Assert.AreEqual(atDirectory.DocumentKey, rebasedAtDirectory!.DocumentKey);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("moved", "one.lua")), out DocumentSnapshot? rebasedDescendant));
		Assert.AreEqual(descendant.DocumentKey, rebasedDescendant!.DocumentKey);
	}

	// A document tracked at exactly the source directory id is removed together with its descendants
	// when the directory is deleted, instead of being left tracked against a path that is gone.
	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteDirectory_DocumentAtTheExactDirectoryPath_IsRemovedWithTheSubtree()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder"), s_openOptions, TestContext.CancellationToken);
		await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken);

		DocumentDirectoryDeleteResult result = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.HasCount(2, result.Snapshots);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("folder")), out _));
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("folder", "one.lua")), out _));
	}

	// An open whose path is exactly the source directory id is parked behind the in-flight rename like
	// an open of a descendant. It publishes no load while the reservation is held and, once the
	// directory has moved away, creates a new document at the vacated source path instead of racing
	// against the move.
	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameDirectory_OpenOfTheExactDirectoryPathDuringMove_WaitsForCompletion()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;
		await using var store = new DocumentStore(fileSystem);
		await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken);

		Task<DocumentDirectoryRenameResult> rename = store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		// The open for the exact directory path publishes no load while the rename holds its
		// reservation: the open runs synchronously up to the wait, so the read count is unchanged.
		Task<DocumentOpenResult> lateOpen = store.OpenAsync(TestPath("folder"), s_openOptions, TestContext.CancellationToken);
		Assert.AreEqual(1, fileSystem.ReadCount);

		// The directory moved away from the source path, so the resumed open reads that path as missing
		// and creates a new document there.
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));
		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));

		DocumentDirectoryRenameResult result = await rename;
		DocumentOpenResult newcomer = await lateOpen;

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.Opened, newcomer.Outcome);
		Assert.AreEqual(TestPath("folder"), newcomer.Snapshot!.DocumentUri.LocalPath);
		Assert.AreEqual(FileStamp.Missing, newcomer.Snapshot.OnDiskStamp);
	}
}
