using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Rename_MoveFailures_MapToRenameOutcomesAndKeepTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("folder", "file.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		string destinationPath = TestPath("folder", "renamed.lua");

		fileSystem.MoveResult = new FileMoveResult(FileMoveOutcome.DestinationExists);

		DocumentRenameResult exists = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.DestinationExists, exists.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		fileSystem.MoveResult = new FileMoveResult(FileMoveOutcome.MoveFailed);

		DocumentRenameResult failed = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.MoveFailed, failed.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		fileSystem.MoveResult = new FileMoveResult(FileMoveOutcome.MoveStateUnknown);

		DocumentRenameResult unknown = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.MoveStateUnknown, unknown.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		fileSystem.MoveResult = new FileMoveResult(FileMoveOutcome.Canceled);

		DocumentRenameResult canceled = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Canceled, canceled.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task RenameDirectory_MoveFailures_MapToOutcomesAndKeepTracking()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		foreach (
			(FileMoveOutcome moveOutcome, DocumentDirectoryRenameOutcome expectedOutcome) in new[]
			{
				(FileMoveOutcome.DestinationExists, DocumentDirectoryRenameOutcome.DestinationExists),
				(FileMoveOutcome.MoveFailed, DocumentDirectoryRenameOutcome.MoveFailed),
				(FileMoveOutcome.MoveStateUnknown, DocumentDirectoryRenameOutcome.MoveStateUnknown),
				(FileMoveOutcome.Canceled, DocumentDirectoryRenameOutcome.Canceled),
			}
		)
		{
			fileSystem.MoveDirectoryResult = new FileMoveResult(moveOutcome);

			DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
				new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
				TestContext.CancellationToken
			);

			Assert.AreEqual(expectedOutcome, result.Outcome);
			Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
			Assert.IsEmpty(store.GetSnapshotsUnderDirectory(TestPath("moved")));
		}
	}

	[TestMethod]
	public async Task RenameDirectory_TrackedDestinationCollision_ReportsDestinationInUse()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot source = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot collision = (await store.OpenAsync(TestPath("moved", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The rebased destination "moved/one.lua" is already tracked by an unrelated document, so the
		// directory rename must fail without touching that document or the source descendants.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationInUse, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(source.DocumentUri, out _));
		Assert.IsTrue(store.TryGetSnapshot(collision.DocumentUri, out _));
		Assert.HasCount(1, store.GetSnapshotsUnderDirectory(TestPath("moved")));
	}

	[TestMethod]
	public async Task RenameDirectory_TrackedDocumentAtTheDestinationDirectory_ReportsDestinationInUse()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot source = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot occupant = (await store.OpenAsync(TestPath("moved"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The destination directory path itself is a tracked document, so the move would turn that path
		// into a directory while the tracked file identity still points at it. No rebased descendant
		// targets that exact path, so the collision is only visible when the destination is scoped as a
		// subtree; the rename is rejected without touching the file system.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationInUse, result.Outcome);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(source.DocumentUri, out _));
		Assert.IsTrue(store.TryGetSnapshot(occupant.DocumentUri, out _));
	}

	[TestMethod]
	public async Task RenameDirectory_TrackedDocumentBelowTheDestinationSubtree_ReportsDestinationInUse()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot source = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot deeper = (
			await store.OpenAsync(TestPath("moved", "nested", "other.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		// A tracked document anywhere inside the destination subtree collides with the incoming subtree
		// even though the rebase never targets its exact path: the store already tracks a location inside
		// the destination, so the move cannot prove the destination empty and is rejected before any gate.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationInUse, result.Outcome);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(source.DocumentUri, out _));
		Assert.IsTrue(store.TryGetSnapshot(deeper.DocumentUri, out _));
	}

	[TestMethod]
	public async Task RenameDirectory_ReservedDestination_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot source = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot mover = (await store.OpenAsync(TestPath("other.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Hold an in-flight Save As that has reserved "moved/one.lua"; the directory rename must see
		// the reservation as DestinationBusy because its rebased descendant targets the same destination.
		fileSystem.CapturedStamps.Enqueue(mover.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		Task<DocumentSaveAsResult> saveAs = store.SaveAsAsync(
			new DocumentSaveAsRequest(new(mover.DocumentKey, mover.DocumentUri, mover.Version), mover.OnDiskStamp, TestPath("moved", "one.lua")),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationBusy, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(source.DocumentUri, out _));

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "saved")
			)
		);

		DocumentSaveAsResult saved = await saveAs;

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("moved", "one.lua")), out _));
	}

	[TestMethod]
	public async Task Rename_DestinationWithInFlightOpen_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;

		// The open holds a reservation for the destination path while it loads.
		Task<DocumentOpenResult> open = store.OpenAsync(TestPath("destination.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(2);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(
				new(initial.DocumentKey, initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				TestPath("destination.lua")
			),

			TestContext.CancellationToken
		);

		// The destination checks include the in-flight open reservation, so the file is never moved and
		// the tracked instance is never dropped by a colliding identity update.
		Assert.AreEqual(DocumentRenameOutcome.DestinationBusy, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out DocumentSnapshot? retained));
		Assert.AreEqual(initial.DocumentKey, retained!.DocumentKey);

		pendingRead.SetResult(fileSystem.CreateReadResult());
		DocumentOpenResult opened = await open;
		Assert.AreEqual(DocumentOpenOutcome.Opened, opened.Outcome);
	}

	[TestMethod]
	public async Task RenameDirectory_RebasesAllTrackedDescendantsAnd_PreservesKeys()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot second = (await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.HasCount(2, result.Snapshots);
		Assert.AreEqual(first.DocumentKey, result.Snapshots[0].DocumentKey);
		Assert.AreEqual(second.DocumentKey, result.Snapshots[1].DocumentKey);
		Assert.AreEqual(Path.GetFullPath(TestPath("moved", "one.lua")), result.Snapshots[0].DocumentUri.LocalPath);
		Assert.AreEqual(Path.GetFullPath(TestPath("moved", "two.lua")), result.Snapshots[1].DocumentUri.LocalPath);
		Assert.IsFalse(store.TryGetSnapshot(first.DocumentUri, out _));
		Assert.IsFalse(store.TryGetSnapshot(second.DocumentUri, out _));
		Assert.HasCount(2, store.GetSnapshotsUnderDirectory(TestPath("moved")));
	}

	[TestMethod]
	public async Task RenameDirectory_ExactSameSpelling_ReportsNoChange()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A destination that normalizes to the source directory is a no-op: the directory already is
		// where the caller wants it, so the result mirrors the file rename NoChange outcome instead of
		// reporting InvalidPath.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("folder")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.NoChange, result.Outcome);
		Assert.HasCount(1, result.Snapshots);
		Assert.AreEqual(first.DocumentKey, result.Snapshots[0].DocumentKey);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
	}

	[TestMethod]
	public async Task RenameDirectory_EquivalentSpelling_ReportsNoChangeWithoutReachingTheFileSystem()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A trailing separator or a "." segment normalizes to the same directory identity, so the
		// request is the same no-op as an exactly repeated spelling.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("folder", ".")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.NoChange, result.Outcome);
		Assert.HasCount(1, result.Snapshots);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);

		DocumentDirectoryRenameResult trailingSeparator = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("folder") + Path.DirectorySeparatorChar),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.NoChange, trailingSeparator.Outcome);
		Assert.HasCount(1, trailingSeparator.Snapshots);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
	}

	[TestMethod]
	public async Task RenameDirectory_PassesNormalizedDirectoryIdsToTheFileSystem()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The caller brings an absolute spelling with a redundant segment; the file system must receive
		// the normalized ids so a case-sensitive file system is not at the mercy of that spelling.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder", "."), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(TestPath("folder"), fileSystem.LastMoveDirectorySource);
		Assert.AreEqual(TestPath("moved"), fileSystem.LastMoveDirectoryDestination);
	}

	[TestMethod]
	public async Task Rename_EquivalentSpelling_ReturnsNoChangeWithoutMoving()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("folder", "file.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		string destinationPath = TestPath("folder", ".", "file.lua");

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.NoChange, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.Moves.Count);
	}

	[TestMethod]
	public async Task Rename_ForwardsTheExpectedSourceStampToTheFileSystem()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		// The caller's stamp is the move precondition; the file system must receive exactly that value
		// so a source file that changed since the snapshot is never moved silently.
		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(initial.OnDiskStamp, fileSystem.LastMoveExpectedStamp);
	}

	[TestMethod]
	public async Task Rename_ConcurrentReplacement_StaysAppliedAfterTheMove()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingMove = new TaskCompletionSource<FileMoveResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingMove = pendingMove.Task;
		await using var store = new DocumentStore(fileSystem);
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentRenameResult> rename = store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		await fileSystem.Moves.WhenReachedAsync(1);

		// A logical replacement does not take the disk gate, so it interleaves with the in-flight move
		// by design; the renamed document must keep the edit.
		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "edited", initial.FileFormat)
		);

		pendingMove.SetResult(new FileMoveResult(FileMoveOutcome.Moved));

		DocumentRenameResult result = await rename;

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);
		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual("edited", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task RenameDirectory_WithoutTrackedDescendants_StillMovesTheDirectory()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("empty"), TestPath("moved")),
			TestContext.CancellationToken
		);

		// A folder without tracked documents is still a file-system rename; only the identity rebase has
		// nothing to do.
		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.AreEqual(1, fileSystem.MoveDirectoryCount);
	}

	[TestMethod]
	public async Task RenameDirectory_StampMismatch_ReportsExternalFileConflict()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.CapturedStamps.Enqueue(
			new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "changed")
		);

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.ExternalFileConflict, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
	}

	[TestMethod]
	public async Task Rename_BlankDestination_ReportsInvalidPath()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, "   "),
			TestContext.CancellationToken
		);

		// The destination is validated before the operation gate, so the document keeps its identity.
		Assert.AreEqual(DocumentRenameOutcome.InvalidPath, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task RenameDirectory_BlankDestination_ReportsInvalidPath()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), "   "),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.InvalidPath, result.Outcome);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task RenameAndSaveAs_PreserveDocumentKeyAndRetargetPath()
	{
		using var temp = new TemporaryDirectory();

		string directory = temp.Path;
		string sourcePath = Path.Combine(directory, "source.lua");
		string renamedPath = Path.Combine(directory, "renamed.lua");
		string savedAsPath = Path.Combine(directory, "saved-as.lua");

		File.WriteAllText(sourcePath, "content");
		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		DocumentSnapshot initial = (await store.OpenAsync(sourcePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, renamedPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(sourcePath), out _));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(renamedPath), out DocumentSnapshot? renamedSnapshot));
		Assert.AreEqual(initial.DocumentKey, renamedSnapshot!.DocumentKey);

		DocumentSaveAsResult savedAs = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(renamedSnapshot.DocumentKey, renamedSnapshot.DocumentUri, renamedSnapshot.Version),
				renamedSnapshot.OnDiskStamp,
				savedAsPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, savedAs.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(renamedPath), out _));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(savedAsPath), out DocumentSnapshot? savedAsSnapshot));
		Assert.AreEqual(initial.DocumentKey, savedAsSnapshot!.DocumentKey);

		// Save As follows the commit-path convention: the persisted version identifies the
		// captured content that was written while the retargeted snapshot version is incremented.
		Assert.AreEqual(renamedSnapshot.Version + 1, savedAsSnapshot.Version);
		Assert.AreEqual(renamedSnapshot.Version, savedAsSnapshot.PersistedVersion);
		Assert.IsFalse(savedAsSnapshot.IsDirty);

		DocumentDeleteResult deleted = await store.DeleteAsync(
			new DocumentDeleteRequest(
				new(savedAsSnapshot.DocumentKey, savedAsSnapshot.DocumentUri, savedAsSnapshot.Version),
				savedAsSnapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(savedAsPath), out _));
		Assert.IsFalse(File.Exists(savedAsPath));
	}

	[TestMethod]
	public async Task Rename_CaseOnly_PreservesDocumentKeyAndUpdatesDisplayPath()
	{
		using var temp = new TemporaryDirectory();

		string directory = temp.Path;
		string sourcePath = Path.Combine(directory, "Script.lua");
		string destinationPath = Path.Combine(directory, "script.lua");

		File.WriteAllText(sourcePath, "content");
		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		DocumentSnapshot initial = (await store.OpenAsync(sourcePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(initial.DocumentKey, result.Snapshot!.DocumentKey);
		Assert.AreEqual(destinationPath, result.Snapshot.DisplayPath);

		string[] files = Directory.GetFiles(directory);

		Assert.HasCount(1, files);
		Assert.AreEqual("script.lua", Path.GetFileName(files[0]));
	}

	[TestMethod]
	public async Task RenameDirectory_EquivalentSpellingWithFullPaths_ReportsNoChange()
	{
		using var temp = new TemporaryDirectory();

		string directory = temp.Path;
		string sourcePath = Path.Combine(directory, "folder");

		Directory.CreateDirectory(sourcePath);
		string filePath = Path.Combine(sourcePath, "one.lua");
		File.WriteAllText(filePath, "content");
		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		DocumentSnapshot initial = (await store.OpenAsync(filePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A "." segment normalizes to the same directory identity, so the request is a no-op that
		// never reaches the file system.
		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(sourcePath, Path.Combine(sourcePath, ".")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.NoChange, result.Outcome);
		Assert.HasCount(1, result.Snapshots);
		Assert.IsTrue(Directory.Exists(sourcePath));
		Assert.IsTrue(File.Exists(filePath));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(filePath), out DocumentSnapshot? retained));
		Assert.AreEqual(initial.DocumentUri, retained!.DocumentUri);
	}

	[TestMethod]
	public async Task Rename_TrackedDestinationCollision_ReportsDestinationInUse()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot source = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot collision = (await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The destination is tracked by an unrelated document instance, so the rename is rejected
		// before the file system is asked to move anything.
		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(source.DocumentKey, source.DocumentUri, source.Version), source.OnDiskStamp, TestPath("folder", "two.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.DestinationInUse, result.Outcome);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(source.DocumentUri, out _));
		Assert.IsTrue(store.TryGetSnapshot(collision.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_PreCanceledMove_ReportsCanceledAndKeepsTracking()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(
				new(initial.DocumentKey, initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				TestPath("folder", "renamed.lua")
			),

			cancellation.Token
		);

		Assert.AreEqual(DocumentRenameOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_ThrowingFileSystem_ReportsMoveFailedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat) { ThrowOnMove = true };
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
		Assert.AreEqual(DocumentOperationFailureCodes.MoveFailed, result.Failure?.Code);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task RenameDirectory_PreCanceledMove_ReportsCanceledAndKeepsTracking()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			cancellation.Token
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
		Assert.IsEmpty(store.GetSnapshotsUnderDirectory(TestPath("moved")));
	}

	[TestMethod]
	public async Task RenameDirectory_ThrowingFileSystem_ReportsMoveFailedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat) { ThrowOnMoveDirectory = true };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.MoveFailed, result.Failure?.Code);
		Assert.IsTrue(store.TryGetSnapshot(first.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_MissingSource_RetargetsTheIdentityWithoutMoving()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));

		DocumentSnapshot unsaved = (await store.OpenAsync(TestPath("unsaved.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A rename whose expected source stamp is missing has no bytes to move: the document identity
		// is retargeted, the destination keeps the missing stamp, and no file-system move runs.
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(unsaved.DocumentKey, unsaved.DocumentUri, unsaved.Version), unsaved.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsFalse(store.TryGetSnapshot(unsaved.DocumentUri, out _));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("renamed.lua")), out DocumentSnapshot? retargeted));
		Assert.AreEqual(unsaved.DocumentKey, retargeted!.DocumentKey);
		Assert.AreEqual(FileStamp.Missing, retargeted.OnDiskStamp);
		Assert.AreEqual(unsaved.Version + 1, retargeted.Version);
	}

	[TestMethod]
	public async Task Rename_TrailingSeparatorDestination_MovesToTheNormalizedPath()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(
				new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version),
				snapshot.OnDiskStamp,
				TestPath("renamed.lua") + Path.DirectorySeparatorChar
			),

			TestContext.CancellationToken
		);

		// The destination is normalized for identity and for the file-system move, so the caller's
		// trailing separator cannot reach the move as a directory-shaped path.
		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(TestPath("renamed.lua"), fileSystem.LastMoveDestination);
	}

	[TestMethod]
	public async Task Rename_MissingSourceThatAppeared_ReportsExternalFileConflict()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));
		DocumentSnapshot unsaved = (await store.OpenAsync(TestPath("unsaved.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The source is re-checked before the retarget: a file that appeared since the caller's
		// snapshot means the rename has real bytes to move.
		var appearedStamp = new FileStamp(Exists: true, Length: 5, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "appeared");
		fileSystem.CapturedStamps.Enqueue(appearedStamp);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(unsaved.DocumentKey, unsaved.DocumentUri, unsaved.Version), unsaved.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(appearedStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(unsaved.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_MissingSourceToOccupiedDestination_ReportsDestinationExists()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));
		DocumentSnapshot unsaved = (await store.OpenAsync(TestPath("unsaved.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The destination must be as free as a file-system move would require it to be: an existing
		// file is a collision rather than a retarget onto an occupied path.
		var occupiedStamp = new FileStamp(Exists: true, Length: 2, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "occupied");

		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);
		fileSystem.CapturedStamps.Enqueue(occupiedStamp);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(unsaved.DocumentKey, unsaved.DocumentUri, unsaved.Version), unsaved.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.DestinationExists, result.Outcome);
		Assert.AreEqual(occupiedStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(unsaved.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_MissingSourceReplacedByDirectory_ReportsExternalFileConflict()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));
		DocumentSnapshot unsaved = (await store.OpenAsync(TestPath("unsaved.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A directory now occupies the source path: it is not the missing file the retarget expects, so
		// the rename reports a conflict instead of retargeting the document onto the destination.
		fileSystem.CapturedStamps.Enqueue(FileStamp.Directory);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(unsaved.DocumentKey, unsaved.DocumentUri, unsaved.Version), unsaved.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(FileStamp.Directory, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(unsaved.DocumentUri, out _));
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("renamed.lua")), out _));
	}

	[TestMethod]
	public async Task Rename_MissingSourceToDirectoryDestination_ReportsDestinationExists()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));

		DocumentSnapshot unsaved = (await store.OpenAsync(TestPath("unsaved.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A directory occupying the destination is not a free path: the retarget is rejected like any
		// other occupation rather than moving the document identity onto a directory.
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Directory);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(unsaved.DocumentKey, unsaved.DocumentUri, unsaved.Version), unsaved.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.DestinationExists, result.Outcome);
		Assert.AreEqual(FileStamp.Directory, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(unsaved.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Rename_MissingSourceRetargetedDocument_SavesAtTheNewPath()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));

		DocumentSnapshot unsaved = (await store.OpenAsync(TestPath("unsaved.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSnapshot retargeted = (
			await store.RenameAsync(
				new DocumentRenameRequest(
					new(unsaved.DocumentKey, unsaved.DocumentUri, unsaved.Version),
					unsaved.OnDiskStamp,
					TestPath("renamed.lua")
				),

				TestContext.CancellationToken
			)
		).Snapshot!;

		// The retargeted document composes with the save flow: a commit against the missing stamp
		// creates the file at the new path like any other not-yet-written document.
		DocumentCommitResult committed = await store.CommitAsync(CreateCommitRequest(retargeted), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreEqual(TestPath("renamed.lua"), committed.Snapshot!.DocumentUri.LocalPath);
		Assert.IsFalse(committed.Snapshot.IsDirty);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Rename_DestinationReservedByAnInFlightSaveAs_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot saved = (await store.OpenAsync(TestPath("one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot source = (await store.OpenAsync(TestPath("two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		string destinationPath = TestPath("shared.lua");

		// The save-as holds the destination reservation while its write is in flight.
		fileSystem.CapturedStamps.Enqueue(saved.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		Task<DocumentSaveAsResult> held = store.SaveAsAsync(
			new DocumentSaveAsRequest(new(saved.DocumentKey, saved.DocumentUri, saved.Version), saved.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		// A rename onto the same destination is rejected with the destination-reservation outcome rather
		// than colliding with the file the save-as is publishing.
		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(source.DocumentKey, source.DocumentUri, source.Version), source.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "written")
			)
		);

		Assert.AreEqual(DocumentRenameOutcome.DestinationBusy, result.Outcome);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.IsTrue(store.TryGetSnapshot(source.DocumentUri, out _));
		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, (await held).Outcome);
	}

	[TestMethod]
	public async Task Rename_CaseOnlyRenameWithARollbackFailure_ReportsMoveStateUnknownAndKeepsTracking()
	{
		using var temp = new TemporaryDirectory();
		string sourcePath = Path.Combine(temp.Path, "Script.lua");
		File.WriteAllText(sourcePath, "content");

		// The real local file system runs the case-only move through its intermediate path; the
		// substituted move fails the move to the destination and the rollback, so the file is left at
		// the intermediate path and the store must report the state it cannot establish. The comparison
		// policy is supplied for both the file system and the store so the rename is case-only on every
		// platform.
		var options = new DocumentStoreOptions { DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive } };
		var moveFailure = new IOException("The move to the destination failed.");
		var rollbackFailure = new IOException("The rollback failed.");

		int moveCount = 0;

		var fileSystem = new LocalDocumentFileSystem(
			options.DocumentIdentity.FileDefault,

			new FileSystemPrimitives(
				Atomic: new AtomicFilePrimitives
				{
					ReplaceFile = static (_, _) => throw new InvalidOperationException("A rename never replaces a file."),

					MoveFile = (source, destination) =>
					{
						if (moveCount++ == 0)
						{
							File.Move(source, destination, overwrite: false);
							return;
						}

						throw moveCount == 2 ? moveFailure : rollbackFailure;
					},

					DeleteFile = File.Delete,
				},

				MoveDirectory: static (_, _) => throw new InvalidOperationException("A file rename never moves a directory.")
			)
		);

		await using var store = new DocumentStore(fileSystem, options);

		DocumentSnapshot opened = (await store.OpenAsync(sourcePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(
				new(opened.DocumentKey, opened.DocumentUri, opened.Version),
				opened.OnDiskStamp,
				Path.Combine(temp.Path, "script.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.MoveStateUnknown, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.MoveStateUnknown, result.Failure?.Code);

		// The store keeps tracking the source identity with its unchanged stamp, because the file may
		// still be the document's file.
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(sourcePath), out DocumentSnapshot? tracked));
		Assert.AreEqual(opened.DocumentUri, tracked!.DocumentUri);
		Assert.AreEqual(opened.OnDiskStamp, tracked.OnDiskStamp);
	}

	[TestMethod]
	public async Task Rename_FileSystemThatDoesNotReportAStamp_RefreshesTheMovedStamp()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("folder", "file.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		string destinationPath = TestPath("folder", "renamed.lua");

		// The file system moves the file but reports no resulting stamp, which a cross-volume move leaves
		// with a new last-write time; the store must re-capture the destination stamp instead of installing
		// the pre-move stamp, which the next write would report as a spurious conflict.
		fileSystem.MoveResult = new FileMoveResult(FileMoveOutcome.Moved);
		FileStamp movedStamp = initial.OnDiskStamp with { LastWriteTimeUtc = initial.OnDiskStamp.LastWriteTimeUtc!.Value.AddMinutes(5) };
		fileSystem.CapturedStamps.Enqueue(movedStamp);

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(movedStamp, result.Snapshot!.OnDiskStamp, "The resulting destination stamp is installed, not the pre-move stamp.");
	}

	[TestMethod]
	public async Task RenameDirectory_FileSystemThatDoesNotReportAStamp_RefreshesDescendantStamps()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The directory move reports no resulting stamp per file, so the store re-captures each
		// descendant's destination stamp for the rebase. The pre-gate re-captures the source stamp first
		// (it must still match the tracked stamp), then the rebase captures the destination stamp.
		fileSystem.MoveDirectoryResult = new FileMoveResult(FileMoveOutcome.Moved);
		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		FileStamp movedStamp = initial.OnDiskStamp with { LastWriteTimeUtc = initial.OnDiskStamp.LastWriteTimeUtc!.Value.AddMinutes(5) };
		fileSystem.CapturedStamps.Enqueue(movedStamp);

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("folder"), TestPath("moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		DocumentSnapshot rebased = result.Snapshots.Single();
		Assert.AreEqual(movedStamp, rebased.OnDiskStamp, "The descendant's resulting stamp is installed, not the pre-move stamp.");
	}
}
