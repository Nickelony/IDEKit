using System.Globalization;
using System.Reflection;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentStoreEncodingTests
{
	private static readonly TextFileFormat s_newFileFormat = new(TextEncoding.Utf8, false, LineTerminatorStyle.Lf);

	// The Czech letters U+0159 U+011B U+0161 in Windows-1250, whose first byte is invalid UTF-8, and the Japanese word U+65E5 U+672C U+8A9E in Shift-JIS.
	private static readonly byte[] s_windows1250Bytes = [0xF8, 0xEC, 0x9A];
	private static readonly byte[] s_shiftJisBytes = [0x93, 0xFA, 0x96, 0x7B, 0x8C, 0xEA];

	private static TextEncoding Windows1250 => TextEncoding.FromCodePage(1250);

	private static TextEncoding ShiftJis => TextEncoding.FromCodePage(932);

	// No provider serves this code page, so the process cannot resolve it whichever providers the test assembly registered. Only an internal
	// constructor of the encoding names a code page without resolving it, so the test reaches it by reflection.
	private static TextEncoding Unresolvable { get; } =
		(TextEncoding)typeof(TextEncoding).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, [typeof(int)])!.Invoke([4242]);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task Open_FileInWindows1250_DecodesThroughTheCandidateListAndRecordsTheEncoding()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("\u0159\u011B\u0161", result.Snapshot!.Content);
		Assert.AreEqual(new TextFileFormat(Windows1250, false, LineTerminatorStyle.None), result.Snapshot.FileFormat);
		Assert.IsFalse(result.Snapshot.IsDirty);
	}

	[TestMethod]
	public async Task Open_FileInShiftJis_DecodesThroughTheCandidateListAndRecordsTheEncoding()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_shiftJisBytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8, ShiftJis), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("\u65E5\u672C\u8A9E", result.Snapshot!.Content);
		Assert.AreEqual(ShiftJis, result.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_FileThatTheFirstCandidateDecodes_RecordsThatCandidate()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xC3, 0xA9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8, Windows1250), TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual("caf\u00E9", opened.Content);
		Assert.AreEqual(TextEncoding.Utf8, opened.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_FileWithAByteOrderMark_IgnoresTheCandidates()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, 0x63, 0x61, 0x66, 0xC3, 0xA9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(ShiftJis, Windows1250), TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual("caf\u00E9", opened.Content);
		Assert.AreEqual(new TextFileFormat(TextEncoding.Utf8, true, LineTerminatorStyle.None), opened.FileFormat);
	}

	[TestMethod]
	public async Task Open_BytesThatNoCandidateDecodes_FailsWithInvalidEncodingAndTracksNothing()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		// Invalid UTF-8, and an odd length that UTF-16 rejects too.
		File.WriteAllBytes(path, [0xC3, 0x28, 0x41]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(
			path,
			OptionsOf(TextEncoding.Utf8, TextEncoding.Utf16LittleEndian),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure!.Code);
		Assert.IsNull(result.Snapshot);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(path), out _));
	}

	[TestMethod]
	public async Task Commit_WritesTheEncodingTheDocumentRecordedByteForByte()
	{
		(TextEncoding Encoding, byte[] Initial, string Replacement, byte[] Expected)[] cases =
		[
			(Windows1250, s_windows1250Bytes, "\u011B\u0161", [0xEC, 0x9A]),
			(ShiftJis, s_shiftJisBytes, "\u672C", [0x96, 0x7B]),
			(TextEncoding.Windows1252, [0x6E, 0x61, 0x6D, 0x65], "caf\u00E9", [0x63, 0x61, 0x66, 0xE9]),
			(TextEncoding.Utf16LittleEndian, [0x61, 0x00, 0x62, 0x00], "cd", [0x63, 0x00, 0x64, 0x00]),
			(TextEncoding.Utf16BigEndian, [0x00, 0x61, 0x00, 0x62], "cd", [0x00, 0x63, 0x00, 0x64]),
			(TextEncoding.Utf8, [0x61, 0x62], "\u00E9", [0xC3, 0xA9]),
		];

		foreach ((TextEncoding encoding, byte[] initial, string replacement, byte[] expected) in cases)
		{
			using var temp = new TemporaryDirectory();
			string path = temp.GetFilePath("strings.txt");

			File.WriteAllBytes(path, initial);

			await using var store = new DocumentStore(new LocalDocumentFileSystem());

			DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(encoding), TestContext.CancellationToken)).Snapshot!;
			DocumentSnapshot edited = store.Replace(ReplaceRequest(opened, replacement)).Snapshot!;

			DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

			Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome, encoding.DisplayName);
			Assert.AreEqual(encoding, committed.Snapshot!.FileFormat.Encoding, encoding.DisplayName);
			Assert.AreSequenceEqual(expected, File.ReadAllBytes(path));
		}
	}

	[TestMethod]
	public async Task Commit_CharacterThatTheRecordedEncodingCannotRepresent_FailsTheSaveAndLeavesTheFile()
	{
		(TextEncoding Encoding, byte[] Initial, string Unencodable)[] cases =
		[
			(Windows1250, s_windows1250Bytes, "\u0439"),
			(ShiftJis, s_shiftJisBytes, "\u00E9"),
		];

		foreach ((TextEncoding encoding, byte[] initial, string unencodable) in cases)
		{
			using var temp = new TemporaryDirectory();
			string path = temp.GetFilePath("strings.txt");

			File.WriteAllBytes(path, initial);

			await using var store = new DocumentStore(new LocalDocumentFileSystem());

			DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(encoding), TestContext.CancellationToken)).Snapshot!;
			DocumentSnapshot edited = store.Replace(ReplaceRequest(opened, unencodable)).Snapshot!;

			DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

			Assert.AreEqual(DocumentCommitOutcome.WriteFailed, committed.Outcome, encoding.DisplayName);
			Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, committed.Failure!.Code, encoding.DisplayName);
			Assert.IsTrue(committed.Snapshot!.IsDirty, encoding.DisplayName);
			Assert.AreSequenceEqual(initial, File.ReadAllBytes(path));
		}
	}

	[TestMethod]
	public async Task Reload_WithAnEncoding_DecodesTheSameBytesAgainAndRecordsIt()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Windows1252), TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual("\u00F8\u00EC\u0161", opened.Content);

		DocumentReloadResult reloaded = await store.ReloadAsync(ReloadRequest(opened, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, reloaded.Outcome);
		Assert.AreEqual("\u0159\u011B\u0161", reloaded.Snapshot!.Content);
		Assert.AreEqual(Windows1250, reloaded.Snapshot.FileFormat.Encoding);
		Assert.AreEqual(opened.Version + 1, reloaded.Snapshot.Version);
		Assert.AreEqual(opened.OnDiskStamp, reloaded.Snapshot.OnDiskStamp);
		Assert.IsFalse(reloaded.Snapshot.IsDirty);
		Assert.AreSequenceEqual(s_windows1250Bytes, File.ReadAllBytes(path));

		// The same encoding again decodes to what the document holds, so nothing changes.
		DocumentReloadResult again = await store.ReloadAsync(ReloadRequest(reloaded.Snapshot, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, again.Outcome);
		Assert.AreEqual(reloaded.Snapshot.Version, again.Snapshot!.Version);
	}

	[TestMethod]
	public async Task Reload_WithAnEncoding_StaysTheDocumentsEncodingForLaterReloads()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Windows1252), TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot reopened = (await store.ReloadAsync(ReloadRequest(opened, Windows1250), TestContext.CancellationToken)).Snapshot!;

		// The file changes on disk and a plain reload reads it, as a file watcher does: the chosen encoding still decodes it.
		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A, 0x41]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(reopened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("\u0159\u011B\u0161A", changed.Snapshot!.Content);
		Assert.AreEqual(Windows1250, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Reload_UnchangedWithAnEncoding_StillBecomesTheDocumentsEncoding()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		// The first candidate fails on the bytes, so the document already holds Windows-1250 and the reopen decodes to the same text.
		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8, Windows1250), TestContext.CancellationToken)).Snapshot!;

		DocumentReloadResult same = await store.ReloadAsync(ReloadRequest(opened, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, same.Outcome);

		// Bytes that the open candidates would read as UTF-8: the encoding that the reopen chose reads them as Windows-1250 instead.
		File.WriteAllBytes(path, [0xC3, 0xA9]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(same.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("\u0102\u00A9", changed.Snapshot!.Content);
		Assert.AreEqual(Windows1250, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Reload_AfterAReopen_FailsInsteadOfFallingBackToTheOpenCandidates()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, [0x61, 0x62, 0x63]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Windows1252), TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot reopened = (await store.ReloadAsync(ReloadRequest(opened, TextEncoding.Utf8), TestContext.CancellationToken)).Snapshot!;

		Assert.AreEqual(TextEncoding.Utf8, reopened.FileFormat.Encoding);

		// A lone 0xE9 is not UTF-8. The open candidate Windows-1252 would read it as a letter, but the user chose UTF-8 for this file.
		File.WriteAllBytes(path, [0xE9]);

		DocumentReloadResult failed = await store.ReloadAsync(ReloadRequest(reopened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, failed.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, failed.Failure!.Code);
		Assert.AreEqual("abc", failed.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Utf8, failed.Snapshot.FileFormat.Encoding);

		// Another reopen replaces the choice.
		DocumentReloadResult again = await store.ReloadAsync(ReloadRequest(failed.Snapshot, TextEncoding.Windows1252), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, again.Outcome);
		Assert.AreEqual("\u00E9", again.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_WithAnEncoding_AByteOrderMarkStillDecides()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, 0x63, 0x61, 0x66, 0xC3, 0xA9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8), TestContext.CancellationToken)).Snapshot!;

		// Decoded as Windows-1250 the bytes would read differently and the reload would report a change.
		DocumentReloadResult result = await store.ReloadAsync(ReloadRequest(opened, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, result.Outcome);
		Assert.AreEqual("caf\u00E9", result.Snapshot!.Content);
		Assert.AreEqual(new TextFileFormat(TextEncoding.Utf8, true, LineTerminatorStyle.None), result.Snapshot.FileFormat);
	}

	[TestMethod]
	public async Task Reload_WithAnEncodingThatCannotDecode_FailsAndLeavesTheDocument()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(Windows1250), TestContext.CancellationToken)).Snapshot!;

		DocumentReloadResult result = await store.ReloadAsync(ReloadRequest(opened, TextEncoding.Utf8), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure!.Code);
		Assert.AreEqual(opened.Content, result.Snapshot!.Content);
		Assert.AreEqual(opened.FileFormat, result.Snapshot.FileFormat);
		Assert.AreEqual(opened.Version, result.Snapshot.Version);
	}

	[TestMethod]
	public async Task Reload_DocumentWithUnsavedChanges_ReportsUnsavedChangesForAnEncodingWhateverTheDiskHolds()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Windows1252), TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store.Replace(ReplaceRequest(opened, "unsaved")).Snapshot!;

		// The file is unchanged: a plain reload says so, but a requested encoding is not a no-op, so it must not say Unchanged.
		DocumentReloadResult plain = await store.ReloadAsync(ReloadRequest(dirty), TestContext.CancellationToken);
		DocumentReloadResult requested = await store.ReloadAsync(ReloadRequest(dirty, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, plain.Outcome);
		Assert.AreEqual(DocumentReloadOutcome.UnsavedChanges, requested.Outcome);
		Assert.IsNull(requested.ObservedOnDiskStamp);
		Assert.AreEqual("unsaved", requested.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Windows1252, requested.Snapshot.FileFormat.Encoding);
		Assert.AreEqual(dirty.Version, requested.Snapshot.Version);

		// The file changed: a plain reload reports the conflict, and the requested encoding still reports the unsaved changes.
		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A, 0x41]);

		DocumentReloadResult conflict = await store.ReloadAsync(ReloadRequest(dirty), TestContext.CancellationToken);
		DocumentReloadResult requestedAgain = await store.ReloadAsync(ReloadRequest(dirty, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, conflict.Outcome);
		Assert.AreEqual(DocumentReloadOutcome.UnsavedChanges, requestedAgain.Outcome);
		Assert.AreEqual("unsaved", requestedAgain.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_RefusedForUnsavedChanges_LeavesTheDocumentsEncodingAlone()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Windows1252), TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store.Replace(ReplaceRequest(opened, "unsaved")).Snapshot!;

		await store.ReloadAsync(ReloadRequest(dirty, Windows1250), TestContext.CancellationToken);

		// The refused request changed nothing: after the edits are discarded, a changed file decodes with the candidates of the open.
		DocumentSnapshot discarded = store.Discard(new DocumentDiscardRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version))).Snapshot!;

		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A, 0x41]);

		DocumentReloadResult reloaded = await store.ReloadAsync(ReloadRequest(discarded), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, reloaded.Outcome);
		Assert.AreEqual(TextEncoding.Windows1252, reloaded.Snapshot!.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Reload_WithAnEncodingThatAByteOrderMarkOverrode_LeavesTheCandidatesAsTheyWere()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, 0x63, 0xC3, 0xA9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8), TestContext.CancellationToken)).Snapshot!;
		DocumentReloadResult reopened = await store.ReloadAsync(ReloadRequest(opened, Windows1250), TestContext.CancellationToken);

		// The mark decided, so nothing was read as Windows-1250 and the request is not the user's choice for this file.
		Assert.AreEqual(DocumentReloadOutcome.Unchanged, reopened.Outcome);

		File.WriteAllBytes(path, [0x63, 0xC3, 0xA9]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(reopened.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("c\u00E9", changed.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Utf8, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Commit_OfAnotherEncodingThanTheOneDecoded_MakesItTheEncodingTheFileReadsBackWith()
	{
		TextEncoding[][] candidateLists =
		[
			[TextEncoding.Utf8],
			[TextEncoding.Utf8, TextEncoding.Windows1252],
		];

		foreach (TextEncoding[] candidates in candidateLists)
		{
			using var temp = new TemporaryDirectory();
			string path = temp.GetFilePath("strings.txt");

			File.WriteAllBytes(path, "abc"u8.ToArray());

			await using var store = new DocumentStore(new LocalDocumentFileSystem());

			DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(candidates), TestContext.CancellationToken)).Snapshot!;

			DocumentSnapshot edited = store
				.Replace(
					new(
						new(opened.DocumentKey, opened.DocumentUri, opened.Version),
						"\u65E5\u672C",
						new TextFileFormat(ShiftJis, false, LineTerminatorStyle.None)
					)
				)
				.Snapshot!;

			DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

			Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
			Assert.AreSequenceEqual(new byte[] { 0x93, 0xFA, 0x96, 0x7B }, File.ReadAllBytes(path));

			// A watcher reads the host's own save, and then an external tool rewrites the file in the same encoding.
			DocumentReloadResult own = await store.ReloadAsync(ReloadRequest(committed.Snapshot!), TestContext.CancellationToken);

			Assert.AreEqual(DocumentReloadOutcome.Unchanged, own.Outcome);

			File.WriteAllBytes(path, s_shiftJisBytes);

			DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(own.Snapshot!), TestContext.CancellationToken);

			Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome, candidates.Length.ToString(CultureInfo.InvariantCulture));
			Assert.AreEqual("\u65E5\u672C\u8A9E", changed.Snapshot!.Content, candidates.Length.ToString(CultureInfo.InvariantCulture));
			Assert.AreEqual(ShiftJis, changed.Snapshot.FileFormat.Encoding, candidates.Length.ToString(CultureInfo.InvariantCulture));
		}
	}

	[TestMethod]
	public async Task SaveAs_OfAnotherEncodingThanTheOneDecoded_MakesItTheEncodingTheFileReadsBackWith()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("strings.txt");
		string destination = temp.GetFilePath("saved.txt");

		File.WriteAllBytes(path, "abc"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8), TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot edited = store
			.Replace(
				new(
					new(opened.DocumentKey, opened.DocumentUri, opened.Version),
					"\u65E5\u672C",
					new TextFileFormat(ShiftJis, false, LineTerminatorStyle.None)
				)
			)
			.Snapshot!;

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new(new(edited.DocumentKey, edited.DocumentUri, edited.Version), edited.OnDiskStamp, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome);

		File.WriteAllBytes(destination, s_shiftJisBytes);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(saved.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, changed.Outcome);
		Assert.AreEqual("\u65E5\u672C\u8A9E", changed.Snapshot!.Content);
		Assert.AreEqual(ShiftJis, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Commit_OfTheEncodingTheDocumentDecodedWith_KeepsTheCandidates()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		// A lone 0xE9 is not UTF-8, so the second candidate decodes it.
		File.WriteAllBytes(path, [0xE9]);

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (
			await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8, TextEncoding.Windows1252), TestContext.CancellationToken)
		).Snapshot!;

		Assert.AreEqual(TextEncoding.Windows1252, opened.FileFormat.Encoding);

		DocumentSnapshot edited = store.Replace(ReplaceRequest(opened, "\u00E9\u00E9")).Snapshot!;
		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);

		// The save did not change the encoding, so the detection the host configured still applies to what an external tool writes next.
		File.WriteAllBytes(path, [0xC3, 0xA9]);

		DocumentReloadResult changed = await store.ReloadAsync(ReloadRequest(committed.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual("\u00E9", changed.Snapshot!.Content);
		Assert.AreEqual(TextEncoding.Utf8, changed.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Reload_OfAFileWhoseStampIsTracked_ReportsUnchangedWithoutDecoding()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, "abc"u8.ToArray());

		var fileSystem = new TransformingFileSystem(new LocalDocumentFileSystem());
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8), TestContext.CancellationToken)).Snapshot!;

		// The same stamp, with bytes that the candidates cannot decode: nothing would be adopted, so nothing needs reading.
		fileSystem.Transform = read => FileReadResult.FromBytes(read.OnDiskStamp, new byte[] { 0xE9 });

		DocumentReloadResult result = await store.ReloadAsync(ReloadRequest(opened), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, result.Outcome);
		Assert.AreEqual("abc", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Reload_WithAnEncodingWhenTheReadReturnsDecodedContent_FailsAndWritesNothingSticky()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		var fileSystem = new TransformingFileSystem(new LocalDocumentFileSystem());
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Windows1252), TestContext.CancellationToken)).Snapshot!;

		// A host file system that decodes inside its read: the reopen has no bytes to decode with the encoding it asked for.
		fileSystem.Transform = read => FileReadResult.FromContent("decoded", opened.FileFormat, read.OnDiskStamp);

		DocumentReloadResult refused = await store.ReloadAsync(ReloadRequest(opened, Windows1250), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, refused.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.EncodingNotApplicable, refused.Failure!.Code);
		Assert.AreEqual(opened.Content, refused.Snapshot!.Content);
		Assert.AreEqual(opened.Version, refused.Snapshot.Version);

		// The refusal chose nothing: a later change reads with the candidates of the open.
		fileSystem.Transform = null;
		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A, 0x41]);

		DocumentReloadResult later = await store.ReloadAsync(ReloadRequest(refused.Snapshot), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, later.Outcome);
		Assert.AreEqual(TextEncoding.Windows1252, later.Snapshot!.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_WithACandidateTheProcessCannotResolve_FailsWithEncodingUnavailable()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, "abc"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, OptionsOf(Unresolvable), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.EncodingUnavailable, result.Failure!.Code);
		Assert.IsNull(result.Snapshot);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(path), out _));
	}

	[TestMethod]
	public async Task Reload_WithAnEncodingTheProcessCannotResolve_FailsWithEncodingUnavailableAndLeavesTheDocument()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, "abc"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8), TestContext.CancellationToken)).Snapshot!;

		DocumentReloadResult result = await store.ReloadAsync(ReloadRequest(opened, Unresolvable), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.EncodingUnavailable, result.Failure!.Code);
		Assert.AreEqual(opened.FileFormat, result.Snapshot!.FileFormat);
		Assert.AreEqual(opened.Version, result.Snapshot.Version);
	}

	[TestMethod]
	public async Task Commit_InAnEncodingTheProcessCannotResolve_FailsWithEncodingUnavailableAndLeavesTheFile()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("strings.txt");
		string destination = temp.GetFilePath("saved.txt");

		File.WriteAllBytes(path, "abc"u8.ToArray());

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, OptionsOf(TextEncoding.Utf8), TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot edited = store
			.Replace(
				new(
					new(opened.DocumentKey, opened.DocumentUri, opened.Version),
					"xyz",
					new TextFileFormat(Unresolvable, false, LineTerminatorStyle.None)
				)
			)
			.Snapshot!;

		DocumentCommitResult committed = await store.CommitAsync(CommitRequest(edited), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.WriteFailed, committed.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.EncodingUnavailable, committed.Failure!.Code);
		Assert.IsTrue(committed.Snapshot!.IsDirty);

		DocumentSaveAsResult saved = await store.SaveAsAsync(
			new(new(edited.DocumentKey, edited.DocumentUri, edited.Version), edited.OnDiskStamp, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.WriteFailed, saved.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.EncodingUnavailable, saved.Failure!.Code);
		Assert.AreSequenceEqual("abc"u8.ToArray(), File.ReadAllBytes(path));
		Assert.IsFalse(File.Exists(destination));
	}

	private static DocumentOpenOptions OptionsOf(params TextEncoding[] candidates) =>
		new() { NoBomEncodings = candidates, NewFileFormat = s_newFileFormat };

	private static DocumentReplaceRequest ReplaceRequest(DocumentSnapshot snapshot, string content) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), content, snapshot.FileFormat);

	private static DocumentCommitRequest CommitRequest(DocumentSnapshot snapshot) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp);

	private static DocumentReloadRequest ReloadRequest(DocumentSnapshot snapshot, TextEncoding? encoding = null) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), encoding);

	// Rewrites what a read returns, so a test can give the store bytes or content that its own file would not produce.
	private sealed class TransformingFileSystem(IDocumentFileSystem inner) : DocumentFileSystemDecorator(inner)
	{
		public Func<FileReadResult, FileReadResult>? Transform { get; set; }

		public override async Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
		{
			FileReadResult read = await base.ReadAsync(path, cancellationToken).ConfigureAwait(false);
			return Transform is null ? read : Transform(read);
		}
	}
}
