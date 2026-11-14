using System.Text;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Reload_CleanDocumentWithPreCanceledToken_ReportsCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		int readsBeforeReload = fileSystem.ReadCount;

		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			cancellation.Token
		);

		Assert.AreEqual(DocumentReloadOutcome.Canceled, result.Outcome);
		Assert.AreEqual(readsBeforeReload, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task Reload_CleanReadFailure_ReportsReadFailedAndKeepsTracking()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromException<FileReadResult>(new IOException("The file could not be read.")));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReadFailed, result.Failure!.Code);
		Assert.AreEqual(initial.Version, result.Snapshot!.Version);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWithUndecodableBytes_ReportsInvalidEncoding()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// 0xC3 followed by 0x28 is never valid UTF-8; the clean reload path decodes raw bytes exactly
		// like the open and conflict-resolution paths and must classify the failure as an encoding
		// problem instead of a generic read failure.
		fileSystem.ReadResults.Enqueue(
			Task.FromResult(
				FileReadResult.FromBytes(
					new FileStamp(Exists: true, Length: 2, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "bytes"),
					new ReadOnlyMemory<byte>([0xC3, 0x28])
				)
			)
		);

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure!.Code);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Reload_PermissionFailure_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromException<FileReadResult>(new UnauthorizedAccessException("The file could not be read.")));

		// A permission failure is a property of the path, not of the read: the clean reload reports
		// AccessDenied so a host can tell an unfixable permission problem from a transient read failure.
		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
	}

	[TestMethod]
	public async Task Reload_CleanDocumentWithBytesWithoutABom_DecodesWithTheNoBomEncodingOfTheDocument()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		var utf16Options = new DocumentOpenOptions { NoBomEncodings = [TextEncoding.Utf16LittleEndian], NewFileFormat = s_defaultFormat };
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), utf16Options, TestContext.CancellationToken)).Snapshot!;

		// "ab" as UTF-16 little endian without a byte-order mark: the document's own no-BOM encoding decodes it, where UTF-8 reads four characters.
		fileSystem.ReadResults.Enqueue(
			Task.FromResult(
				FileReadResult.FromBytes(
					new FileStamp(Exists: true, Length: 4, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "bytes"),
					new ReadOnlyMemory<byte>([0x61, 0x00, 0x62, 0x00])
				)
			)
		);

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, result.Outcome);
		Assert.AreEqual("ab", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_CleanReadThatThrowsADecoderFallback_ReportsInvalidEncoding()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		fileSystem.ReadResults.Enqueue(Task.FromException<FileReadResult>(new DecoderFallbackException("The bytes did not decode.")));

		// A file system may decode inside its read: the failure reads as an encoding problem, as it does from an open.
		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure?.Code);
	}

	[TestMethod]
	public async Task Reload_DirtyDocumentStampCaptureThatThrowsADecoderFallback_ReportsInvalidEncoding()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		fileSystem.CaptureTasks.Enqueue(Task.FromException<FileStamp>(new DecoderFallbackException("The bytes did not decode.")));

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure?.Code);
		Assert.IsTrue(result.Snapshot!.IsDirty);
	}
}
