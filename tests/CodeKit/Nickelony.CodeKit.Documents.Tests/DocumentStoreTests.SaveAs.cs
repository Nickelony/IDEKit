using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task SaveAs_DestinationAndWriteFailures_MapToOutcomes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = Path.Combine(Path.GetDirectoryName(initial.DocumentId)!, "destination.lua");

		// Save As captures the source stamp and then the destination stamp; an existing destination
		// stamp stops the operation before any write.
		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);

		fileSystem.CapturedStamps.Enqueue(
			new FileStamp(Exists: true, Length: 3, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "existing")
		);

		DocumentSaveAsResult exists = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationExists, exists.Outcome);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));

		fileSystem.ReplacementOutcome = FileReplacementOutcome.Failed;

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult failed = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.WriteFailed, failed.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));

		// The failed write must not advance the persisted baseline or mark the document dirty.
		Assert.AreEqual(initial.PersistedVersion, failed.Snapshot!.PersistedVersion);
		Assert.IsFalse(failed.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task SaveAs_ReplacementOutcomes_MapToOutcomes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { ReplacementOutcome = FileReplacementOutcome.DestinationExists };
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = TestPath("folder", "destination.lua");

		// The source stamp matches and the destination is missing, so the write runs and reports the
		// directory that occupies the destination path.
		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult exists = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationExists, exists.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));

		fileSystem.ReplacementOutcome = FileReplacementOutcome.Canceled;

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult canceled = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.Canceled, canceled.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));
	}

	[TestMethod]
	public async Task SaveAs_SourceStampConflict_ReportsExternalFileConflictAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		FileStamp observedStamp = new(Exists: true, Length: 11, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "changed");

		fileSystem.CapturedStamps.Enqueue(observedStamp);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(initial.DocumentKey, initial.DocumentId, initial.Version),
				initial.OnDiskStamp,
				TestPath("folder", "destination.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(observedStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(DocumentOperationFailureCodes.ExternalFileConflict, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));
	}

	[TestMethod]
	public async Task SaveAs_DestinationWithInFlightOpen_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingRead = pendingRead.Task;

		// The open holds a reservation for the destination path while it loads.
		Task<DocumentOpenResult> open = store.OpenAsync(TestPath("destination.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(2);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(initial.DocumentKey, initial.DocumentId, initial.Version),
				initial.OnDiskStamp,
				TestPath("destination.lua")
			),

			TestContext.CancellationToken
		);

		// An in-flight open would add its document at the destination path, so the save must not
		// mutate anything there.
		Assert.AreEqual(DocumentSaveAsOutcome.DestinationBusy, result.Outcome);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));

		pendingRead.SetResult(fileSystem.CreateReadResult());
		DocumentOpenResult opened = await open;
		Assert.AreEqual(DocumentOpenOutcome.Opened, opened.Outcome);
	}

	[TestMethod]
	public async Task SaveAs_UnencodableContent_ReportsInvalidEncoding()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat windows1252Format = new(TextEncoding.Windows1252, false, LineTerminatorStyle.None);

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), "\u2605", windows1252Format)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);

		// The source and destination stamps are captured before the content is encoded, so both
		// captures must succeed for the encoding failure to be reached.
		fileSystem.CapturedStamps.Enqueue(edited.Snapshot!.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(edited.Snapshot.DocumentKey, edited.Snapshot.DocumentId, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp,
				TestPath("copy.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure!.Code);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task SaveAs_StaleSourceAndUnencodableContent_ReportsTheStaleSource()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot edited = await OpenUnencodableDocumentAsync(store);
		FileStamp changedStamp = new(Exists: true, Length: 9, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "changed");

		fileSystem.CapturedStamps.Enqueue(changedStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(edited.DocumentKey, edited.DocumentId, edited.Version), edited.OnDiskStamp, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ExternalFileConflict, result.Failure!.Code);
		Assert.AreEqual(changedStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task SaveAs_ExistingDestinationAndUnencodableContent_ReportsTheExistingDestination()
	{
		var fileSystem = new FakeFileSystem("disk", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot edited = await OpenUnencodableDocumentAsync(store);
		FileStamp existingStamp = new(Exists: true, Length: 3, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "existing");

		fileSystem.CapturedStamps.Enqueue(edited.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(existingStamp);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(edited.DocumentKey, edited.DocumentId, edited.Version), edited.OnDiskStamp, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationExists, result.Outcome);
		Assert.AreEqual(existingStamp, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	private async Task<DocumentSnapshot> OpenUnencodableDocumentAsync(DocumentStore store)
	{
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat windows1252Format = new(TextEncoding.Windows1252, false, LineTerminatorStyle.None);

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), "★", windows1252Format)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.Outcome);

		return edited.Snapshot!;
	}

	[TestMethod]
	public async Task SaveAs_ReplacementWithoutObservedStamp_RecapturesTheStamp()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(
				new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), "changed", initial.FileFormat)
			)
			.Snapshot!;

		// A stamp of Missing here would claim the destination the replacement wrote does not exist.
		FileStamp writtenStamp = new(Exists: true, Length: 11, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(5), ContentHash: "written");
		fileSystem.OmitReplacementStamp = true;

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);
		fileSystem.CapturedStamps.Enqueue(writtenStamp);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(dirty.DocumentKey, dirty.DocumentId, dirty.Version),
				dirty.OnDiskStamp,
				TestPath("folder", "copy.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, result.Outcome);
		Assert.AreEqual(writtenStamp, result.Snapshot!.OnDiskStamp);
		Assert.IsTrue(result.Snapshot.ExistsOnDisk);
	}

	[TestMethod]
	public async Task SaveAs_SecondPathReplacementConflict_ReportsDestinationExists()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		FileStamp appearedStamp = new(Exists: true, Length: 4, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "appeared");

		// The destination appeared between the pre-write probe and the conditional replacement; for a
		// second path the benign race is a destination collision, not a source-file conflict.
		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		fileSystem.ReplacementOutcome = FileReplacementOutcome.ExternalFileConflict;
		fileSystem.ReplacementStamp = appearedStamp;

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(initial.DocumentKey, initial.DocumentId, initial.Version),
				initial.OnDiskStamp,
				TestPath("copy.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationExists, result.Outcome);
		Assert.AreEqual(appearedStamp, result.ObservedOnDiskStamp);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));
	}

	[TestMethod]
	public async Task SaveAs_RootDestination_WritesTemporaryFileInTheRootDirectory()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		string rootPath = Path.GetPathRoot(Path.GetFullPath(Environment.CurrentDirectory))!;
		DocumentSnapshot source = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.CapturedStamps.Enqueue(source.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(source.DocumentKey, source.DocumentId, source.Version), source.OnDiskStamp, rootPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, result.Outcome);
		Assert.AreEqual(rootPath, fileSystem.LastWriteDestination);
	}

	[TestMethod]
	public async Task SaveAs_BlankDestination_ReportsInvalidPath()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), initial.OnDiskStamp, "   "),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.InvalidPath, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task SaveAs_TrackedDestinationCollision_ReportsDestinationInUse()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot source = (
			await store.OpenAsync(TestPath("folder", "one.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		DocumentSnapshot collision = (
			await store.OpenAsync(TestPath("folder", "two.lua"), s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		// The destination is tracked by an unrelated document instance, so Save As is rejected before
		// the source stamp is captured and before the file system is asked to write anything.
		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(source.DocumentKey, source.DocumentId, source.Version),
				source.OnDiskStamp,
				TestPath("folder", "two.lua")
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationInUse, result.Outcome);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.IsTrue(store.TryGetSnapshot(source.DocumentId, out _));
		Assert.IsTrue(store.TryGetSnapshot(collision.DocumentId, out _));
	}

	[TestMethod]
	public async Task SaveAs_PreCanceledWrite_ReportsCanceledAndKeepsTracking()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(initial.DocumentKey, initial.DocumentId, initial.Version),
				initial.OnDiskStamp,
				TestPath("copy.lua")
			),

			cancellation.Token
		);

		Assert.AreEqual(DocumentSaveAsOutcome.Canceled, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentId, out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task SaveAs_DestinationReservedByAnotherSaveAs_ReportsDestinationBusy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot first = (await store.OpenAsync(TestPath("one.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot second = (await store.OpenAsync(TestPath("two.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		string destinationPath = TestPath("shared.lua");

		// The first save-as holds the destination reservation for the whole write, not only for the
		// stamp checks that preceded it.
		fileSystem.CapturedStamps.Enqueue(first.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		Task<DocumentSaveAsResult> held = store.SaveAsAsync(
			new DocumentSaveAsRequest(new(first.DocumentKey, first.DocumentId, first.Version), first.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		// A second save-as onto the same destination is rejected before it captures anything or writes,
		// because the first operation would publish a file the second is about to claim.
		DocumentSaveAsResult blocked = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(second.DocumentKey, second.DocumentId, second.Version), second.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "written")
			)
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationBusy, blocked.Outcome);
		Assert.AreEqual(second.DocumentId, blocked.Snapshot!.DocumentId);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, (await held).Outcome);
		Assert.IsTrue(store.TryGetSnapshot(second.DocumentId, out _));
	}
}
