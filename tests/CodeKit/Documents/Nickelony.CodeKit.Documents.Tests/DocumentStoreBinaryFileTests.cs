using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentStoreBinaryFileTests
{
	// "MZ" and a zero byte, as an executable starts; the bytes are valid UTF-8, so only the zero byte refuses them.
	private static readonly byte[] s_binaryBytes = [0x4D, 0x5A, 0x90, 0x00, 0x03];

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task Open_FileWithAZeroByte_FailsWithBinaryFileAndTracksNothing()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("tool.exe");

		File.WriteAllBytes(path, s_binaryBytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, DocumentOpenOptions.Default, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.BinaryFile, result.Failure!.Code);
		Assert.IsNull(result.Snapshot);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(path), out _));
		Assert.AreSequenceEqual(s_binaryBytes, File.ReadAllBytes(path));
	}

	[TestMethod]
	public async Task Open_FileWhoseZeroByteLiesPastTheProbe_OpensAsText()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("long.txt");

		byte[] bytes = new byte[8001];
		Array.Fill(bytes, (byte)'a');
		bytes[8000] = 0;

		File.WriteAllBytes(path, bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, DocumentOpenOptions.Default, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual(8001, result.Snapshot!.Content.Length);
	}

	[TestMethod]
	public async Task Open_Utf16FileWithAByteOrderMark_OpensAsText()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("wide.txt");

		File.WriteAllBytes(path, [0xFF, 0xFE, 0x61, 0x00, 0x62, 0x00]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, DocumentOpenOptions.Default, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("ab", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Open_FileWithAZeroByteWhenACandidateIsUtf16_OpensAsText()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("wide.txt");

		File.WriteAllBytes(path, [0x61, 0x00, 0x62, 0x00]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenOptions options = DocumentOpenOptions.Default with { NoBomEncodings = [TextEncoding.Utf16LittleEndian] };
		DocumentOpenResult result = await store.OpenAsync(path, options, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("ab", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_FileThatBecameBinary_FailsWithBinaryFileAndKeepsTheText()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("notes.txt");

		File.WriteAllText(path, "notes");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, DocumentOpenOptions.Default, TestContext.CancellationToken)).Snapshot!;

		File.WriteAllBytes(path, s_binaryBytes);

		DocumentReloadResult result = await store.ReloadAsync(
			new DocumentReloadRequest(new(opened.DocumentKey, opened.DocumentUri, opened.Version)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.BinaryFile, result.Failure!.Code);
		Assert.AreEqual("notes", result.Snapshot!.Content);
		Assert.AreEqual(opened.Version, result.Snapshot.Version);
	}
}
