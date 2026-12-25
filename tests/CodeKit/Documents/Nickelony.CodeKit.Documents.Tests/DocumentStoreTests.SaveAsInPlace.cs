using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task SaveAs_SamePath_SavesInPlace()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat))
			.Snapshot!;

		FileStamp writtenStamp = new(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "written");

		// The destination resolves to the tracked document's own file, so the save writes in place:
		// the validated source stamp is the replacement expectation instead of an absent destination.
		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.ReplacementStamp = writtenStamp;

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp, initial.DocumentUri.LocalPath!),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, result.Outcome);
		Assert.AreEqual(initial.DocumentUri, result.Snapshot!.DocumentUri);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.AreEqual(writtenStamp, result.Snapshot.OnDiskStamp);
		Assert.AreEqual(initial.OnDiskStamp, fileSystem.LastReplacementExpectedStamp);
		Assert.AreEqual(1, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task SaveAs_CaseVariantSamePath_SavesInPlaceOnCaseInsensitivePolicy()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);

		await using var store = new DocumentStore(
			fileSystem,
			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } }
		);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "changed", initial.FileFormat))
			.Snapshot!;

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);

		// A case variant resolves to the same tracked instance, so it is a save in place rather than
		// a destination collision; the caller's spelling becomes the display name.
		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp, TestPath("SCRIPT.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, result.Outcome);
		Assert.IsFalse(result.Snapshot!.IsDirty);
		Assert.AreEqual(TestPath("SCRIPT.lua"), result.Snapshot.DisplayName);
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("script.lua")), out _));
	}

	[TestMethod]
	public async Task SaveAs_SamePathReplacementConflict_ReportsExternalFileConflict()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The source stamp was current when the save started, so a conflict from the in-place
		// replacement means the tracked file changed again instead of a destination collision.
		fileSystem.ReplacementOutcome = FileWriteOutcome.ExternalFileConflict;
		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(initial.DocumentKey, initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				initial.DocumentUri.LocalPath!
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.ExternalFileConflict, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task SaveAs_ReplacementStateUnknown_ReportsReplacementStateUnknown()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		fileSystem.ReplacementOutcome = FileWriteOutcome.ReplacementStateUnknown;

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.ReplacementStateUnknown, result.Outcome);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task SaveAs_ReplacementWithoutStampAndFailedRecapture_ReportsReplacementStateUnknown()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// The replacement completed without reporting its stamp and the re-capture fails, so the
		// final state cannot be established and no baseline may be installed. The state-unknown
		// failure carries the capture exception for post-mortems.
		var captureFailure = new IOException("The stamp could not be captured.");
		fileSystem.OmitReplacementStamp = true;

		fileSystem.CaptureTasks.Enqueue(Task.FromResult(initial.OnDiskStamp));
		fileSystem.CaptureTasks.Enqueue(Task.FromResult(FileStamp.Missing));
		fileSystem.ReadResults.Enqueue(Task.FromException<FileReadResult>(captureFailure));

		DocumentSaveAsResult result = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, TestPath("copy.lua")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.ReplacementStateUnknown, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReplacementStateUnknown, result.Failure!.Code);
		Assert.AreSame(captureFailure, result.Failure.Exception);
		Assert.Contains("could not be captured", result.Failure.Message);
		Assert.AreEqual(initial.OnDiskStamp, result.Snapshot!.OnDiskStamp);
	}
}
