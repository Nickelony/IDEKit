using System.Text;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Pins the choice of the candidate encodings from the path and the bytes of a read: what the function sees, the files
/// it leaves alone, the failures it can cause, and the reads of a document that call it again.
/// </summary>
[TestClass]
public sealed class DocumentStoreEncodingSelectionTests
{
	private static readonly TextFileFormat s_newFileFormat = new(TextEncoding.Windows1252, HasBom: false, LineTerminatorStyle.Lf);

	// A host that opens ASCII-only files as Windows-1252, where a byte-order mark and non-ASCII UTF-8 text keep the default candidates.
	private static readonly Func<DocumentEncodingContext, IReadOnlyList<TextEncoding>?> s_asciiAsWindows1252 = context =>
		Ascii.IsValid(context.Bytes.Span) ? [TextEncoding.Windows1252] : null;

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
				seen = received.Bytes.ToArray();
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
		Assert.AreEqual(DocumentOperationFailureCodes.LoadFailed, failed.Failure!.Code);
		Assert.Contains("The host could not choose.", failed.Failure.Message);
		Assert.IsInstanceOfType<InvalidOperationException>(failed.Failure.Exception);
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
	public async Task Reload_AfterACommitOfACharacterTypedInTheChosenCodePageAndAnExternalAppend_ReadsBackWhatTheStoreWrote()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		// The options keep the default candidates, which hold only UTF-8, so Windows-1252 comes from the selector alone.
		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot edited = store.Replace(ReplaceRequest(opened, "café")).Snapshot!;
		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);

		// Another editor appends a line. The selector returns null for the byte 0xE9, and UTF-8 alone would reject it.
		File.AppendAllText(path, "\nmore", Encoding.ASCII);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(committed.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("café\nmore", changed.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Windows1252, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDiskAfterACommitOfACharacterTypedInTheChosenCodePage_ReadsBackWhatTheStoreWrote()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot edited = store.Replace(ReplaceRequest(opened, "café")).Snapshot!;
		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

		DocumentSnapshot dirty = store.Replace(ReplaceRequest(committed.Snapshot!, "unsaved")).Snapshot!;

		File.AppendAllText(path, "\nmore", Encoding.ASCII);

		DocumentReloadResult conflict = await store.ReloadAsync(ReloadRequest(dirty), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, conflict.Outcome);

		DocumentConflictResolutionResult resolved = await store.ResolveExternalConflictAsync(
			ResolveWithDiskRequest(dirty, conflict.ObservedOnDiskStamp!.Value),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, resolved.Outcome);
		Assert.AreEqual("café\nmore", resolved.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Open_AfterTheDocumentWasReleased_FailsWhenTheCandidatesLeaveOutTheCodePageTheSelectorChose()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		DocumentCommitResult committed = await CommitCafeInWindows1252Async(store, path, OptionsOf(s_asciiAsWindows1252));

		store.Release(new DocumentReleaseRequest(new(committed.Snapshot!.DocumentKey, committed.Snapshot.DocumentUri, committed.Snapshot.Version)));

		// The guarantee of a document that reads back what it wrote ends with the document, and the selector returns null for the byte 0xE9.
		DocumentOpenResult reopened = await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, reopened.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, reopened.Failure!.Code);
	}

	[TestMethod]
	public async Task Open_AfterTheDocumentWasReleased_ReadsTheCodePageOfTheSelectorWhenTheCandidatesNameIt()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenOptions options = OptionsOf(s_asciiAsWindows1252) with { NoBomEncodings = [TextEncoding.Utf8, TextEncoding.Windows1252] };
		DocumentCommitResult committed = await CommitCafeInWindows1252Async(store, path, options);

		store.Release(new DocumentReleaseRequest(new(committed.Snapshot!.DocumentKey, committed.Snapshot.DocumentUri, committed.Snapshot.Version)));

		DocumentOpenResult reopened = await store.OpenAsync(path, options, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, reopened.Outcome);
		Assert.AreEqual("café", reopened.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Windows1252, reopened.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_SelectorOfAPathRule_ReceivesTheDocumentUriOfEachFile()
	{
		using var temp = new TemporaryFolder();
		string script = temp.GetFilePath("level.txt");
		string lua = temp.GetFilePath("level.lua");

		File.WriteAllBytes(script, "name"u8.ToArray());
		File.WriteAllBytes(lua, "name"u8.ToArray());

		var seen = new List<DocumentUri>();

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		// An ASCII-only game script opens as Windows-1252, whereas a Lua file does not.
		DocumentOpenOptions options = OptionsOf(context =>
		{
			seen.Add(context.DocumentUri);

			return context.DocumentUri.GetFilePath().EndsWith(".lua", StringComparison.OrdinalIgnoreCase) ? null : [TextEncoding.Windows1252];
		});

		DocumentSnapshot openedScript = (await store.OpenAsync(script, options, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot openedLua = (await store.OpenAsync(lua, options, TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual(TextEncoding.Windows1252, openedScript.FileFormat.Encoding);
		Assert.AreEqual(TextEncoding.Utf8, openedLua.FileFormat.Encoding);
		Assert.AreEqual(2, seen.Count);
		Assert.AreEqual(TestDocumentUris.Of(script), seen[0]);
		Assert.AreEqual(TestDocumentUris.Of(lua), seen[1]);
	}

	[TestMethod]
	public async Task Reload_WhenTheSelectorKeepsChoosingWindows1252_DecodesTheChangedFileWithIt()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "one"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(path, OptionsOf(_ => [TextEncoding.Windows1252]), TestContext.CancellationToken)
		).Snapshot!;

		// The file changes on disk and a plain reload reads it, as a file watcher does.
		File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xE9]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("café", changed.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Windows1252, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Reload_FileRewrittenAsUtf8AfterTheSelectorChoseWindows1252_DecodesTheNewBytesAsUtf8()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual(TextEncoding.Windows1252, opened.FileFormat.Encoding);

		// A checkout rewrites the file as UTF-8 with a character outside ASCII, whose two bytes Windows-1252 would also accept.
		File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xC3, 0xA9]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("café", changed.Snapshot!.Content);
		Assert.AreEqual(new TextFileFormat(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.None), changed.Snapshot.FileFormat);
	}

	[TestMethod]
	public async Task Reload_SelectorThatReturnsNull_UsesTheNoBomEncodingsOfTheOpenOptions()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "one"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		var options = new DocumentOpenOptions
		{
			NoBomEncodings = [TextEncoding.Utf8, TextEncoding.FromCodePage(1250)],
			SelectNoBomEncodings = s_asciiAsWindows1252,
		};

		DocumentSnapshot opened = (await store.OpenAsync(path, options, TestContext.CancellationToken)).Snapshot!;

		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("řěš", changed.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.FromCodePage(1250), changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Reload_UnchangedFile_DoesNotCallTheSelectorAgain()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "one"u8.ToArray());

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(
				path,
				OptionsOf(context =>
				{
					calls++;
					return s_asciiAsWindows1252(context);
				}),
				TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentReloadResult same = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, same.Outcome);
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task Reload_WithAnEncoding_EndsTheUseOfTheSelectorForLaterReloads()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "one"u8.ToArray());

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(
				path,
				OptionsOf(context =>
				{
					calls++;
					return s_asciiAsWindows1252(context);
				}),
				TestContext.CancellationToken
			)
		).Snapshot!;

		TextEncoding windows1250 = TextEncoding.FromCodePage(1250);

		DocumentReloadResult requested = await store.ReloadAsync(ReloadRequest(opened, windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, requested.Outcome);
		Assert.AreEqual(windows1250, requested.Snapshot!.FileFormat.Encoding);

		// The user's choice stays for a watcher reload, whose bytes the selector would have sent to the fallback list.
		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(requested.Snapshot), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("řěš", changed.Snapshot!.Content);
		Assert.AreEqual(windows1250, changed.Snapshot.FileFormat.Encoding);
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task Commit_InAnotherEncodingThanTheDocumentDecodedWith_EndsTheUseOfTheSelectorForLaterReloads()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(
				path,
				OptionsOf(context =>
				{
					calls++;
					return s_asciiAsWindows1252(context);
				}),
				TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentSnapshot asUtf8 = store.Replace(
				new(new(opened.DocumentKey, opened.DocumentUri, opened.Version), "café", opened.FileFormat with { Encoding = TextEncoding.Utf8 })
			)
			.Snapshot!;

		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(asUtf8), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);

		// An ASCII-only rewrite is what the selector would turn into Windows-1252, and the commit made UTF-8 the only candidate.
		File.WriteAllBytes(path, "plain"u8.ToArray());

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(committed.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual(TextEncoding.Utf8, changed.Snapshot!.FileFormat.Encoding);
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDiskAfterAnUtf8Rewrite_RunsTheSelectorAgainAndDecodesTheNewBytesAsUtf8()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot dirty = store.Replace(ReplaceRequest(opened, "unsaved")).Snapshot!;

		File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xC3, 0xA9]);

		DocumentReloadResult conflict = await store.ReloadAsync(ReloadRequest(dirty), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, conflict.Outcome);

		DocumentConflictResolutionResult resolved = await store.ResolveExternalConflictAsync(
			ResolveWithDiskRequest(dirty, conflict.ObservedOnDiskStamp!.Value),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, resolved.Outcome);
		Assert.AreEqual("café", resolved.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Utf8, resolved.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_UseDiskAfterAnAsciiRewrite_KeepsTheChosenWindows1252ForALaterSave()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(s_asciiAsWindows1252), TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot dirty = store.Replace(ReplaceRequest(opened, "unsaved")).Snapshot!;

		File.WriteAllBytes(path, "other"u8.ToArray());

		DocumentReloadResult conflict = await store.ReloadAsync(ReloadRequest(dirty), TestContext.CancellationToken);

		DocumentConflictResolutionResult resolved = await store.ResolveExternalConflictAsync(
			ResolveWithDiskRequest(dirty, conflict.ObservedOnDiskStamp!.Value),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, resolved.Outcome);
		Assert.AreEqual("other", resolved.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Windows1252, resolved.Snapshot.FileFormat.Encoding);

		DocumentSnapshot edited = store.Replace(ReplaceRequest(resolved.Snapshot, "café")).Snapshot!;
		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreSequenceEqual<byte>([0x63, 0x61, 0x66, 0xE9], File.ReadAllBytes(path));
	}

	[TestMethod]
	public async Task ResolveExternalConflict_SelectorThatThrows_ReportsReadFailedAndKeepsTheDocument()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(
				path,
				OptionsOf(context => ++calls == 1 ? s_asciiAsWindows1252(context) : throw new InvalidOperationException("No choice.")),
				TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentSnapshot dirty = store.Replace(ReplaceRequest(opened, "unsaved")).Snapshot!;

		File.WriteAllBytes(path, "other"u8.ToArray());

		DocumentReloadResult conflict = await store.ReloadAsync(ReloadRequest(dirty), TestContext.CancellationToken);

		DocumentConflictResolutionResult resolved = await store.ResolveExternalConflictAsync(
			ResolveWithDiskRequest(dirty, conflict.ObservedOnDiskStamp!.Value),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ReadFailed, resolved.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReadFailed, resolved.Failure!.Code);
		Assert.AreEqual("unsaved", resolved.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_SelectorThatThrowsAnAccessError_ReportsReadFailedNotAccessDeniedAndKeepsTheText()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(
				path,
				OptionsOf(context => ++calls == 1 ? s_asciiAsWindows1252(context) : throw new UnauthorizedAccessException("The sidecar is locked.")),
				TestContext.CancellationToken
			)
		).Snapshot!;

		File.WriteAllBytes(path, "other"u8.ToArray());

		DocumentReloadResult failed = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, failed.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReadFailed, failed.Failure!.Code);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(failed.Failure.Exception);
		Assert.AreEqual("name", failed.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Open_SelectorThatThrowsAnAccessError_ReportsLoadFailedNotAccessDenied()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x61]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(
			path,
			OptionsOf(_ => throw new UnauthorizedAccessException("The sidecar is locked.")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.LoadFailed, result.Failure!.Code);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(path), out _));
	}

	[TestMethod]
	public async Task Open_SelectorThatThrowsADecoderError_ReportsLoadFailedNotInvalidEncoding()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x61]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(
			path,
			OptionsOf(_ => throw new DecoderFallbackException("The sidecar is not text.")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.LoadFailed, result.Failure!.Code);
	}

	[TestMethod]
	public async Task Open_SelectorThatCancels_CancelsTheOpenAndTracksNothing()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, [0x61]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(
			path,
			OptionsOf(_ => throw new OperationCanceledException()),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.Failure);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(path), out _));
	}

	[TestMethod]
	public async Task Reload_SelectorThatCancels_CancelsTheReloadAndKeepsTheText()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(
				path,
				OptionsOf(context => ++calls == 1 ? s_asciiAsWindows1252(context) : throw new OperationCanceledException()),
				TestContext.CancellationToken
			)
		).Snapshot!;

		File.WriteAllBytes(path, "other"u8.ToArray());

		DocumentReloadResult canceled = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Canceled, canceled.Outcome);
		Assert.AreEqual("name", canceled.Snapshot!.Content);
	}

	[TestMethod]
	public async Task ResolveExternalConflict_SelectorThatCancels_CancelsTheResolutionAndKeepsTheDocument()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("script.txt");

		File.WriteAllBytes(path, "name"u8.ToArray());

		int calls = 0;

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(
				path,
				OptionsOf(context => ++calls == 1 ? s_asciiAsWindows1252(context) : throw new OperationCanceledException()),
				TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentSnapshot dirty = store.Replace(ReplaceRequest(opened, "unsaved")).Snapshot!;

		File.WriteAllBytes(path, "other"u8.ToArray());

		DocumentReloadResult conflict = await store.ReloadAsync(ReloadRequest(dirty), TestContext.CancellationToken);

		DocumentConflictResolutionResult resolved = await store.ResolveExternalConflictAsync(
			ResolveWithDiskRequest(dirty, conflict.ObservedOnDiskStamp!.Value),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.Canceled, resolved.Outcome);
		Assert.AreEqual("unsaved", resolved.Snapshot!.Content);
	}

	// An ASCII script opens as Windows-1252 through the selector, and the typed character is committed as the byte 0xE9.
	private async Task<DocumentCommitResult> CommitCafeInWindows1252Async(DocumentStore store, string path, DocumentOpenOptions options)
	{
		File.WriteAllBytes(path, "name"u8.ToArray());

		DocumentSnapshot opened = (await store.OpenAsync(path, options, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot edited = store.Replace(ReplaceRequest(opened, "café")).Snapshot!;
		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);

		return committed;
	}

	private static DocumentOpenOptions OptionsOf(Func<DocumentEncodingContext, IReadOnlyList<TextEncoding>?> select) =>
		new() { SelectNoBomEncodings = select, NewFileFormat = s_newFileFormat };

	private static DocumentReplaceRequest ReplaceRequest(DocumentSnapshot snapshot, string content) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), content, snapshot.FileFormat);

	private static DocumentCommitRequest CommitRequest(DocumentSnapshot snapshot) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp);

	private static DocumentReloadRequest ReloadRequest(DocumentSnapshot snapshot, TextEncoding? encoding = null) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), encoding);

	private static DocumentConflictResolutionRequest ResolveWithDiskRequest(DocumentSnapshot snapshot, FileStamp observed) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), observed, DocumentConflictResolutionMode.ResolveWithDisk);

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
