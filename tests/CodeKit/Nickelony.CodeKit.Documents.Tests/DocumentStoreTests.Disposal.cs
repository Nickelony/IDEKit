using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileCommitWaitsForReplacement_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat))
			.Snapshot!;

		Task<DocumentCommitResult> commit = store.CommitAsync(
			new DocumentCommitRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp),
			CancellationToken.None
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		// Disposal cancels the in-flight commit through the lifetime token, because the call's own token never cancels,
		// and waits for the registered operation before it disposes the per-document disk gates.
		ValueTask disposal = store.DisposeAsync();
		DocumentCommitResult result = await commit.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Canceled, result.Outcome);
		Assert.IsTrue(result.Snapshot!.IsDirty);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileCleanReloadReads_CompletesWithCanceledWhenTheReadIgnoresTheToken()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		DocumentSnapshot clean = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The read ignores the cancellation token, so disposal cannot end it through the lifetime token; the
		// clean reload must still report Canceled instead of adopting the content after the store was disposed.
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingReadIgnoringCancellation = pendingRead.Task;

		Task<DocumentReloadResult> reload = store.ReloadAsync(
			new DocumentReloadRequest(new(clean.DocumentKey, clean.DocumentUri, clean.Version)),
			TestContext.CancellationToken
		);

		await fileSystem.Reads.WhenReachedAsync(2);

		ValueTask disposal = store.DisposeAsync();

		pendingRead.SetResult(
			FileReadResult.FromContent(
				"external",
				s_defaultFormat,
				new FileStamp(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "external")
			)
		);

		DocumentReloadResult result = await reload;

		Assert.AreEqual(DocumentReloadOutcome.Canceled, result.Outcome);
		Assert.AreEqual("content", result.Snapshot!.Content);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileSaveAsWaitsForReplacement_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = TestPath("folder", "destination.lua");

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		Task<DocumentSaveAsResult> saveAs = store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			CancellationToken.None
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		// Disposal cancels the in-flight save-as through the lifetime token, because the call's own token never cancels,
		// and waits for the registered operation before it disposes the per-document disk gates.
		ValueTask disposal = store.DisposeAsync();
		DocumentSaveAsResult result = await saveAs.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentSaveAsOutcome.Canceled, result.Outcome);
		Assert.AreEqual(initial.DocumentUri, result.Snapshot!.DocumentUri);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileOpenWaitsForPendingRead_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;
		var store = new DocumentStore(fileSystem);

		Task<DocumentOpenResult> open = store.OpenAsync(TestPath("script.lua"), s_openOptions, CancellationToken.None);
		await fileSystem.Reads.WhenReachedAsync(1);

		// Disposal cancels the in-flight load through the lifetime token, because the call's own token never cancels,
		// and waits for the open reservation before it disposes the per-document gates.
		ValueTask disposal = store.DisposeAsync();
		DocumentOpenResult result = await open.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.Snapshot);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileAnOpenReadIgnoresTheToken_WaitsForTheOpenBeforeItCompletes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReadIgnoringCancellation = pendingRead.Task;
		var store = new DocumentStore(fileSystem);

		Task<DocumentOpenResult> open = store.OpenAsync(TestPath("script.lua"), s_openOptions, CancellationToken.None);
		await fileSystem.Reads.WhenReachedAsync(1);

		Task disposal = store.DisposeAsync().AsTask();

		// Disposal captured the open's reservation in the same critical section that stopped the store, and the read never observes the
		// lifetime token, so disposal stays pending until the open resolves.
		Assert.IsFalse(disposal.IsCompleted);

		pendingRead.SetResult(fileSystem.CreateReadResult());

		DocumentOpenResult result = await open;

		Assert.AreEqual(DocumentOpenOutcome.Canceled, result.Outcome);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileDeleteWaitsForPendingDelete_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		var store = new DocumentStore(fileSystem);
		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			CancellationToken.None
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		// Disposal cancels the in-flight delete through the lifetime token, because the call's own token never cancels,
		// and waits for the registered operation before it disposes the per-document gates.
		ValueTask disposal = store.DisposeAsync();
		DocumentDeleteResult result = await delete.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentDeleteOutcome.Canceled, result.Outcome);
		Assert.AreEqual(snapshot.DocumentUri, result.Snapshot!.DocumentUri);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_CancelsTheLifetimeTokenOutsideTheStateLock()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMoveDirectory = pendingMove.Task;
		var store = new DocumentStore(fileSystem);
		await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken);

		bool lockHeldDuringCancellation = true;

		fileSystem.MoveDirectoryCancellationObserver = token =>
			token.Register(() => lockHeldDuringCancellation = store.IsStateLockHeldByCurrentThread, useSynchronizationContext: false);

		Task<DocumentDirectoryRenameResult> rename = store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		await fileSystem.MoveDirectories.WhenReachedAsync(1);

		// Disposal cancels the lifetime token while the directory move is in flight. A host cancellation
		// callback runs inline on the canceling thread, so it must not find the state lock held: a
		// callback that needs a store operation would otherwise deadlock against the disposal thread.
		ValueTask disposal = store.DisposeAsync();

		Assert.IsFalse(lockHeldDuringCancellation);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, (await rename).Outcome);
		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_FromAFileSystemCallbackOfARegisteredOperation_ThrowsAndTheOperationCompletes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken);

		InvalidOperationException? thrown = null;

		// Disposal waits for the directory rename, which waits for this callback, so the call could never complete.
		fileSystem.MoveDirectoryCancellationObserver = _ => thrown = Assert.ThrowsExactly<InvalidOperationException>(() => store.DisposeAsync());

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		// The refused call began no disposal: the rename completed against a live store, which disposes normally afterwards.
		Assert.IsNotNull(thrown);
		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("moved", "tracked.lua")), out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_FromTheFileSystemReadOfAnOpen_ThrowsAndTheOpenCompletes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		InvalidOperationException? thrown = null;

		// Disposal waits for the open, which waits for this read, so the call could never complete.
		fileSystem.ReadObserver = () => thrown = Assert.ThrowsExactly<InvalidOperationException>(() => store.DisposeAsync());

		DocumentOpenResult result = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		// The refused call began no disposal: the open completed against a live store, which disposes normally afterwards.
		Assert.IsNotNull(thrown);
		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("script.lua")), out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_AfterAnOpenCompleted_StillDisposes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		DocumentOpenResult result = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);

		// The open ended with its mark, so a disposal from the caller's flow afterwards is neither refused nor left waiting.
		await store.DisposeAsync();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			store.OpenAsync(TestPath("other.lua"), s_openOptions, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WithNothingInFlight_CompletesBeforeItReturns()
	{
		var store = new DocumentStore(new FakeFileSystem("content", s_defaultFormat));

		await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		ValueTask disposal = store.DisposeAsync();

		// Disposal waits for the cancellation of the lifetime, which it performs itself, and for nothing else.
		Assert.IsTrue(disposal.IsCompletedSuccessfully);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WithOnlyADirtyReloadInFlight_CancelsTheTokenOfItsStampCapture()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat))
			.Snapshot!;

		// The capture ends only through its token, so the reload finishes, and disposal with it, only if disposal cancels the lifetime.
		var neverCompletes = new TaskCompletionSource<FileStamp>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingCapturedStampObservingCancellation = neverCompletes.Task;

		Task<DocumentReloadResult> reload = store.ReloadAsync(
			new DocumentReloadRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version)),
			CancellationToken.None
		);

		await fileSystem.Captures.WhenReachedAsync(1);

		await store.DisposeAsync();

		DocumentReloadResult result = await reload.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Canceled, result.Outcome);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileCleanReloadWaitsForPendingRead_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;

		// A clean reload holds the document's disk gate and is registered as an active operation.
		Task<DocumentReloadResult> reload = store.ReloadAsync(
			new DocumentReloadRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version)),
			CancellationToken.None
		);

		await fileSystem.Reads.WhenReachedAsync(2);

		// Disposal cancels the in-flight read through the lifetime token, because the call's own token never cancels,
		// and waits for the registered operation before it disposes the per-document disk gates.
		ValueTask disposal = store.DisposeAsync();
		DocumentReloadResult result = await reload.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Canceled, result.Outcome);
		Assert.AreEqual(snapshot.DocumentUri, result.Snapshot!.DocumentUri);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileRenameWaitsForPendingMove_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMove = pendingMove.Task;
		var store = new DocumentStore(fileSystem);
		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A rename holds the document's disk gate as a registered operation and reserves its destination.
		Task<DocumentRenameResult> rename = store.RenameAsync(
			new DocumentRenameRequest(
				new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version),
				snapshot.OnDiskStamp,
				TestPath("renamed.lua")
			),

			CancellationToken.None
		);

		await fileSystem.Moves.WhenReachedAsync(1);

		// Disposal cancels the in-flight move through the lifetime token, because the call's own token never cancels,
		// and waits for the registered operation and its destination reservation.
		ValueTask disposal = store.DisposeAsync();
		DocumentRenameResult result = await rename.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentRenameOutcome.Canceled, result.Outcome);
		Assert.AreEqual(snapshot.DocumentUri, result.Snapshot!.DocumentUri);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileDirectoryDeleteWaitsForPendingDelete_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDirectoryDelete = pendingDelete.Task;
		var store = new DocumentStore(fileSystem);
		await store.OpenAsync(TestPath("folder", "tracked.lua"), s_openOptions, TestContext.CancellationToken);

		// A directory delete registers itself as an active operation like a document delete.
		Task<DocumentDirectoryDeleteResult> delete = store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("folder")),
			CancellationToken.None
		);

		await fileSystem.DirectoryDeletes.WhenReachedAsync(1);

		// Disposal cancels the in-flight recursive delete through the lifetime token, because the call's own token never cancels,
		// and waits for the registered operation.
		ValueTask disposal = store.DisposeAsync();
		DocumentDirectoryDeleteResult result = await delete.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileConflictResolutionWaitsForPendingRead_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;

		// Adopting the disk content holds the document's disk gate as a registered operation.
		Task<DocumentConflictResolutionResult> resolution = store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version),
				snapshot.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			CancellationToken.None
		);

		await fileSystem.Reads.WhenReachedAsync(2);

		// Disposal cancels the in-flight read through the lifetime token, because the call's own token never cancels,
		// and waits for the registered operation.
		ValueTask disposal = store.DisposeAsync();
		DocumentConflictResolutionResult result = await resolution.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentConflictResolutionOutcome.Canceled, result.Outcome);
		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileConflictResolutionUseLogicalWaitsForReplacement_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "logical", snapshot.FileFormat))
			.Snapshot!;

		// Resolving with the logical content runs the force-write through the commit path, which is
		// registered as an active operation like any other write.
		Task<DocumentConflictResolutionResult> resolution = store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version),
				snapshot.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			CancellationToken.None
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		ValueTask disposal = store.DisposeAsync();
		DocumentConflictResolutionResult result = await resolution.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentConflictResolutionOutcome.Canceled, result.Outcome);
		Assert.IsTrue(result.Snapshot!.IsDirty);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileOpenWaitsForAnInFlightDelete_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		var store = new DocumentStore(fileSystem);
		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			CancellationToken.None
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		// The delete reserves the document before its file-system call, so an open of the same path
		// must wait for the delete to finish rather than reload a path that is about to vanish.
		Task<DocumentOpenResult> open = store.OpenAsync(snapshot.DocumentUri.LocalPath!, s_openOptions, CancellationToken.None);

		// Disposal cancels the lifetime token while the open waits for the delete; the open was in flight,
		// so it reports Canceled like the delete instead of throwing. Neither call's own token ever cancels.
		ValueTask disposal = store.DisposeAsync();
		DocumentOpenResult result = await open.WaitAsync(TestContext.CancellationToken);
		DocumentDeleteResult deleteResult = await delete.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreEqual(DocumentDeleteOutcome.Canceled, deleteResult.Outcome);

		await disposal;
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_WhileAnOpenFollowerWaitsForTheOwner_CompletesWithCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;
		var store = new DocumentStore(fileSystem);
		string filePath = TestPath("script.lua");

		// The first caller owns the load; the second joins the owner's reservation and waits for its
		// result instead of loading the same file twice.
		Task<DocumentOpenResult> owner = store.OpenAsync(filePath, s_openOptions, CancellationToken.None);
		await fileSystem.Reads.WhenReachedAsync(1);

		Task<DocumentOpenResult> follower = store.OpenAsync(filePath, s_openOptions, CancellationToken.None);

		// Disposal cancels the owner's read through the lifetime token, because no call's own token ever cancels. The follower is
		// in flight but untracked, so observing the disposal when it re-evaluates the path reports Canceled like the
		// owner instead of surfacing ObjectDisposedException mid-call.
		ValueTask disposal = store.DisposeAsync();
		DocumentOpenResult followerResult = await follower.WaitAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Canceled, followerResult.Outcome);
		Assert.IsNull(followerResult.Snapshot);

		await disposal;
		Assert.AreEqual(DocumentOpenOutcome.Canceled, (await owner.WaitAsync(TestContext.CancellationToken)).Outcome);
	}
}
