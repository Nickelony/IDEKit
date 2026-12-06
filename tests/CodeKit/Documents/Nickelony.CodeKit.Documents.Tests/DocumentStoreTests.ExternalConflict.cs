using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task ResolveExternalConflict_UseDisk_InstallsCurrentDiskContent()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp externalStamp = new(Exists: true, Length: 3, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "disk");

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent("disk", s_defaultFormat, externalStamp)));

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				externalStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, result.Outcome);
		Assert.AreEqual("disk", result.Snapshot!.Content);
		Assert.AreEqual(2, result.Snapshot.Version);
		Assert.AreEqual(2, result.Snapshot.SavedVersion);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.AreEqual(externalStamp, result.Snapshot.OnDiskStamp);
		Assert.AreEqual(2, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseLogical_OverwritesCurrentDiskAndSavesBaseline()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp externalStamp = new(Exists: true, Length: 6, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "external");
		FileStamp savedStamp = new(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "committed");

		fileSystem.ReplacementStamp = savedStamp;

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				externalStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithLogical, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.AreEqual(1, result.Snapshot.Version);
		Assert.AreEqual(1, result.Snapshot.SavedVersion);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.AreEqual(savedStamp, result.Snapshot.OnDiskStamp);
		Assert.AreEqual(externalStamp, fileSystem.LastReplacementExpectedStamp);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDisk_AdoptsAMissingFileAsEmptyContentKeepingTheFormat()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				FileStamp.Missing,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, result.Outcome);
		Assert.AreEqual(string.Empty, result.Snapshot!.Content);
		Assert.AreEqual(FileStamp.Missing, result.Snapshot.OnDiskStamp);
		Assert.IsFalse(result.Snapshot.IsDirty);

		// A missing file has no on-disk format to adopt, so the document keeps the format it had.
		Assert.AreEqual(initial.FileFormat, result.Snapshot.FileFormat);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseLogical_CreatesAMissingFileFromLogicalContent()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp savedStamp = new(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "committed");

		fileSystem.ReplacementStamp = savedStamp;

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				FileStamp.Missing,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		// The missing file is created from the logical content with a missing-file expectation.
		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithLogical, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.AreEqual(FileStamp.Missing, fileSystem.LastReplacementExpectedStamp);
		Assert.AreEqual(savedStamp, result.Snapshot.OnDiskStamp);
		Assert.IsFalse(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDiskOnADirectory_ReportsReadFailed()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Directory));

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				FileStamp.Missing,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		// A directory is not disk content to adopt: the resolution fails with the directory-specific
		// code and keeps the logical content.
		Assert.AreEqual(DocumentConflictResolutionOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.IsDirectory, result.Failure?.Code);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDisk_AdoptsTheReadStateWithASingleRead()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp diskStamp = new(Exists: true, Length: 3, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "disk");

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent("disk", s_defaultFormat, diskStamp)));

		// The read carries the stamp of the bytes it returned, so the resolution must not re-capture the
		// destination. The enqueued capture is never consumed when that holds.
		fileSystem.CapturedStamps.Enqueue(
			new FileStamp(Exists: true, Length: 4, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "later")
		);

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				diskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, result.Outcome);
		Assert.AreEqual("disk", result.Snapshot!.Content);
		Assert.AreEqual(diskStamp, result.Snapshot.OnDiskStamp);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.HasCount(1, fileSystem.CapturedStamps);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDisk_RejectsAReadThatNoLongerMatchesTheObservation()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp observedStamp = new(Exists: true, Length: 3, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "observed");
		FileStamp readStamp = new(Exists: true, Length: 4, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "read");

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent("disk", s_defaultFormat, readStamp)));

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				observedStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		// The disk changed again after the conflict was observed, so the logical content is retained
		// (still dirty) and the fresh stamp is reported for the next attempt.
		Assert.AreEqual(DocumentConflictResolutionOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.AreEqual(readStamp, result.ObservedOnDiskStamp);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseLogicalWhileDeleteInFlight_ReportsOperationInProgress()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		// Resolving with the logical content writes the document, so it is rejected while the delete
		// that is about to remove it is in flight: the force-write must not re-create the file the
		// delete is removing.
		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentConflictResolutionOutcome.OperationInProgress, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UndefinedChoice_IsAnArgumentError()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// An undefined choice must not silently take the UseDisk branch; it is rejected as an
		// argument error instead of discarding unpublishable logical content.
		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
			store.ResolveExternalConflictAsync(
				new DocumentConflictResolutionRequest(
					new(initial.DocumentKey, initial.DocumentUri, initial.Version),
					initial.OnDiskStamp,
					(DocumentConflictResolutionMode)42
				),

				TestContext.CancellationToken
			)
		);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_ARequestBuiltWithoutAMode_IsRejectedAndKeepsTheUnsavedText()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "typed", initial.FileFormat)
		);

		// The default value is no choice, so it never takes the branch that discards the unsaved text.
		Assert.AreEqual(DocumentConflictResolutionMode.Unknown, default(DocumentConflictResolutionMode));

		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
			store.ResolveExternalConflictAsync(
				new DocumentConflictResolutionRequest(
					new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
					initial.OnDiskStamp,
					default
				),

				TestContext.CancellationToken
			)
		);

		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("typed", current.Content);
		Assert.IsTrue(current.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDisk_ReturnsStaleAfterLogicalEditDuringRead()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;

		Task<DocumentConflictResolutionResult> resolutionTask = store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		await fileSystem.Reads.WhenReachedAsync(2);

		DocumentMutationResult laterEdit = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot.Version), "later logical", initial.FileFormat)
		);

		pendingRead.SetResult(FileReadResult.FromContent("disk", s_defaultFormat, initial.OnDiskStamp));

		DocumentConflictResolutionResult result = await resolutionTask;

		Assert.AreEqual(DocumentConflictResolutionOutcome.StaleVersion, result.Outcome);
		Assert.AreEqual(laterEdit.Snapshot!.Version, result.Snapshot!.Version);
		Assert.AreEqual("later logical", result.Snapshot.Content);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseLogical_KeepsLaterLogicalEditDirty()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp observedStamp = new(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "external");

		// The conditional replacement validates the observed stamp itself, so no capture is enqueued.
		Task<DocumentConflictResolutionResult> resolutionTask = store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				observedStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentMutationResult laterEdit = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot.Version), "later logical", initial.FileFormat)
		);

		pendingReplacement.SetResult(
			new FileWriteResult(
				FileWriteOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		DocumentConflictResolutionResult result = await resolutionTask;

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithLogical, result.Outcome);
		Assert.AreEqual(laterEdit.Snapshot!.Version, result.Snapshot!.Version);
		Assert.AreEqual(edited.Snapshot.Version, result.Snapshot.SavedVersion);
		Assert.AreEqual("later logical", result.Snapshot.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseLogical_RejectsSecondDiskChange()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp observedStamp = new(Exists: true, Length: 6, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "observed");
		FileStamp secondStamp = new(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "second");

		// The destination changed again after the conflict was observed; the conditional replacement
		// detects it and reports the conflict with the newly observed stamp instead of overwriting.
		fileSystem.ReplacementOutcome = FileWriteOutcome.ExternalFileConflict;
		fileSystem.ReplacementStamp = secondStamp;

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				observedStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(secondStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);

		// The replacement is the validation point, so it was attempted before the conflict surfaced.
		Assert.AreEqual(1, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UnknownDocument_ReportsNotFound()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, TestDocumentUris.Of(TestPath("other.lua")), initial.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.DocumentNotFound, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_StaleDocumentKey_ReportsStaleInstance()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(new DocumentKey(Guid.NewGuid()), initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.StaleInstance, result.Outcome);
		Assert.IsNotNull(result.Snapshot);
		Assert.AreEqual(initial.Content, result.Snapshot.Content);
		Assert.AreEqual(initial.Version, result.Snapshot.Version);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_WhileDeleteInFlight_ReportsOperationInProgress()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		// The delete holds the document's disk-operation gate, so the conflict resolution is rejected
		// instead of racing the removal.
		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentConflictResolutionOutcome.OperationInProgress, result.Outcome);
		Assert.IsNotNull(result.Snapshot);
		Assert.AreEqual(initial.Content, result.Snapshot.Content);
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_ReadFailure_ReportsReadFailed()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp observedStamp = new(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "external");

		fileSystem.ReadResults.Enqueue(Task.FromException<FileReadResult>(new IOException("read failed")));

		// The read itself faulting is a read failure with the logical content retained, not a conflict;
		// the caller can retry once the file system recovers.
		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				observedStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReadFailed, result.Failure!.Code);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
		Assert.AreEqual(2, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseLogicalUnencodableContent_ReportsWriteFailed()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat windows1252Format = new(TextEncoding.Windows1252, false, LineTerminatorStyle.None);

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "\u2603", windows1252Format)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);

		// The force-write cannot encode the logical content in the document's format, so the resolution
		// reports a write failure classified as an encoding problem and keeps the content dirty.
		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseLogicalStampRecaptureFailure_ReportsStateUnknown()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		// The replacement completes but reports no resulting stamp, and the re-capture fails: whether the
		// write took effect is unknown, so the outcome is state-unknown rather than a failure or a save.
		// The state-unknown failure carries the capture exception for post-mortems.
		var captureFailure = new IOException("capture failed");
		fileSystem.OmitReplacementStamp = true;
		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(captureFailure));

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ReplacementStateUnknown, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReplacementStateUnknown, result.Failure!.Code);
		Assert.AreSame(captureFailure, result.Failure.Exception);
		Assert.Contains("capture failed", result.Failure.Message);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_CancellationDuringRead_ReportsCanceled()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;

		using var cancellation = new CancellationTokenSource();

		Task<DocumentConflictResolutionResult> resolutionTask = store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			cancellation.Token
		);

		await fileSystem.Reads.WhenReachedAsync(2);
		cancellation.Cancel();

		DocumentConflictResolutionResult result = await resolutionTask;

		Assert.AreEqual(DocumentConflictResolutionOutcome.Canceled, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_StaleVersion_IsRejectedBeforeTouchingDisk()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		// The request carries the pre-edit version; the stale expectation is rejected by the
		// operation preamble before any conflict work starts.
		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.StaleVersion, result.Outcome);
		Assert.AreEqual(edited.Snapshot!.Version, result.Snapshot!.Version);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task ResolveExternalConflict_CancellationDuringWrite_ReportsCanceled()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		using var cancellation = new CancellationTokenSource();

		Task<DocumentConflictResolutionResult> resolutionTask = store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			cancellation.Token
		);

		await fileSystem.Replacements.WhenReachedAsync(1);
		cancellation.Cancel();

		DocumentConflictResolutionResult result = await resolutionTask;

		Assert.AreEqual(DocumentConflictResolutionOutcome.Canceled, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDiskPermissionFailure_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromException<FileReadResult>(new UnauthorizedAccessException("The file could not be read.")));

		// The conflict-resolution read maps a permission failure to AccessDenied like the reload read
		// path, so the host sees one permission vocabulary across read and write operations.
		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDiskWithBytesWithoutABom_DecodesWithTheNoBomEncodingOfTheDocument()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		var utf16Options = new DocumentOpenOptions { NoBomEncodings = [TextEncoding.Utf16LittleEndian], NewFileFormat = s_defaultFormat };
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), utf16Options, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp externalStamp = new(Exists: true, Length: 4, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "disk");

		// "ab" as UTF-16 little endian without a byte-order mark: the document's own no-BOM encoding decodes it, where UTF-8 reads four characters.
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromBytes(new ReadOnlyMemory<byte>([0x61, 0x00, 0x62, 0x00]), externalStamp)));

		DocumentConflictResolutionResult result = await store.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version),
				externalStamp,
				DocumentConflictResolutionMode.ResolveWithDisk
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, result.Outcome);
		Assert.AreEqual("ab", result.Snapshot!.Content);
	}
}
