using System.Text;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Pins the choice of the candidate encodings from the bytes of the read that an open has already made: the bytes
/// the function sees, the files it leaves alone, the failures it can cause and the candidates a document keeps.
/// </summary>
[TestClass]
public sealed class DocumentStoreEncodingSelectionTests
{
	private static readonly TextFileFormat s_newFileFormat = new(TextEncoding.Windows1252, HasBom: false, LineTerminatorStyle.Lf);

	// A host that opens ASCII-only files as Windows-1252, where a byte-order mark and non-ASCII UTF-8 text keep the default candidates.
	private static readonly Func<ReadOnlyMemory<byte>, IReadOnlyList<TextEncoding>?> s_asciiAsWindows1252 = bytes =>
		Ascii.IsValid(bytes.Span) ? [TextEncoding.Windows1252] : null;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task Open_AsciiOnlyFileWithTheHostSelector_RecordsWindows1252AfterASingleRead()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "[Language]\r\nFile=SCRIPT.DAT\r\n"u8.ToArray());

		var fileSystem = new CountingFileSystem(new LocalDocumentFileSystem());
		await using var store = new DocumentStore(fileSystem);

		DocumentOpenResult result = await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("[Language]\r\nFile=SCRIPT.DAT\r\n", result.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Windows1252, result.Snapshot.FileFormat.Encoding);
		Assert.IsFalse(result.Snapshot.FileFormat.HasBom);
		Assert.AreEqual(1, fileSystem.ReadCount, "The choice reads the bytes that the open already holds.");
	}

	[TestMethod]
	public async Task Open_WithTheHostSelector_GivesItTheBytesOfTheFile()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");
		byte[] bytes = [0xEF, 0xBB, 0xBF, 0x61, 0x62];

		File.WriteAllBytes(path, bytes);

		byte[]? seen = null;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		await store.OpenAsync(
			path,
			OptionsOf(received =>
			{
				seen = received.ToArray();
				return null;
			}),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(seen);
		Assert.AreSequenceEqual(bytes, seen);
	}

	[TestMethod]
	public async Task Open_FileWithAByteOrderMarkUnderTheHostSelector_KeepsItsEncodingAndMark()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, 0x61, 0x62]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual("ab", opened.Content);
		Assert.AreEqual(new TextFileFormat(TextEncoding.Utf8, HasBom: true, LineTerminatorStyle.None), opened.FileFormat);
	}

	[TestMethod]
	public async Task Open_FileWithAByteOrderMarkWhenTheSelectorChoosesAnotherEncoding_StillDecodesByTheMark()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, 0x63, 0x61, 0x66, 0xC3, 0xA9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(path, OptionsOf(_ => [TextEncoding.Windows1252]), TestContext.CancellationToken)
		).Snapshot!;

		Assert.AreEqual("café", opened.Content);
		Assert.AreEqual(TextEncoding.Utf8, opened.FileFormat.Encoding);
		Assert.IsTrue(opened.FileFormat.HasBom);
	}

	[TestMethod]
	public async Task Open_NonAsciiUtf8FileUnderTheHostSelector_OpensAsUtf8()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xC3, 0xA9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual("café", opened.Content);
		Assert.AreEqual(new TextFileFormat(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.None), opened.FileFormat);
	}

	[TestMethod]
	public async Task Open_NonAsciiUtf8FileWhenTheSelectorChoosesWindows1252_DecodesItAsWindows1252()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xC3, 0xA9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(path, OptionsOf(_ => [TextEncoding.Windows1252]), TestContext.CancellationToken)
		).Snapshot!;

		Assert.AreEqual("cafÃ©", opened.Content);
		Assert.AreEqual(TextEncoding.Windows1252, opened.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_SelectorThatReturnsNull_UsesTheNoBomEncodings()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		var options = new DocumentOpenOptions
		{
			NoBomEncodings = [TextEncoding.Utf8, TextEncoding.FromCodePage(1250)],
			SelectNoBomEncodings = _ => null,
		};

		DocumentSnapshot opened = (await store.OpenAsync(path, options, TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual("řěš", opened.Content);
		Assert.AreEqual(TextEncoding.FromCodePage(1250), opened.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_MissingPathWithTheHostSelector_DoesNotCallItAndUsesTheNewFileFormat()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("missing.txt");

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(
			path,
			OptionsOf(_ =>
			{
				calls++;
				return null;
			}),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual(0, calls);
		Assert.AreEqual(s_newFileFormat, result.Snapshot!.FileFormat);
	}

	[TestMethod]
	public async Task Open_ReadThatReturnsDecodedContent_DoesNotCallTheSelector()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x61]);

		int calls = 0;
		var fileSystem = new CountingFileSystem(new LocalDocumentFileSystem()) { Transform = FromContent };

		await using var store = new DocumentStore(fileSystem);

		DocumentOpenResult result = await store.OpenAsync(
			path,
			OptionsOf(_ =>
			{
				calls++;
				return null;
			}),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("decoded", result.Snapshot!.Content);
		Assert.AreEqual(0, calls);

		static FileReadResult FromContent(FileReadResult read) =>
			FileReadResult.FromContent("decoded", new TextFileFormat(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.None), read.OnDiskStamp);
	}

	[TestMethod]
	public async Task Open_SelectorThatReturnsAnInvalidList_FailsTheOpenAndTracksNothing()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x61]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		foreach (IReadOnlyList<TextEncoding> invalid in new IReadOnlyList<TextEncoding>[]
		{
			[],
			[TextEncoding.Utf8, TextEncoding.Utf8],
		})
		{
			DocumentOpenResult result = await store.OpenAsync(path, OptionsOf(_ => invalid), TestContext.CancellationToken);

			Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
			Assert.AreEqual(DocumentOperationFailureCodes.LoadFailed, result.Failure!.Code);
			Assert.IsNull(result.Snapshot);
			Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(path), out _));
		}
	}

	[TestMethod]
	public async Task Open_SelectorThatThrows_FailsTheOpenWithItsMessageAndALaterOpenSucceeds()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x61]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult failed = await store.OpenAsync(
			path,
			OptionsOf(_ => throw new InvalidOperationException("The host could not choose.")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, failed.Outcome);
		Assert.AreEqual("The host could not choose.", failed.Failure!.Message);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(path), out _));

		DocumentOpenResult again = await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, again.Outcome);
	}

	[TestMethod]
	public async Task Open_BinaryFileUnderTheHostSelector_StillFailsAsBinary()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.bin");

		File.WriteAllBytes(path, [0x61, 0x00, 0x62]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, OptionsOf(_ => [TextEncoding.Windows1252]), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.BinaryFile, result.Failure!.Code);
	}

	[TestMethod]
	public async Task Commit_AfterTheSelectorChoseWindows1252_WritesACharacterTypedLaterInThatCodePage()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot edited = store.Replace(ReplaceRequest(opened, "café")).Snapshot!;

		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreSequenceEqual<byte>([0x63, 0x61, 0x66, 0xE9], File.ReadAllBytes(path));
	}

	[TestMethod]
	public async Task Reload_AfterTheSelectorChoseWindows1252_KeepsThatEncodingForTheChangedFile()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "one"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;

		// The file changes on disk and a plain reload reads it, as a file watcher does: the chosen candidates still decode it.
		File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xE9]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("café", changed.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Windows1252, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_SelectorThatReturnsAListItLaterChanges_DoesNotChangeTheDocumentsCandidates()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "one"u8.ToArray());

		var candidates = new List<TextEncoding> { TextEncoding.Windows1252 };

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(_ => candidates), TestContext.CancellationToken)).Snapshot!;

		candidates.Clear();
		File.WriteAllBytes(path, [0x63, 0xE9]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("cé", changed.Snapshot!.Content);
	}

	private static DocumentOpenOptions OptionsOf(Func<ReadOnlyMemory<byte>, IReadOnlyList<TextEncoding>?> select) =>
		new() { SelectNoBomEncodings = select, NewFileFormat = s_newFileFormat };

	private static DocumentReplaceRequest ReplaceRequest(DocumentSnapshot snapshot, string content) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), content, snapshot.FileFormat);

	private static DocumentCommitRequest CommitRequest(DocumentSnapshot snapshot) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp);

	private static DocumentReloadRequest ReloadRequest(DocumentSnapshot snapshot) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), null);

	// Counts the reads that the store makes, and rewrites what a read returns when a test needs a file system that decodes inside its read.
	private sealed class CountingFileSystem(IDocumentFileSystem inner) : DocumentFileSystemDecorator(inner)
	{
		private int _readCount;

		public int ReadCount => _readCount;

		public Func<FileReadResult, FileReadResult>? Transform { get; init; }

		public override async Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _readCount);

			FileReadResult read = await base.ReadAsync(path, cancellationToken).ConfigureAwait(false);
			return Transform is null ? read : Transform(read);
		}
	}
}
