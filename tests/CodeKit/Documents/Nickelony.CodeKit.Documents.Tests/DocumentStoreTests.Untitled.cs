using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	private static readonly TextFileFormat s_crlfBomFormat = new(TextEncoding.Utf8, HasBom: true, LineTerminatorStyle.CrLf);

	private static DocumentSnapshot CreateUntitledSnapshot(DocumentStore store, string initialText = "")
	{
		DocumentOpenResult created = store.CreateUntitled(initialText, s_openOptions);

		Assert.AreEqual(DocumentOpenOutcome.Opened, created.Outcome);
		return created.Snapshot!;
	}

	private static void AssertNoFileAccess(FakeFileSystem fileSystem)
	{
		Assert.AreEqual(0, fileSystem.ReadCount);
		Assert.AreEqual(0, fileSystem.Captures.Count);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.AreEqual(0, fileSystem.Moves.Count);
		Assert.AreEqual(0, fileSystem.Deletes.Count);
	}

	[TestMethod]
	public async Task CreateUntitled_TracksACleanDocumentWithoutAFileUnderTheFirstUntitledName()
	{
		var fileSystem = new FakeFileSystem("unused", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentOpenResult created = store.CreateUntitled("print('hi')", s_openOptions);
		DocumentSnapshot snapshot = created.Snapshot!;

		Assert.AreEqual(DocumentOpenOutcome.Opened, created.Outcome);
		Assert.IsNull(created.Failure);
		Assert.AreEqual("untitled:Untitled-1", snapshot.DocumentUri.ToString());
		Assert.AreEqual("untitled", snapshot.DocumentUri.Scheme);
		Assert.IsNull(snapshot.DocumentUri.LocalPath);
		Assert.AreEqual("Untitled-1", snapshot.DisplayName);
		Assert.AreEqual("print('hi')", snapshot.Content);
		Assert.AreEqual(s_defaultFormat, snapshot.FileFormat);
		Assert.AreEqual(FileStamp.Missing, snapshot.OnDiskStamp);
		Assert.IsFalse(snapshot.ExistsOnDisk);
		Assert.IsFalse(snapshot.IsDirty);
		Assert.AreEqual(0, snapshot.Version);
		Assert.AreEqual(0, snapshot.PersistedVersion);
		Assert.AreNotEqual(Guid.Empty, snapshot.DocumentKey.Value);

		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out DocumentSnapshot? tracked));
		Assert.AreEqual(snapshot.DocumentKey, tracked.DocumentKey);
		Assert.AreEqual(snapshot.DocumentKey, Assert.ContainsSingle(store.GetSnapshots()).DocumentKey);

		AssertNoFileAccess(fileSystem);
	}

	[TestMethod]
	public async Task CreateUntitled_NumbersTheDocumentsAndTakesTheLowestNumberNoTrackedDocumentHolds()
	{
		await using var store = new DocumentStore(new FakeFileSystem("unused", s_defaultFormat));

		DocumentSnapshot first = CreateUntitledSnapshot(store);
		DocumentSnapshot second = CreateUntitledSnapshot(store);
		DocumentSnapshot third = CreateUntitledSnapshot(store);

		Assert.AreSequenceEqual(
			["untitled:Untitled-1", "untitled:Untitled-2", "untitled:Untitled-3"],
			[first.DocumentUri.ToString(), second.DocumentUri.ToString(), third.DocumentUri.ToString()]
		);

		Assert.AreEqual(DocumentReleaseOutcome.Released, store.Release(ReleaseOf(second)).Outcome);

		// The released number is free again, and the numbers the other documents hold stay taken.
		DocumentSnapshot reused = CreateUntitledSnapshot(store);
		DocumentSnapshot next = CreateUntitledSnapshot(store);

		Assert.AreEqual("untitled:Untitled-2", reused.DocumentUri.ToString());
		Assert.AreEqual("untitled:Untitled-4", next.DocumentUri.ToString());
		Assert.AreNotEqual(second.DocumentKey, reused.DocumentKey);
		Assert.HasCount(4, store.GetSnapshots());
	}

	[TestMethod]
	public async Task CreateUntitled_FromManyThreads_GivesEveryDocumentItsOwnName()
	{
		await using var store = new DocumentStore(new FakeFileSystem("unused", s_defaultFormat));

		DocumentOpenResult[] results = await Task.WhenAll(
			Enumerable.Range(0, 64).Select(_ => Task.Run(() => store.CreateUntitled("text"), TestContext.CancellationToken))
		);

		string[] expected = [.. Enumerable.Range(1, 64).Select(number => $"untitled:Untitled-{number}").Order(StringComparer.Ordinal)];
		string[] actual = [.. results.Select(result => result.Snapshot!.DocumentUri.ToString()).Order(StringComparer.Ordinal)];

		Assert.AreSequenceEqual(expected, actual);
		Assert.HasCount(64, store.GetSnapshots());
	}

	[TestMethod]
	public async Task CreateUntitled_WithoutOptions_UsesTheOpenDefaultsOfTheStore_AndOptionsReplaceThemAsAWhole()
	{
		var options = new DocumentStoreOptions { OpenDefaults = DocumentOpenOptions.Default with { NewFileFormat = s_crlfBomFormat } };
		await using var store = new DocumentStore(new FakeFileSystem("unused", s_defaultFormat), options);

		DocumentSnapshot defaulted = store.CreateUntitled().Snapshot!;
		DocumentSnapshot overridden = store.CreateUntitled("", DocumentOpenOptions.Default).Snapshot!;

		Assert.AreEqual(s_crlfBomFormat, defaulted.FileFormat);
		Assert.AreEqual("", defaulted.Content);
		Assert.AreEqual(DocumentOpenOptions.Default.NewFileFormat, overridden.FileFormat);
	}

	[TestMethod]
	public async Task CreateUntitled_NullText_ThrowsAndDisposedStoreThrows()
	{
		var store = new DocumentStore(new FakeFileSystem("unused", s_defaultFormat));

		Assert.ThrowsExactly<ArgumentNullException>(() => store.CreateUntitled(null!));

		await store.DisposeAsync();

		Assert.ThrowsExactly<ObjectDisposedException>(() => store.CreateUntitled("late"));
	}

	[TestMethod]
	public async Task CreateUntitled_AnUntitledNameAndAFileOfThatName_AreTwoDocuments()
	{
		await using var store = new DocumentStore(new FakeFileSystem("disk", s_defaultFormat));

		DocumentSnapshot file = await OpenSnapshotAsync(store, TestPath("Untitled-1"));
		DocumentSnapshot untitled = CreateUntitledSnapshot(store);

		Assert.AreNotEqual(file.DocumentKey, untitled.DocumentKey);
		Assert.AreEqual("untitled:Untitled-1", untitled.DocumentUri.ToString());
		Assert.IsNotNull(file.DocumentUri.LocalPath);
		Assert.HasCount(2, store.GetSnapshots());
	}

	[TestMethod]
	public async Task Untitled_TracksDirtyChangesAndDiscardRestoresTheInitialText()
	{
		var fileSystem = new FakeFileSystem("unused", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");

		DocumentMutationResult edited = store.Replace(new DocumentReplaceRequest(created.Identity, "changed", created.FileFormat));

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);
		Assert.IsTrue(edited.Snapshot!.IsDirty);
		Assert.AreEqual("changed", edited.Snapshot.Content);
		Assert.AreEqual("untitled:Untitled-1", edited.Snapshot.DocumentUri.ToString());

		DocumentMutationResult discarded = store.Discard(new DocumentDiscardRequest(edited.Snapshot.Identity));

		Assert.AreEqual(DocumentMutationOutcome.Changed, discarded.Outcome);
		Assert.IsFalse(discarded.Snapshot!.IsDirty);
		Assert.AreEqual("initial", discarded.Snapshot.Content);

		AssertNoFileAccess(fileSystem);
	}

	[TestMethod]
	public async Task Untitled_Release_StopsTrackingAClean_AndKeepsADirtyDocument()
	{
		await using var store = new DocumentStore(new FakeFileSystem("unused", s_defaultFormat));

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");
		DocumentMutationResult edited = store.Replace(new DocumentReplaceRequest(created.Identity, "changed", created.FileFormat));

		DocumentReleaseResult refused = store.Release(ReleaseOf(edited.Snapshot!));

		Assert.AreEqual(DocumentReleaseOutcome.UnsavedChanges, refused.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(created.DocumentUri, out _));

		DocumentMutationResult discarded = store.Discard(new DocumentDiscardRequest(edited.Snapshot!.Identity));
		DocumentReleaseResult released = store.Release(ReleaseOf(discarded.Snapshot!));

		Assert.AreEqual(DocumentReleaseOutcome.Released, released.Outcome);
		Assert.AreEqual("initial", released.Snapshot!.Content);
		Assert.IsFalse(store.TryGetSnapshot(created.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Untitled_OperationsThatNeedAFile_ReportNotOnDiskAndTouchNoFile()
	{
		var fileSystem = new FakeFileSystem("unused", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");
		DocumentMutationResult edited = store.Replace(new DocumentReplaceRequest(created.Identity, "changed", created.FileFormat));
		DocumentSnapshot dirty = edited.Snapshot!;

		DocumentCommitResult commit = await store.CommitAsync(CreateCommitRequest(dirty), TestContext.CancellationToken);
		DocumentReloadResult reload = await store.ReloadAsync(new DocumentReloadRequest(dirty.Identity), TestContext.CancellationToken);

		DocumentDeleteResult delete = await store.DeleteAsync(
			new DocumentDeleteRequest(dirty.Identity, dirty.OnDiskStamp),
			TestContext.CancellationToken
		);

		DocumentRenameResult rename = await store.RenameAsync(
			new DocumentRenameRequest(dirty.Identity, dirty.OnDiskStamp, TestPath("renamed.lua")),
			TestContext.CancellationToken
		);

		DocumentConflictResolutionResult withDisk = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(dirty.Identity, dirty.OnDiskStamp, DocumentConflictResolutionMode.ResolveWithDisk),
			TestContext.CancellationToken
		);

		DocumentConflictResolutionResult withLogical = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(dirty.Identity, dirty.OnDiskStamp, DocumentConflictResolutionMode.ResolveWithLogical),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.NotOnDisk, commit.Outcome);
		Assert.AreEqual(DocumentReloadOutcome.NotOnDisk, reload.Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.NotOnDisk, delete.Outcome);
		Assert.AreEqual(DocumentRenameOutcome.NotOnDisk, rename.Outcome);
		Assert.AreEqual(DocumentConflictResolutionOutcome.NotOnDisk, withDisk.Outcome);
		Assert.AreEqual(DocumentConflictResolutionOutcome.NotOnDisk, withLogical.Outcome);

		// Each refusal reports the document as it is, and nothing changed it.
		DocumentSnapshot[] reported =
		[
			commit.Snapshot!,
			reload.Snapshot!,
			delete.Snapshot!,
			rename.Snapshot!,
			withDisk.Snapshot!,
			withLogical.Snapshot!,
		];

		foreach (DocumentSnapshot snapshot in reported)
		{
			Assert.AreEqual(dirty.Version, snapshot.Version);
			Assert.AreEqual("untitled:Untitled-1", snapshot.DocumentUri.ToString());
			Assert.AreEqual("changed", snapshot.Content);
			Assert.IsTrue(snapshot.IsDirty);
		}

		Assert.IsTrue(store.TryGetSnapshot(created.DocumentUri, out DocumentSnapshot? tracked));
		Assert.AreEqual(dirty.Version, tracked.Version);

		AssertNoFileAccess(fileSystem);
	}

	[TestMethod]
	public async Task Untitled_AStaleRequest_ReportsTheStaleVersionBeforeNotOnDisk()
	{
		await using var store = new DocumentStore(new FakeFileSystem("unused", s_defaultFormat));

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");
		DocumentMutationResult edited = store.Replace(new DocumentReplaceRequest(created.Identity, "changed", created.FileFormat));

		DocumentCommitResult stale = await store.CommitAsync(CreateCommitRequest(created), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.StaleDocument, stale.Outcome);
		Assert.AreEqual(edited.Snapshot!.Version, stale.Snapshot!.Version);
	}

	[TestMethod]
	public async Task Untitled_DirectoryQueriesAndOperations_LeaveTheDocumentAlone()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot file = await OpenSnapshotAsync(store, TestPath("src", "a.lua"));
		DocumentSnapshot untitled = CreateUntitledSnapshot(store, "initial");

		Assert.HasCount(2, store.GetSnapshots());
		Assert.AreEqual(file.DocumentKey, Assert.ContainsSingle(store.GetSnapshotsUnderDirectory(TestPath("src"))).DocumentKey);
		Assert.AreEqual(file.DocumentKey, Assert.ContainsSingle(store.GetSnapshotsUnderDirectory(s_testRoot)).DocumentKey);

		DocumentDirectoryRenameResult renamed = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(TestPath("src"), TestPath("lib")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.Outcome);
		Assert.AreEqual(file.DocumentKey, Assert.ContainsSingle(renamed.Snapshots).DocumentKey);
		Assert.IsTrue(store.TryGetSnapshot(untitled.DocumentUri, out DocumentSnapshot? stillUntitled));
		Assert.AreEqual(untitled.Version, stillUntitled.Version);

		DocumentDirectoryDeleteResult deleted = await store.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(TestPath("lib")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, deleted.Outcome);
		Assert.AreEqual(file.DocumentKey, Assert.ContainsSingle(deleted.Snapshots).DocumentKey);
		Assert.AreEqual(untitled.DocumentKey, Assert.ContainsSingle(store.GetSnapshots()).DocumentKey);
	}

	[TestMethod]
	public async Task Untitled_SaveAs_WritesTheFileAtomically_ChangesTheUriAndKeepsTheKey()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("saved.lua");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");
		DocumentMutationResult edited = store.Replace(new DocumentReplaceRequest(created.Identity, "typed text", created.FileFormat));
		DocumentSnapshot dirty = edited.Snapshot!;

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new DocumentSaveAsRequest(dirty.Identity, dirty.OnDiskStamp, path),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome);
		Assert.AreEqual(dirty.Identity, saved.RequestedIdentity);

		DocumentSnapshot snapshot = saved.Snapshot!;

		Assert.AreEqual(created.DocumentKey, snapshot.DocumentKey);
		Assert.AreEqual("file", snapshot.DocumentUri.Scheme);
		Assert.AreEqual(path, snapshot.DocumentUri.LocalPath);
		Assert.AreEqual(path, snapshot.DisplayName);
		Assert.AreEqual("typed text", snapshot.Content);
		Assert.IsFalse(snapshot.IsDirty);
		Assert.IsTrue(snapshot.ExistsOnDisk);
		Assert.AreEqual(dirty.Version, snapshot.PersistedVersion);
		Assert.IsGreaterThan(dirty.Version, snapshot.Version);
		Assert.AreEqual("typed text", File.ReadAllText(path));
		Assert.IsEmpty(Directory.GetFiles(temp.Path).Where(file => !string.Equals(file, path, StringComparison.Ordinal)));

		Assert.IsFalse(store.TryGetSnapshot(created.DocumentUri, out _));
		Assert.IsTrue(store.TryGetSnapshot(snapshot.DocumentUri, out DocumentSnapshot? tracked));
		Assert.AreEqual(created.DocumentKey, tracked.DocumentKey);
		Assert.AreEqual(snapshot.DocumentKey, Assert.ContainsSingle(store.GetSnapshots()).DocumentKey);
	}

	[TestMethod]
	public async Task Untitled_SaveAs_ThenTheDocumentIsAFileDocument_ThatCommitsReloadsAndFreesItsUntitledNumber()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("saved.lua");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new DocumentSaveAsRequest(created.Identity, created.OnDiskStamp, path),
			TestContext.CancellationToken
		);

		DocumentSnapshot file = saved.Snapshot!;
		DocumentMutationResult edited = store.Replace(new DocumentReplaceRequest(file.Identity, "second", file.FileFormat));
		DocumentCommitResult committed = await store.CommitAsync(CreateCommitRequest(edited.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreEqual("second", File.ReadAllText(path));

		DocumentReloadResult reloaded = await store.ReloadAsync(
			new DocumentReloadRequest(committed.Snapshot!.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, reloaded.Outcome);

		DocumentSnapshot next = CreateUntitledSnapshot(store);

		Assert.AreEqual("untitled:Untitled-1", next.DocumentUri.ToString());
		Assert.AreNotEqual(created.DocumentKey, next.DocumentKey);
	}

	[TestMethod]
	public async Task Untitled_SaveAs_AFileThatExists_ReportsDestinationExistsAndKeepsTheDocumentUntitled()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("existing.lua");

		File.WriteAllText(path, "on disk");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new DocumentSaveAsRequest(created.Identity, created.OnDiskStamp, path),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationExists, saved.Outcome);
		Assert.AreEqual("untitled:Untitled-1", saved.Snapshot!.DocumentUri.ToString());
		Assert.AreEqual("on disk", File.ReadAllText(path));
		Assert.IsTrue(store.TryGetSnapshot(created.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Untitled_SaveAs_OntoThePathAnotherTrackedDocumentHolds_ReportsDestinationInUse()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot file = await OpenSnapshotAsync(store, TestPath("held.lua"));
		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new DocumentSaveAsRequest(created.Identity, created.OnDiskStamp, TestPath("held.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationInUse, saved.Outcome);
		Assert.AreEqual("untitled:Untitled-1", saved.Snapshot!.DocumentUri.ToString());
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(store.TryGetSnapshot(file.DocumentUri, out DocumentSnapshot? held));
		Assert.AreEqual(file.DocumentKey, held.DocumentKey);
	}

	[TestMethod]
	public async Task Untitled_SaveAs_WithAnExpectedStampThatExists_ReportsExternalFileConflictWithoutWriting()
	{
		var fileSystem = new FakeFileSystem("unused", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");
		FileStamp wrong = new(Exists: true, Length: 3, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: "other");

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new DocumentSaveAsRequest(created.Identity, wrong, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.ExternalFileConflict, saved.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ExternalFileConflict, saved.Failure!.Code);
		Assert.AreEqual(FileStamp.Missing, saved.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(store.TryGetSnapshot(created.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Untitled_SaveAs_NeverCapturesAStampOfTheUntitledSource()
	{
		var fileSystem = new FakeFileSystem("unused", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot created = CreateUntitledSnapshot(store, "initial");

		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new DocumentSaveAsRequest(created.Identity, created.OnDiskStamp, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		// The only capture is the one of the destination.
		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome);
		Assert.AreEqual(1, fileSystem.Captures.Count);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
		Assert.AreEqual(TestPath("copy.lua"), fileSystem.LastWriteDestination);
		Assert.AreEqual(FileStamp.Missing, fileSystem.LastReplacementExpectedStamp);
	}
}
