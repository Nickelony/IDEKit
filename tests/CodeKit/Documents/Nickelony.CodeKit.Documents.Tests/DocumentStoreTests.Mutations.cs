using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Replacement_RetainsLogicalContentWhenOpenedAgain()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentOpenResult opened = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);
		DocumentSnapshot initial = opened.Snapshot!;

		DocumentMutationResult noOp = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.Content, initial.FileFormat)
		);

		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		DocumentOpenResult reopened = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentMutationOutcome.NoChange, noOp.Outcome);
		Assert.AreEqual(0, noOp.Snapshot!.Version);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.Outcome);
		Assert.IsNotNull(replaced.Snapshot);
		Assert.IsTrue(replaced.Snapshot.IsDirty);
		Assert.AreEqual("disk", initial.Content);
		Assert.AreEqual("logical", reopened.Snapshot!.Content);
		Assert.AreEqual(replaced.Snapshot.Version, reopened.Snapshot.Version);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task ReplacementAndUndoToBaseline_AdvanceVersionButRestoreCleanState()
	{
		var fileSystem = new FakeFileSystem("baseline", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "edited", initial.FileFormat)
		);

		DocumentMutationResult undone = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version), initial.Content, initial.FileFormat)
		);

		Assert.AreEqual(1, edited.Snapshot.Version);
		Assert.IsTrue(edited.Snapshot.IsDirty);
		Assert.AreEqual(DocumentMutationOutcome.Changed, undone.Outcome);
		Assert.AreEqual(2, undone.Snapshot!.Version);
		Assert.AreEqual(0, undone.Snapshot.PersistedVersion);
		Assert.IsFalse(undone.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task StaleVersionAndKey_ReturnCurrentSnapshotWithoutMutation()
	{
		var fileSystem = new FakeFileSystem("current", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentMutationResult staleVersion = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "stale", initial.FileFormat)
		);

		DocumentMutationResult staleKey = store.Replace(
			new DocumentReplaceRequest(
				new(new DocumentKey(Guid.NewGuid()), initial.DocumentUri, changed.Snapshot!.Version),
				"stale key",
				initial.FileFormat
			)
		);

		Assert.AreEqual(DocumentMutationOutcome.StaleDocument, staleVersion.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.StaleDocumentInstance, staleKey.Outcome);
		Assert.IsNotNull(staleVersion.Snapshot);
		Assert.IsNotNull(staleKey.Snapshot);
		Assert.AreEqual("changed", staleVersion.Snapshot.Content);
		Assert.AreEqual(changed.Snapshot.Version, staleVersion.Snapshot.Version);
		Assert.AreEqual(staleVersion.Snapshot.Content, staleKey.Snapshot.Content);
	}

	[TestMethod]
	public async Task Discard_RestoresContentAndFormatAndIsNoOpWhenClean()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat changedFormat = new(TextEncoding.Utf16LittleEndian, true, LineTerminatorStyle.CrLf);

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", changedFormat)
		);

		DocumentMutationResult discarded = store.Discard(
			new DocumentDiscardRequest(new(initial.DocumentKey, initial.DocumentUri, changed.Snapshot!.Version))
		);

		DocumentMutationResult noOp = store.Discard(
			new DocumentDiscardRequest(new(initial.DocumentKey, initial.DocumentUri, discarded.Snapshot!.Version))
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, discarded.Outcome);
		Assert.AreEqual(initial.Content, discarded.Snapshot!.Content);
		Assert.AreEqual(initial.FileFormat, discarded.Snapshot.FileFormat);
		Assert.AreEqual(2, discarded.Snapshot.Version);
		Assert.AreEqual(2, discarded.Snapshot.PersistedVersion);
		Assert.IsFalse(discarded.Snapshot.IsDirty);
		Assert.AreEqual(DocumentMutationOutcome.NoChange, noOp.Outcome);
		Assert.AreEqual(discarded.Snapshot.Version, noOp.Snapshot!.Version);
	}

	[TestMethod]
	public async Task Reload_ChangedCleanDocument_InstallsNewContentAndBaseline()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		FileStamp reloadedStamp = new(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "reloaded");

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent("reloaded", s_defaultFormat, reloadedStamp)));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, result.Outcome);
		Assert.IsNotNull(result.Snapshot);
		Assert.AreEqual("reloaded", result.Snapshot.Content);
		Assert.AreEqual(1, result.Snapshot.Version);
		Assert.AreEqual(1, result.Snapshot.PersistedVersion);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.AreEqual(reloadedStamp, result.Snapshot.OnDiskStamp);
	}

	[TestMethod]
	public async Task Reload_DirtyDocument_ReturnsConflictWithoutReadingAgain()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		FileStamp externalStamp = new(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "external");

		fileSystem.CapturedStamps.Enqueue(externalStamp);

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.AreEqual(externalStamp, result.ObservedOnDiskStamp);

		// The document keeps its prior stamp: the dirty branch holds no gate, so installing the
		// observed stamp here could replace a newer record written by a concurrent commit.
		Assert.AreEqual(initial.OnDiskStamp, result.Snapshot.OnDiskStamp);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task Reload_LogicalEditDuringRead_ReturnsStaleDocument()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;

		Task<DocumentReloadResult> reloadTask = store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		await fileSystem.Reads.WhenReachedAsync(2);

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		pendingRead.SetResult(
			FileReadResult.FromContent(
				"disk",
				s_defaultFormat,
				new FileStamp(Exists: true, Length: 4, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "disk")
			)
		);

		DocumentReloadResult result = await reloadTask;

		Assert.AreEqual(DocumentReloadOutcome.StaleDocument, result.Outcome);
		Assert.AreEqual(edited.Snapshot!.Version, result.Snapshot!.Version);
		Assert.AreEqual("logical", result.Snapshot.Content);
	}

	[TestMethod]
	public async Task SnapshotText_ExposesLineMetadataAndDocumentId()
	{
		var fileSystem = new FakeFileSystem("one\r\ntwo\nthree", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Snapshot text defers line-table construction but must expose identical line metadata.
		Assert.AreEqual(3, snapshot.Text.LineCount);
		Assert.AreEqual(1, snapshot.Text.GetLineByNumber(1).LineNumber);
		Assert.AreEqual('t', snapshot.Text.GetCharAt(snapshot.Text.GetLineByNumber(2).Offset));
		Assert.AreEqual(3, snapshot.Text.GetLineByOffset(snapshot.Text.TextLength).LineNumber);
		Assert.AreEqual("one\r\ntwo\nthree", snapshot.Content);
	}

	[TestMethod]
	public async Task Replace_NullContent_IsAnArgumentError()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			store.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), null!, initial.FileFormat))
		);

		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out DocumentSnapshot? retained));
		Assert.AreEqual("disk", retained!.Content);
	}

	[TestMethod]
	public async Task Replace_Windows1252WithByteOrderMark_IsAnArgumentError()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// Windows-1252 cannot carry a byte-order mark, so the combination is rejected before the
		// replacement is applied.
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			store.Replace(
				new DocumentReplaceRequest(
					new(initial.DocumentKey, initial.DocumentUri, initial.Version),
					"content",
					new TextFileFormat(TextEncoding.Windows1252, true, LineTerminatorStyle.None)
				)
			)
		);

		Assert.AreEqual("request.FileFormat", exception.ParamName);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out DocumentSnapshot? retained));
		Assert.AreEqual("disk", retained!.Content);
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWithMissingFile_KeepsTheTextAndRecordsTheMissingFile()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.FileMissing, result.Outcome);
		Assert.AreEqual("original", result.Snapshot!.Content);
		Assert.AreEqual(FileStamp.Missing, result.Snapshot.OnDiskStamp);
		Assert.AreEqual(FileStamp.Missing, result.ObservedOnDiskStamp);
		Assert.IsFalse(result.Snapshot.ExistsOnDisk);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.AreEqual(initial.Version, result.Snapshot.Version);
		Assert.AreEqual(initial.FileFormat, result.Snapshot.FileFormat);
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWithMissingFileAndARequestedEncoding_KeepsTheText()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), TextEncoding.Utf8),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.FileMissing, result.Outcome);
		Assert.AreEqual("original", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWhoseMissingFileWasRecorded_ReportsUnchangedTheNextTime()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Missing));

		DocumentRequestIdentity identity = new(initial.DocumentKey, initial.DocumentUri, initial.Version);

		_ = await store.ReloadAsync(new DocumentReloadRequest(identity), TestContext.CancellationToken);

		DocumentReloadResult second = await store.ReloadAsync(new DocumentReloadRequest(identity), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, second.Outcome);
		Assert.AreEqual("original", second.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWhosePathBecameDirectory_ReportsReadFailed()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.Directory));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		// A directory is not reloadable content: the reload fails with the directory-specific code
		// instead of adopting the path as a missing file.
		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.IsDirectory, result.Failure?.Code);
		Assert.AreEqual("original", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Replace_UnknownDocument_ReportsDocumentNotFound()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentMutationResult result = store.Replace(
			new DocumentReplaceRequest(
				new(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of(TestPath("missing.lua")), 0),
				"content",
				s_defaultFormat
			)
		);

		Assert.AreEqual(DocumentMutationOutcome.DocumentNotFound, result.Outcome);
		Assert.IsNull(result.Snapshot);
	}

	[TestMethod]
	public async Task Replace_WithIdenticalContentAndDifferentFormat_ReportsChangedAndDirty()
	{
		var fileSystem = new FakeFileSystem("baseline", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat bomFormat = new(TextEncoding.Utf8, true, LineTerminatorStyle.Lf);

		DocumentMutationResult formatOnly = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.Content, bomFormat)
		);

		// The format is part of the logical state: identical content with a different format is a real
		// change, so the document becomes dirty even though the content matches the baseline.
		Assert.AreEqual(DocumentMutationOutcome.Changed, formatOnly.Outcome);
		Assert.IsTrue(formatOnly.Snapshot!.IsDirty);
		Assert.AreEqual(bomFormat, formatOnly.Snapshot.FileFormat);

		DocumentMutationResult discarded = store.Discard(
			new DocumentDiscardRequest(new(initial.DocumentKey, initial.DocumentUri, formatOnly.Snapshot.Version))
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, discarded.Outcome);
		Assert.AreEqual(initial.FileFormat, discarded.Snapshot!.FileFormat);
		Assert.IsFalse(discarded.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Reload_CleanDocument_AdoptsTheDetectedOnDiskFormat()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat diskFormat = new(TextEncoding.Utf16LittleEndian, true, LineTerminatorStyle.CrLf);
		FileStamp diskStamp = new(Exists: true, Length: 9, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "disk");

		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent("disk content", diskFormat, diskStamp)));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		// The adopted format is both the current and the persisted format: a stale format would leave
		// the next commit writing the old encoding and line terminator style.
		Assert.AreEqual(DocumentReloadOutcome.Reloaded, result.Outcome);
		Assert.AreEqual(diskFormat, result.Snapshot!.FileFormat);
		Assert.IsFalse(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentWithMissingFile_ReportsExternalFileConflict()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(FileStamp.Missing, result.ObservedOnDiskStamp);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Reload_DirtyDocumentWhileACommitIsInFlight_ReportsOperationInProgressWithoutCapturingAStamp()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		DocumentSnapshot dirty = edited.Snapshot!;

		// Hold the document's disk gate with an in-flight commit.
		Task<DocumentCommitResult> commit = store.CommitAsync(
			new DocumentCommitRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		// The commit holds the document's disk gate, so the reload does not capture a stamp of a file that
		// the commit is about to replace: it reports the contention and leaves the logical content alone.
		DocumentReloadResult reload = await store.ReloadAsync(
			new DocumentReloadRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.OperationInProgress, reload.Outcome);
		Assert.AreEqual("logical", reload.Snapshot!.Content);
		Assert.IsTrue(reload.Snapshot.IsDirty);
		Assert.AreEqual(1, fileSystem.ReadCount);
		Assert.AreEqual(0, fileSystem.Captures.Count);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await commit).Outcome);
	}

	[TestMethod]
	public async Task Reload_StaleVersion_IsRejectedBeforeTouchingDisk()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		// The request still carries the pre-edit version; the stale expectation is rejected by the
		// operation preamble before any stamp capture.
		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.StaleDocument, result.Outcome);
		Assert.AreEqual(edited.Snapshot!.Version, result.Snapshot!.Version);
		Assert.AreEqual(1, fileSystem.ReadCount);
		Assert.AreEqual(0, fileSystem.Captures.Count);
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWithMatchingStamp_ReportsUnchanged()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent("original", s_defaultFormat, initial.OnDiskStamp)));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, result.Outcome);
		Assert.AreEqual(initial.Content, result.Snapshot!.Content);
		Assert.AreEqual(initial.Version, result.Snapshot.Version);
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWithCallerStampNewerThanTracked_AdoptsTheDiskState()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		var newerStamp = new FileStamp(Exists: true, Length: 11, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(5), ContentHash: "external");
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent("external", s_defaultFormat, newerStamp)));

		// The disk read returns a stamp newer than the stamp the store tracked. The
		// unchanged outcome is defined by the stored observation, so the reload adopts the disk state
		// instead of reporting Unchanged against an expectation the store never confirmed.
		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, result.Outcome);
		Assert.AreEqual("external", result.Snapshot!.Content);
		Assert.AreEqual(newerStamp, result.Snapshot.OnDiskStamp);
		Assert.AreEqual(initial.Version + 1, result.Snapshot.Version);
		Assert.IsFalse(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentStampCaptureFailure_ReportsReadFailed()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new IOException("The stamp capture failed.")));

		// A capture that faults maps to ReadFailed; the dirty content and the baseline stay untouched.
		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReadFailed, result.Failure?.Code);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentStampCapturePermissionFailure_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new UnauthorizedAccessException("The stamp capture was denied.")));

		// The dirty branch classifies a faulted capture like the clean reads: a permission failure is a property of the path,
		// so a host can tell it from a transient failure.
		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure?.Code);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Reload_DocumentWithDiskGateHeldBySaveAs_ReportsOperationInProgress()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		Task<DocumentSaveAsResult> saveAs = store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		// Save As holds the document's disk gate for the whole operation, so a reload of the clean
		// document reports the contention instead of reading concurrently.
		DocumentReloadResult reload = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.OperationInProgress, reload.Outcome);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(2), ContentHash: "saved")
			)
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, (await saveAs).Outcome);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentDuringInFlightDelete_ReportsOperationInProgress()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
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

		// The delete holds the gate and reserves the document, which rejects replacements; the dirty
		// reload takes the same gate, so it is rejected before it captures a stamp or compares one instead
		// of reporting Unchanged or an external conflict for a document the delete is about to remove.
		DocumentReloadResult reload = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.OperationInProgress, reload.Outcome);
		Assert.AreEqual("logical", reload.Snapshot!.Content);
		Assert.IsTrue(reload.Snapshot.IsDirty);
		Assert.AreEqual(0, fileSystem.Captures.Count);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Delete_DuringADirtyReloadsStampCapture_ReportsOperationInProgressAndKeepsTheDocument()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		var pendingStamp = new TaskCompletionSource<FileStamp>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingCapturedStampObservingCancellation = pendingStamp.Task;

		Task<DocumentReloadResult> reload = store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version)),
			TestContext.CancellationToken
		);

		await fileSystem.Captures.WhenReachedAsync(1);

		// The reload holds the document's disk gate while it waits on its stamp capture, so the delete is
		// refused instead of removing the document under the comparison.

		DocumentDeleteResult delete = await store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.OperationInProgress, delete.Outcome);
		Assert.AreEqual(0, fileSystem.Deletes.Count);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		pendingStamp.SetResult(new FileStamp(Exists: true, Length: 9, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(3), ContentHash: "external"));

		DocumentReloadResult result = await reload;

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual("logical", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Commit_DuringADirtyReloadsStampCapture_ReportsOperationInProgressAndWritesNothing()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat))
			.Snapshot!;

		var pendingStamp = new TaskCompletionSource<FileStamp>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingCapturedStampObservingCancellation = pendingStamp.Task;

		Task<DocumentReloadResult> reload = store.ReloadAsync(
			new DocumentReloadRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version)),
			TestContext.CancellationToken
		);

		await fileSystem.Captures.WhenReachedAsync(1);

		// A commit would replace the file the reload is reading, so the reload's gate refuses it.
		DocumentCommitResult commit = await store.CommitAsync(
			new DocumentCommitRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.OperationInProgress, commit.Outcome);
		Assert.AreEqual(0, fileSystem.ReplaceCount);

		pendingStamp.SetResult(dirty.OnDiskStamp);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, (await reload).Outcome);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentThatComparesItsStamp_ReleasesTheDiskGate()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot dirty = await OpenDirtyAsync(store);

		DocumentReloadResult reload = await store.ReloadAsync(ReloadRequestFor(dirty), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, reload.Outcome);
		Assert.AreEqual(DocumentCommitOutcome.Committed, (await CommitAsync(store, dirty)).Outcome);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentWhoseCaptureFails_ReleasesTheDiskGate()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot dirty = await OpenDirtyAsync(store);

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new IOException("The stamp capture failed.")));

		DocumentReloadResult reload = await store.ReloadAsync(ReloadRequestFor(dirty), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, reload.Outcome);
		Assert.AreEqual(DocumentCommitOutcome.Committed, (await CommitAsync(store, dirty)).Outcome);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Reload_DirtyDocumentCanceledDuringTheCapture_ReleasesTheDiskGate()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot dirty = await OpenDirtyAsync(store);

		var neverCompletes = new TaskCompletionSource<FileStamp>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingCapturedStampObservingCancellation = neverCompletes.Task;

		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
		Task<DocumentReloadResult> reload = store.ReloadAsync(ReloadRequestFor(dirty), cancellation.Token);

		await fileSystem.Captures.WhenReachedAsync(1);
		await cancellation.CancelAsync();

		Assert.AreEqual(DocumentReloadOutcome.Canceled, (await reload).Outcome);

		fileSystem.PendingCapturedStampObservingCancellation = null;

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await CommitAsync(store, dirty)).Outcome);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentEditedDuringTheCapture_ReportsStaleDocumentAndReleasesTheDiskGate()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot dirty = await OpenDirtyAsync(store);

		var pendingStamp = new TaskCompletionSource<FileStamp>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingCapturedStampObservingCancellation = pendingStamp.Task;

		Task<DocumentReloadResult> reload = store.ReloadAsync(ReloadRequestFor(dirty), TestContext.CancellationToken);

		await fileSystem.Captures.WhenReachedAsync(1);

		// An edit takes no disk gate, so it can land while the stamp is read; the comparison then describes a version the document left.
		DocumentSnapshot edited = store
			.Replace(new DocumentReplaceRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), "edited again", dirty.FileFormat))
			.Snapshot!;

		pendingStamp.SetResult(new FileStamp(Exists: true, Length: 9, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(3), ContentHash: "external"));

		DocumentReloadResult result = await reload;

		Assert.AreEqual(DocumentReloadOutcome.StaleDocument, result.Outcome);
		Assert.AreEqual(edited.Version, result.Snapshot!.Version);
		Assert.AreEqual("edited again", result.Snapshot.Content);

		Assert.AreEqual(DocumentCommitOutcome.Committed, (await CommitAsync(store, edited)).Outcome);
	}

	private async Task<DocumentSnapshot> OpenDirtyAsync(DocumentStore store)
	{
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		return store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat))
			.Snapshot!;
	}

	private static DocumentReloadRequest ReloadRequestFor(DocumentSnapshot snapshot) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version));

	private Task<DocumentCommitResult> CommitAsync(DocumentStore store, DocumentSnapshot snapshot)
	{
		return store.CommitAsync(
			new DocumentCommitRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);
	}

	[TestMethod]
	public async Task Discard_UnknownStaleInstanceAndStaleVersionRequests_ReportTheirOutcomes()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult notFound = store.Discard(
			new DocumentDiscardRequest(new(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of(TestPath("other.lua")), initial.Version))
		);

		Assert.AreEqual(DocumentMutationOutcome.DocumentNotFound, notFound.Outcome);

		DocumentMutationResult instanceStale = store.Discard(
			new DocumentDiscardRequest(new(new DocumentKey(Guid.NewGuid()), initial.DocumentUri, initial.Version))
		);

		Assert.AreEqual(DocumentMutationOutcome.StaleDocumentInstance, instanceStale.Outcome);

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "edited", initial.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);

		DocumentMutationResult stale = store.Discard(new DocumentDiscardRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)));

		Assert.AreEqual(DocumentMutationOutcome.StaleDocument, stale.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out DocumentSnapshot? retained));
		Assert.IsTrue(retained!.IsDirty);
	}
}
