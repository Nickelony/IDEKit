using System.Text;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Commit_DocumentNotFoundAndStaleInstance_ReportTheirOutcomes()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentCommitResult missing = await store.CommitAsync(
			new DocumentCommitRequest(new(initial.DocumentKey, TestDocumentUris.Of(TestPath("missing.lua")), 0), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		DocumentCommitResult staleInstance = await store.CommitAsync(
			new DocumentCommitRequest(new(new DocumentKey(Guid.NewGuid()), initial.DocumentUri, initial.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.DocumentNotFound, missing.Outcome);
		Assert.IsNull(missing.Snapshot);
		Assert.AreEqual(DocumentCommitOutcome.StaleDocumentInstance, staleInstance.Outcome);
		Assert.IsNotNull(staleInstance.Snapshot);
		Assert.AreEqual(initial.Version, staleInstance.Snapshot.Version);
		Assert.IsFalse(staleInstance.Snapshot.IsDirty);
	}

	[TestMethod]
	[DataRow(FileReplacementOutcome.Canceled, DocumentCommitOutcome.Canceled, DisplayName = "Canceled")]
	[DataRow(FileReplacementOutcome.DestinationExists, DocumentCommitOutcome.WriteFailed, DisplayName = "DestinationExists")]
	public async Task Commit_ReplacementOutcomes_MapToCommitOutcomes(FileReplacementOutcome replacementOutcome, DocumentCommitOutcome expectedOutcome)
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat) { ReplacementOutcome = replacementOutcome };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		DocumentCommitResult result = await store.CommitAsync(
			new DocumentCommitRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(expectedOutcome, result.Outcome);

		// No failure outcome advances the document version or the persisted baseline.
		Assert.AreEqual(edited.Snapshot.Version, result.Snapshot!.Version);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Commit_EditDuringWrite_KeepsLaterLogicalEditDirtyWithoutRetry()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "first", initial.FileFormat)
		);

		Task<DocumentCommitResult> commitTask = store.CommitAsync(
			new DocumentCommitRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentMutationResult laterEdit = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot.Version), "second", initial.FileFormat)
		);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 5, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "committed")
			)
		);

		DocumentCommitResult result = await commitTask;

		Assert.AreEqual(DocumentCommitOutcome.Committed, result.Outcome);
		Assert.AreEqual("second", result.Snapshot!.Content);
		Assert.AreEqual(laterEdit.Snapshot!.Version, result.Snapshot.Version);
		Assert.AreEqual(edited.Snapshot.Version, result.Snapshot.PersistedVersion);
		Assert.IsTrue(result.Snapshot.IsDirty);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task Commit_ReplacementStateUnknown_CanBeRecoveredByNextExplicitSave()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat)
		{
			ReplacementOutcome = FileReplacementOutcome.ReplacementStateUnknown,
			ReplacementStamp = new FileStamp(Exists: true, Length: 6, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "unknown"),
		};

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		DocumentCommitResult unknown = await store.CommitAsync(
			new DocumentCommitRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		fileSystem.ReplacementOutcome = FileReplacementOutcome.Replaced;
		fileSystem.CapturedStamps.Enqueue(unknown.Snapshot!.OnDiskStamp);

		DocumentCommitResult recovered = await store.CommitAsync(
			new DocumentCommitRequest(
				new(unknown.Snapshot.DocumentKey, unknown.Snapshot.DocumentUri, unknown.Snapshot.Version),
				unknown.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.ReplacementStateUnknown, unknown.Outcome);
		Assert.AreEqual(fileSystem.ReplacementStamp, unknown.ObservedOnDiskStamp);
		Assert.AreEqual(DocumentCommitOutcome.Committed, recovered.Outcome);
		Assert.IsFalse(recovered.Snapshot!.IsDirty);
		Assert.AreEqual(2, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task Commit_Cancellation_LeavesLogicalDocumentDirty()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		using var cancellation = new CancellationTokenSource();

		Task<DocumentCommitResult> commitTask = store.CommitAsync(
			new DocumentCommitRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version), initial.OnDiskStamp),
			cancellation.Token
		);

		await fileSystem.Replacements.WhenReachedAsync(1);
		cancellation.Cancel();

		DocumentCommitResult result = await commitTask;

		Assert.AreEqual(DocumentCommitOutcome.Canceled, result.Outcome);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task Commit_PreCanceledCleanDocument_ReportsCanceledWithoutWriting()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		// The token is observed before the clean no-op short-circuit, so a canceled commit reports
		// Canceled and performs no write even though the document has nothing to persist.
		DocumentCommitResult result = await store.CommitAsync(
			new DocumentCommitRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp),
			cancellation.Token
		);

		Assert.AreEqual(DocumentCommitOutcome.Canceled, result.Outcome);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task Commit_ReplacementWithoutObservedStamp_RecapturesTheStamp()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat))
			.Snapshot!;

		// The replacement reports success without the resulting stamp, so the store re-captures it
		// exactly once; the commit itself does not pre-capture the destination, which the
		// conditional replacement validates instead.
		FileStamp writtenStamp = new(Exists: true, Length: 11, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(5), ContentHash: "written");
		fileSystem.OmitReplacementStamp = true;
		fileSystem.CapturedStamps.Enqueue(writtenStamp);

		DocumentCommitResult result = await store.CommitAsync(
			new DocumentCommitRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, result.Outcome);
		Assert.AreEqual(writtenStamp, result.Snapshot!.OnDiskStamp);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.AreEqual(1, fileSystem.Captures.Count);
	}

	[TestMethod]
	public async Task Commit_ReplacementWithoutObservedStampAndFailedRecapture_ReportsStateUnknown()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat))
			.Snapshot!;

		// The replacement completed without reporting its stamp and the re-capture fails, so the final
		// state is indeterminate; the resulting failure carries the capture exception for post-mortems.
		var captureFailure = new IOException("capture failed");
		fileSystem.OmitReplacementStamp = true;
		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(captureFailure));

		DocumentCommitResult result = await store.CommitAsync(
			new DocumentCommitRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.ReplacementStateUnknown, result.Outcome);
		Assert.IsNotNull(result.Failure);
		Assert.AreEqual(DocumentOperationFailureCodes.ReplacementStateUnknown, result.Failure.Code);
		Assert.AreSame(captureFailure, result.Failure.Exception);
		Assert.Contains("capture failed", result.Failure.Message);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task Commit_UnencodableContent_ReportsInvalidEncoding()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat windows1252Format = new(TextEncoding.Windows1252, false, LineTerminatorStyle.None);

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "\u2603", windows1252Format)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);

		DocumentCommitResult result = await store.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		// The encoding failure is a property of the content and format, so it is classified as an
		// invalid-encoding write failure instead of a generic write problem.
		Assert.AreEqual(DocumentCommitOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task Commit_RootDocument_WritesInTheRootDirectory()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		string rootPath = Path.GetPathRoot(Path.GetFullPath(Environment.CurrentDirectory))!;
		DocumentSnapshot opened = (await store.OpenAsync(rootPath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(opened.DocumentKey, opened.DocumentUri, opened.Version), "edited", opened.FileFormat)
		);

		DocumentCommitResult committed = await store.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		// A file id that is itself a volume root has no parent directory; the root is the same-volume
		// directory, never the process current directory.
		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreEqual(rootPath, fileSystem.LastWriteDestination);
	}

	[TestMethod]
	public async Task CleanExistingCommit_IsNoOpWithoutCapturingOrWriting()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentCommitResult result = await store.CommitAsync(CreateCommitRequest(snapshot), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, result.Outcome);

		// A clean existing document has nothing to write, so the whole-file stamp capture is skipped
		// as well; only a dirty or force-write commit reads and hashes the file.
		Assert.AreEqual(0, fileSystem.CaptureCount);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.AreEqual(snapshot.Version, result.Snapshot!.PersistedVersion);
	}

	[TestMethod]
	public async Task CleanExistingCommit_WithMismatchedExpectedStamp_ReportsExternalFileConflict()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		var staleExpectedStamp = new FileStamp(Exists: true, Length: 4, LastWriteTimeUtc: DateTime.UnixEpoch.AddDays(-1), ContentHash: "stale");

		// The no-op path cannot verify the file without reading it, so the caller's expectation is
		// validated against the tracked stamp; an expectation that disagrees with the state the store
		// last observed reports a conflict instead of claiming a match.
		DocumentCommitResult result = await store.CommitAsync(
			new DocumentCommitRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), staleExpectedStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(snapshot.OnDiskStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.CaptureCount);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task StaleCommit_IsRejectedWithoutFilesystemWork()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentCommitResult result = await store.CommitAsync(CreateCommitRequest(initial), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.StaleDocument, result.Outcome);
		Assert.AreEqual(changed.Snapshot!.Content, result.Snapshot!.Content);
		Assert.AreEqual(0, fileSystem.CaptureCount);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task ObservedExternalConflict_LeavesBaselineUnchanged()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.CurrentStamp = new FileStamp(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddDays(1), ContentHash: "external");

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "changed", snapshot.FileFormat)
		);

		DocumentSnapshot changedSnapshot = RequireSnapshot(changed);

		// The conditional replacement validates the expected stamp, so the conflict surfaces from
		// the write result.
		fileSystem.ReplacementResult = new FileReplacementResult(FileReplacementOutcome.ExternalFileConflict, fileSystem.CurrentStamp);

		DocumentCommitResult result = await store.CommitAsync(CreateCommitRequest(changedSnapshot), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(fileSystem.CurrentStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
		Assert.IsTrue(result.Snapshot!.IsDirty);
		Assert.AreEqual(changedSnapshot.PersistedVersion, result.Snapshot.PersistedVersion);

		// The stamp stays the one the content was read from, so a later commit built from this snapshot still conflicts.
		Assert.AreEqual(snapshot.OnDiskStamp, result.Snapshot.OnDiskStamp);
		Assert.AreNotEqual(result.ObservedOnDiskStamp, result.Snapshot.OnDiskStamp);
	}

	[TestMethod]
	[DataRow(FileReplacementOutcome.Failed)]
	[DataRow(FileReplacementOutcome.DestinationExists)]
	public async Task WriteFailed_WithAnObservedStampOfAnOutsideChange_KeepsTheTrackedStampSoALaterReloadStillSeesIt(FileReplacementOutcome outcome)
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot changedSnapshot = RequireSnapshot(
			store.Replace(new DocumentReplaceRequest(snapshot.Identity, "changed", snapshot.FileFormat))
		);

		var outside = new FileStamp(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddDays(1), ContentHash: "external");

		fileSystem.CurrentStamp = outside;

		fileSystem.ReplacementResult = new FileReplacementResult(
			outcome,
			outside,
			new DocumentOperationFailure(DocumentOperationFailureCodes.WriteFailed, "The write failed.")
		);

		DocumentCommitResult result = await store.CommitAsync(CreateCommitRequest(changedSnapshot), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(outside, result.ObservedOnDiskStamp);
		Assert.AreEqual(snapshot.OnDiskStamp, result.Snapshot!.OnDiskStamp, "Nothing was written, so the stamp the text was read from stays.");
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ExternalConflict_ALaterReloadOfTheDirtyDocument_StillReportsTheConflict()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.CurrentStamp = new FileStamp(Exists: true, Length: 8, LastWriteTimeUtc: DateTime.UnixEpoch.AddDays(1), ContentHash: "external");

		DocumentSnapshot changedSnapshot = RequireSnapshot(
			store.Replace(
				new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "changed", snapshot.FileFormat)
			)
		);

		fileSystem.ReplacementResult = new FileReplacementResult(FileReplacementOutcome.ExternalFileConflict, fileSystem.CurrentStamp);

		DocumentCommitResult first = await store.CommitAsync(CreateCommitRequest(changedSnapshot), TestContext.CancellationToken);
		DocumentCommitResult second = await store.CommitAsync(CreateCommitRequest(first.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.ExternalFileConflict, first.Outcome);
		Assert.AreEqual(DocumentCommitOutcome.ExternalFileConflict, second.Outcome);
		Assert.AreEqual(snapshot.OnDiskStamp, second.Snapshot!.OnDiskStamp);

		DocumentReloadResult reload = await store.ReloadAsync(new DocumentReloadRequest(second.Snapshot.Identity), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, reload.Outcome);
		Assert.AreEqual("changed", reload.Snapshot!.Content);
	}

	[TestMethod]
	public async Task CancellationBeforeReplacement_PreservesBaseline()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat)
		{
			PendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously),
		};

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentSnapshot changedSnapshot = RequireSnapshot(changed);

		using var cancellation = new CancellationTokenSource();
		Task<DocumentCommitResult> commit = store.CommitAsync(CreateCommitRequest(changedSnapshot), cancellation.Token);
		await fileSystem.Replacements.WhenReachedAsync(1);

		cancellation.Cancel();

		DocumentCommitResult result = await commit;

		Assert.AreEqual(DocumentCommitOutcome.Canceled, result.Outcome);
		Assert.IsFalse(fileSystem.ReplacementBegan);
		Assert.AreEqual(changedSnapshot.PersistedVersion, result.Snapshot!.PersistedVersion);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task ReplacementFailure_DoesNotAdvanceBaseline()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat)
		{
			ReplacementResult = new FileReplacementResult(
				FileReplacementOutcome.Failed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.WriteFailed, "write failed")
			),
		};

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentCommitResult result = await store.CommitAsync(CreateCommitRequest(changed.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.WriteFailed, result.Outcome);
		Assert.IsTrue(result.Snapshot!.IsDirty);
		Assert.AreEqual(initial.PersistedVersion, result.Snapshot.PersistedVersion);
		Assert.IsNotNull(result.Failure);
	}

	[TestMethod]
	public async Task ThrownWriteFailure_ReturnsWriteFailedAndDoesNotAdvanceBaseline()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat) { WriteException = new IOException("flush failed") };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentSnapshot changedSnapshot = RequireSnapshot(changed);

		DocumentCommitResult result = await store.CommitAsync(CreateCommitRequest(changedSnapshot), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(changedSnapshot.PersistedVersion, result.Snapshot!.PersistedVersion);
		Assert.IsTrue(result.Snapshot.IsDirty);
		Assert.IsNotNull(result.Failure);
	}

	[TestMethod]
	public async Task ReplacementStateUnknown_ReturnsObservedStampAndDoesNotAdvanceBaseline()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat)
		{
			ReplacementResult = new FileReplacementResult(
				FileReplacementOutcome.ReplacementStateUnknown,
				new FileStamp(Exists: true, Length: 9, LastWriteTimeUtc: DateTime.UnixEpoch.AddDays(2), ContentHash: "unknown"),
				new DocumentOperationFailure(DocumentOperationFailureCodes.ReplacementStateUnknown, "unknown")
			),
		};

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentCommitResult result = await store.CommitAsync(CreateCommitRequest(changed.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.ReplacementStateUnknown, result.Outcome);
		Assert.AreEqual(fileSystem.ReplacementResult.ObservedOnDiskStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(fileSystem.ReplacementResult.ObservedOnDiskStamp, result.Snapshot!.OnDiskStamp);
		Assert.AreEqual(initial.PersistedVersion, result.Snapshot.PersistedVersion);
		Assert.IsTrue(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task EditDuringCommit_InstallsCapturedBaselineAndLeavesLaterEditDirty()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat)
		{
			PendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously),
		};

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult captured = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "captured", initial.FileFormat)
		);

		DocumentSnapshot capturedSnapshot = RequireSnapshot(captured);
		Task<DocumentCommitResult> commit = store.CommitAsync(CreateCommitRequest(capturedSnapshot), TestContext.CancellationToken);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentMutationResult later = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, capturedSnapshot.Version), "later", initial.FileFormat)
		);

		fileSystem.PendingReplacement!.SetResult(fileSystem.ReplacementResult);
		DocumentSnapshot laterSnapshot = RequireSnapshot(later);

		DocumentCommitResult result = await commit;

		Assert.AreEqual(DocumentCommitOutcome.Committed, result.Outcome);
		Assert.AreEqual("later", result.Snapshot!.Content);
		Assert.AreEqual(capturedSnapshot.Version, result.Snapshot.PersistedVersion);
		Assert.IsTrue(result.Snapshot.IsDirty);
		Assert.AreEqual("captured", fileSystem.WrittenContent);
		Assert.AreEqual(laterSnapshot.Version, result.Snapshot.Version);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DiscardAndSecondCommit_ReturnOperationInProgressWithoutSecondIo()
	{
		var fileSystem = new GatedReplacementFileSystem("disk", s_defaultFormat)
		{
			PendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously),
		};

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult changed = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat)
		);

		DocumentSnapshot changedSnapshot = RequireSnapshot(changed);
		DocumentCommitRequest request = CreateCommitRequest(changedSnapshot);
		Task<DocumentCommitResult> firstCommit = store.CommitAsync(request, TestContext.CancellationToken);

		await fileSystem.Replacements.WhenReachedAsync(1);

		DocumentMutationResult discard = store.Discard(
			new DocumentDiscardRequest(new(changedSnapshot.DocumentKey, changedSnapshot.DocumentUri, changedSnapshot.Version))
		);

		DocumentCommitResult secondCommit = await store.CommitAsync(request, TestContext.CancellationToken);

		fileSystem.PendingReplacement!.SetResult(fileSystem.ReplacementResult);

		DocumentCommitResult completed = await firstCommit;

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, discard.Outcome);
		Assert.AreEqual(DocumentCommitOutcome.OperationInProgress, secondCommit.Outcome);

		// A commit does not pre-capture the destination; the replacement reports its resulting
		// stamp, so neither commit captures one.
		Assert.AreEqual(0, fileSystem.CaptureCount);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
		Assert.AreEqual(DocumentCommitOutcome.Committed, completed.Outcome);
	}

	[TestMethod]
	public async Task QuickStart_OpenNewDocumentAndCommit_CreatesTheFile()
	{
		// Mirrors the package README quick start: the destination directory is created first because
		// the commit writes a temporary file next to the target before replacing it.
		using var temp = new TemporaryFolder();

		string documentDirectory = Path.Combine(temp.Path, "document-store", "documents");
		string documentPath = Path.Combine(documentDirectory, "notes.txt");

		Directory.CreateDirectory(documentDirectory);

		IDocumentFileSystem fileSystem = new LocalDocumentFileSystem();
		await using var store = new DocumentStore(fileSystem);

		DocumentOpenResult opened = await store.OpenAsync(
			documentPath,
			new DocumentOpenOptions { NewFileFormat = new TextFileFormat(TextEncoding.Utf8, false, LineTerminatorStyle.Lf) },
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.Opened, opened.Outcome);

		DocumentSnapshot snapshot = opened.Snapshot!;

		DocumentCommitResult committed = await store.CommitAsync(
			new DocumentCommitRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.IsTrue(File.Exists(documentPath));
	}

	// File-system-only test double that holds the replacement/read rendezvous open while counting
	// invocations and capturing written content; the store tests use FakeFileSystem instead, which
	// scripts results through queues and knobs. Keep the two dialects separate.
	private sealed class GatedReplacementFileSystem : FakeStoreFileSystem
	{
		public GatedReplacementFileSystem(string content, TextFileFormat fileFormat)
			: base(content, fileFormat)
		{
			CurrentStamp = new FileStamp(Exists: true, Length: content.Length, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: "disk");
			ReplacementResult = new FileReplacementResult(FileReplacementOutcome.Replaced, CurrentStamp);
		}

		public FileStamp CurrentStamp { get; set; }

		public FileReplacementResult ReplacementResult { get; set; }

		public TaskCompletionSource<FileReplacementResult>? PendingReplacement { get; set; }

		/// <summary>Signals that a replacement started; waiters name the one-based ordinal.</summary>
		public TestSignal Replacements { get; } = new();

		public bool ReplacementBegan { get; private set; }

		public int CaptureCount { get; private set; }

		public int ReplaceCount => Replacements.Count;

		public string? WrittenContent { get; private set; }

		public Exception? WriteException { get; set; }

		public override Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
			Task.FromResult(CreateReadResult(CurrentStamp));

		public override Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken)
		{
			CaptureCount++;
			return Task.FromResult(CurrentStamp);
		}

		public override async Task<FileReplacementResult> WriteFileAsync(
			string destinationPath,
			ReadOnlyMemory<byte> content,
			FileStamp expectedStamp,
			CancellationToken cancellationToken
		)
		{
			Replacements.Advance();

			if (WriteException is not null)
				throw WriteException;

			WrittenContent = Encoding.UTF8.GetString(content.Span);

			if (PendingReplacement is not null)
				await PendingReplacement.Task.WaitAsync(cancellationToken);

			ReplacementBegan = true;
			return ReplacementResult;
		}
	}

	public required TestContext TestContext { get; set; }
}
