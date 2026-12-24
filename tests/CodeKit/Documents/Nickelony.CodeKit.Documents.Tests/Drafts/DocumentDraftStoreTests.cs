using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentDraftStoreTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task WriteAsync_ThenReadAll_RoundTripsTheTextTheFormatAndTheBaseStamp()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("notes.txt");

		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A]);

		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		var windows1250 = TextEncoding.FromCodePage(1250);

		DocumentOpenOptions options = DocumentOpenOptions.Default with { NoBomEncodings = [windows1250] };
		DocumentSnapshot opened = (await documents.OpenAsync(path, options, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat crlf = opened.FileFormat with { LineTerminatorStyle = LineTerminatorStyle.CrLf };
		DocumentSnapshot typed = documents.Replace(new DocumentReplaceRequest(opened.Identity, "typed\r\ntext", crlf)).Snapshot!;

		var drafts = new DocumentDraftStore(documents, Path.Combine(temp.Path, "drafts"));

		DocumentDraftResult written = await drafts.WriteAsync(typed, TestContext.CancellationToken);
		DocumentDraftReadResult read = await drafts.ReadAllAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Written, written.Outcome);
		Assert.IsEmpty(read.UnreadableFilePaths);

		DocumentDraft draft = read.Drafts.Single();

		Assert.AreEqual(typed.DocumentUri, draft.DocumentUri);
		Assert.AreEqual("typed\r\ntext", draft.Content);
		Assert.AreEqual(new TextFileFormat(windows1250, false, LineTerminatorStyle.CrLf), draft.FileFormat);
		Assert.AreEqual(opened.OnDiskStamp, draft.BaseStamp);
		Assert.IsFalse(draft.IsUntitled);
	}

	[TestMethod]
	public async Task WriteAsync_ADocumentTwice_KeepsOneDraftWithTheNewerText()
	{
		using var temp = new TemporaryFolder();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot first = documents.CreateUntitled("one").Snapshot!;
		DocumentSnapshot second = documents.Replace(new DocumentReplaceRequest(first.Identity, "two", first.FileFormat)).Snapshot!;

		var drafts = new DocumentDraftStore(documents, temp.Path);

		await drafts.WriteAsync(first, TestContext.CancellationToken);
		await drafts.WriteAsync(second, TestContext.CancellationToken);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.AreEqual("two", draft.Content);
		Assert.IsTrue(draft.IsUntitled);
		Assert.AreEqual(FileStamp.Missing, draft.BaseStamp);
	}

	[TestMethod]
	public async Task DeleteAsync_RemovesTheDraftAndSucceedsWhenThereIsNone()
	{
		using var temp = new TemporaryFolder();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot snapshot = documents.CreateUntitled("text").Snapshot!;
		var drafts = new DocumentDraftStore(documents, temp.Path);

		await drafts.WriteAsync(snapshot, TestContext.CancellationToken);

		DocumentDraftResult first = await drafts.DeleteAsync(snapshot.DocumentUri, TestContext.CancellationToken);
		DocumentDraftResult again = await drafts.DeleteAsync(snapshot.DocumentUri, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Deleted, first.Outcome);
		Assert.AreEqual(DocumentDraftOutcome.Deleted, again.Outcome);
		Assert.IsEmpty((await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task DeleteAsync_AbsentFolder_HasNothingToDelete()
	{
		using var temp = new TemporaryFolder();
		var drafts = new DocumentDraftStore(new OptionsReader(), Path.Combine(temp.Path, "never-created"));

		DocumentDraftResult result = await drafts.DeleteAsync(TestDocumentUris.NonFile, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Deleted, result.Outcome);
		Assert.IsFalse(Directory.Exists(Path.Combine(temp.Path, "never-created")));
	}

	[TestMethod]
	public async Task ReadAllAsync_AbsentFolder_HoldsNoDraft()
	{
		using var temp = new TemporaryFolder();
		var drafts = new DocumentDraftStore(new OptionsReader(), Path.Combine(temp.Path, "never-created"));

		DocumentDraftReadResult read = await drafts.ReadAllAsync(TestContext.CancellationToken);

		Assert.IsEmpty(read.Drafts);
		Assert.IsEmpty(read.UnreadableFilePaths);
	}

	[TestMethod]
	public async Task ReadAllAsync_FileThatDoesNotParse_IsReportedAndLeftInPlace()
	{
		using var temp = new TemporaryFolder();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		var drafts = new DocumentDraftStore(documents, temp.Path);

		await drafts.WriteAsync(documents.CreateUntitled("good").Snapshot!, TestContext.CancellationToken);

		string broken = Path.Combine(temp.Path, "broken.draft.json");
		File.WriteAllText(broken, "{ not json");

		File.WriteAllText(Path.Combine(temp.Path, ".left-by-a-crash.tmp"), "half a draft");

		DocumentDraftReadResult read = await drafts.ReadAllAsync(TestContext.CancellationToken);

		Assert.AreEqual("good", read.Drafts.Single().Content);
		Assert.AreSequenceEqual([broken], read.UnreadableFilePaths);
		Assert.IsTrue(File.Exists(broken));
	}

	[TestMethod]
	public async Task WriteAsync_PublishThatFails_KeepsThePreviousDraftComplete()
	{
		using var temp = new TemporaryFolder();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot first = documents.CreateUntitled("kept").Snapshot!;
		DocumentSnapshot second = documents.Replace(new DocumentReplaceRequest(first.Identity, "lost", first.FileFormat)).Snapshot!;

		await new DocumentDraftStore(documents, temp.Path).WriteAsync(first, TestContext.CancellationToken);

		AtomicFilePrimitives failing = AtomicFilePrimitives.Default with
		{
			ReplaceFile = static (_, _, _) => throw new IOException("The disk went away."),
			MoveFile = static (_, _) => throw new IOException("The disk went away."),
		};

		var drafts = new DocumentDraftStore(documents, temp.Path, new AtomicFileWriter(failing));

		DocumentDraftResult result = await drafts.WriteAsync(second, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Failed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.WriteFailed, result.Failure!.Code);
		Assert.AreEqual("kept", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task WriteAsync_FolderPathThatIsAFile_FailsWithWriteFailed()
	{
		using var temp = new TemporaryFolder();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		string blocker = temp.GetFilePath("drafts");
		File.WriteAllText(blocker, "a file, not a folder");

		var drafts = new DocumentDraftStore(documents, blocker);

		DocumentDraftResult result = await drafts.WriteAsync(documents.CreateUntitled("text").Snapshot!, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Failed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.WriteFailed, result.Failure!.Code);
	}

	[TestMethod]
	public void Constructor_RelativeOrBlankFolder_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new DocumentDraftStore(new OptionsReader(), "drafts"));
		Assert.ThrowsExactly<ArgumentException>(() => new DocumentDraftStore(new OptionsReader(), " "));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentDraftStore(new OptionsReader(), null!));
	}

	[TestMethod]
	public void Constructor_NullDocuments_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentDraftStore(null!, Path.GetTempPath()));

	[TestMethod]
	public async Task WriteAsync_ASpellingThatTheIdentityPolicyTreatsAsTheSameDocument_ReplacesTheDraftAndDeleteFindsIt()
	{
		using var temp = new TemporaryFolder();
		var caseInsensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } };
		var drafts = new DocumentDraftStore(new OptionsReader(caseInsensitive), temp.GetFilePath("drafts"));

		DocumentUri lower = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));
		DocumentUri upper = TestDocumentUris.Of(temp.GetFilePath("NOTES.TXT"));

		await drafts.WriteAsync(TestSnapshots.Create(lower, "first"), TestContext.CancellationToken);
		await drafts.WriteAsync(TestSnapshots.Create(upper, "second"), TestContext.CancellationToken);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		// One file holds the newer text, and the draft keeps the URI as the last write had it.
		Assert.AreEqual("second", draft.Content);
		Assert.AreEqual(upper.ToString(), draft.DocumentUri.ToString());

		DocumentDraftResult deleted = await drafts.DeleteAsync(lower, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Deleted, deleted.Outcome);
		Assert.IsEmpty((await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task WriteAsync_ASpellingThatTheIdentityPolicyKeepsApart_KeepsASeparateDraft()
	{
		using var temp = new TemporaryFolder();
		var caseSensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive } };
		var drafts = new DocumentDraftStore(new OptionsReader(caseSensitive), temp.GetFilePath("drafts"));

		await drafts.WriteAsync(TestSnapshots.Create(TestDocumentUris.Of(temp.GetFilePath("notes.txt")), "first"), TestContext.CancellationToken);
		await drafts.WriteAsync(TestSnapshots.Create(TestDocumentUris.Of(temp.GetFilePath("NOTES.TXT")), "second"), TestContext.CancellationToken);

		Assert.HasCount(2, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task WriteAsync_ADocumentWithoutAFile_IsNamedForItsOrdinalUri()
	{
		using var temp = new TemporaryFolder();
		var drafts = new DocumentDraftStore(new OptionsReader(), temp.Path);

		DocumentUri first = DocumentUri.Untitled("Untitled-1");
		DocumentUri second = DocumentUri.Untitled("untitled-1");

		await drafts.WriteAsync(TestSnapshots.Create(first, "one"), TestContext.CancellationToken);
		await drafts.WriteAsync(TestSnapshots.Create(second, "two"), TestContext.CancellationToken);

		Assert.HasCount(2, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task DeleteAsync_ADraftUnderTheNameAnEarlierVersionGaveIt_IsRemovedToo()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var drafts = new DocumentDraftStore(new OptionsReader(), folder);
		DocumentUri uri = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));

		await WriteEarlierVersionDraftAsync(temp, folder, uri, "typed before the upgrade");

		Assert.IsTrue(File.Exists(Path.Combine(folder, LegacyFileName(uri))));
		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		DocumentDraftResult deleted = await drafts.DeleteAsync(uri, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Deleted, deleted.Outcome);
		Assert.IsEmpty(Directory.EnumerateFiles(folder));
		Assert.IsEmpty((await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task WriteAsync_AfterTheUpgrade_ReplacesTheDraftAnEarlierVersionWrote()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var drafts = new DocumentDraftStore(new OptionsReader(), folder);
		DocumentUri uri = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));

		await WriteEarlierVersionDraftAsync(temp, folder, uri, "typed before the upgrade");
		await drafts.WriteAsync(TestSnapshots.Create(uri, "typed after the upgrade"), TestContext.CancellationToken);

		Assert.IsFalse(File.Exists(Path.Combine(folder, LegacyFileName(uri))));

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.AreEqual("typed after the upgrade", draft.Content);
		Assert.HasCount(1, Directory.EnumerateFiles(folder).ToList());
	}

	[TestMethod]
	public async Task ReadAllAsync_BothNamesHoldADraftOfOneDocument_ReturnsOnlyTheOneUnderTheCurrentName()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var drafts = new DocumentDraftStore(new OptionsReader(), folder);
		DocumentUri uri = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));

		// The earlier file stays beside the new one, as it does when the cleanup after a write could not remove it.
		await WriteDraftFileAsync(drafts, uri, "typed after the upgrade", TestContext.CancellationToken);
		await WriteEarlierVersionDraftAsync(temp, folder, uri, "typed before the upgrade");

		Assert.HasCount(2, Directory.EnumerateFiles(folder).ToList());

		DocumentDraftReadResult read = await drafts.ReadAllAsync(TestContext.CancellationToken);

		Assert.IsEmpty(read.UnreadableFilePaths);
		Assert.AreEqual("typed after the upgrade", read.Drafts.Single().Content);
	}

	[TestMethod]
	public async Task ReadAllAsync_OnlyADraftUnderTheEarlierName_IsStillReturned()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var drafts = new DocumentDraftStore(new OptionsReader(), folder);
		DocumentUri uri = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));

		await WriteEarlierVersionDraftAsync(temp, folder, uri, "typed before the upgrade");

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.AreEqual("typed before the upgrade", draft.Content);
		Assert.AreEqual(uri.ToString(), draft.DocumentUri.ToString());
	}

	[TestMethod]
	public async Task WriteAsync_AfterReadAll_RemovesTheEarlierNamedDraftOfAnotherSpellingOfTheDocument()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var caseInsensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } };
		var drafts = new DocumentDraftStore(new OptionsReader(caseInsensitive), folder);

		DocumentUri earlier = TestDocumentUris.Of(temp.GetFilePath("NOTES.TXT"));
		DocumentUri restored = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));

		await WriteEarlierVersionDraftAsync(temp, folder, earlier, "typed before the upgrade");

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		await WriteDraftFileAsync(drafts, restored, "typed after the upgrade", TestContext.CancellationToken);

		Assert.IsFalse(File.Exists(Path.Combine(folder, LegacyFileName(earlier))));

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.AreEqual("typed after the upgrade", draft.Content);
		Assert.AreEqual(restored.ToString(), draft.DocumentUri.ToString());
		Assert.HasCount(1, Directory.EnumerateFiles(folder).ToList());
	}

	[TestMethod]
	public async Task DeleteAsync_AfterReadAll_LeavesNoEarlierNamedDraftOfAnotherSpellingToReturn()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var caseInsensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } };
		var drafts = new DocumentDraftStore(new OptionsReader(caseInsensitive), folder);

		DocumentUri earlier = TestDocumentUris.Of(temp.GetFilePath("NOTES.TXT"));
		DocumentUri restored = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));

		await WriteEarlierVersionDraftAsync(temp, folder, earlier, "typed before the upgrade");

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		await WriteDraftFileAsync(drafts, restored, "typed after the upgrade", TestContext.CancellationToken);

		DocumentDraftResult deleted = await drafts.DeleteAsync(restored, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Deleted, deleted.Outcome);
		Assert.IsEmpty(Directory.EnumerateFiles(folder));
		Assert.IsEmpty((await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task DeleteAsync_AfterReadAllWithoutAWrite_RemovesTheEarlierNamedDraftOfAnotherSpelling()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var caseInsensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } };
		var drafts = new DocumentDraftStore(new OptionsReader(caseInsensitive), folder);

		await WriteEarlierVersionDraftAsync(temp, folder, TestDocumentUris.Of(temp.GetFilePath("NOTES.TXT")), "typed before the upgrade");

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		DocumentDraftResult deleted = await drafts.DeleteAsync(TestDocumentUris.Of(temp.GetFilePath("notes.txt")), TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Deleted, deleted.Outcome);
		Assert.IsEmpty(Directory.EnumerateFiles(folder));
	}

	[TestMethod]
	public async Task WriteAsync_AfterReadAll_LeavesTheEarlierNamedDraftOfAnotherDocument()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var drafts = new DocumentDraftStore(new OptionsReader(), folder);

		DocumentUri first = TestDocumentUris.Of(temp.GetFilePath("first.txt"));
		DocumentUri second = TestDocumentUris.Of(temp.GetFilePath("second.txt"));

		await WriteEarlierVersionDraftAsync(temp, folder, first, "first typed before the upgrade");
		await WriteEarlierVersionDraftAsync(temp, folder, second, "second typed before the upgrade");

		Assert.HasCount(2, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		await WriteDraftFileAsync(drafts, first, "first typed after the upgrade", TestContext.CancellationToken);

		Assert.IsFalse(File.Exists(Path.Combine(folder, LegacyFileName(first))));
		Assert.IsTrue(File.Exists(Path.Combine(folder, LegacyFileName(second))));

		await drafts.DeleteAsync(first, TestContext.CancellationToken);

		DocumentDraft remaining = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.AreEqual("second typed before the upgrade", remaining.Content);
	}

	[TestMethod]
	public async Task WriteAsync_AfterReadAll_LeavesAFileUnderTheCurrentNameOfAnotherPolicy()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var caseInsensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } };
		var caseSensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive } };

		// The upper spelling is all upper case, so its key under the case-sensitive policy is the folded key of the lower one.
		string root = Path.GetPathRoot(temp.Path) ?? Path.DirectorySeparatorChar.ToString();

		DocumentUri lower = TestDocumentUris.Of(Path.Combine(root, "S", "foo.lua"));
		DocumentUri upper = TestDocumentUris.Of(Path.Combine(root, "S", "FOO.LUA"));

		// A run under the case-insensitive policy names the draft of the lower spelling for the folded key.
		await WriteDraftFileAsync(new DocumentDraftStore(new OptionsReader(caseInsensitive), folder), lower, "typed under the other policy", TestContext.CancellationToken);

		var drafts = new DocumentDraftStore(new OptionsReader(caseSensitive), folder);

		await drafts.ReadAllAsync(TestContext.CancellationToken);

		// The upper spelling, a document of its own now, writes under the name that the file already has.
		await WriteDraftFileAsync(drafts, upper, "typed in this run", TestContext.CancellationToken);
		await WriteDraftFileAsync(drafts, lower, "typed in this run too", TestContext.CancellationToken);

		Assert.HasCount(2, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
		Assert.HasCount(2, Directory.EnumerateFiles(folder).ToList());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task DeleteAsync_AnEarlierNamedDraftThatCannotBeRemoved_IsRetriedByTheNextDelete()
	{
		using var temp = new TemporaryFolder();
		string folder = temp.GetFilePath("drafts");
		var caseInsensitive = new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } };
		var drafts = new DocumentDraftStore(new OptionsReader(caseInsensitive), folder);

		DocumentUri earlier = TestDocumentUris.Of(temp.GetFilePath("NOTES.TXT"));
		DocumentUri other = TestDocumentUris.Of(temp.GetFilePath("notes.txt"));

		string earlierPath = Path.Combine(folder, LegacyFileName(earlier));

		await WriteEarlierVersionDraftAsync(temp, folder, earlier, "typed before the upgrade");

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		using (new FileStream(earlierPath, FileMode.Open, FileAccess.Read, FileShare.None))
		{
			DocumentDraftResult blocked = await drafts.DeleteAsync(other, TestContext.CancellationToken);

			Assert.AreEqual(DocumentDraftOutcome.Deleted, blocked.Outcome);
			Assert.IsTrue(File.Exists(earlierPath));
		}

		await drafts.DeleteAsync(other, TestContext.CancellationToken);

		Assert.IsFalse(File.Exists(earlierPath));
	}

	// Writes the draft the way an earlier version named it: for a hash of the URI text as given.
	private async Task WriteEarlierVersionDraftAsync(TemporaryFolder temp, string folder, DocumentUri uri, string text)
	{
		string staging = temp.GetFilePath("staging");

		await WriteDraftFileAsync(new DocumentDraftStore(new OptionsReader(), staging), uri, text, TestContext.CancellationToken);

		Directory.CreateDirectory(folder);
		File.Move(Directory.EnumerateFiles(staging).Single(), Path.Combine(folder, LegacyFileName(uri)));
		Directory.Delete(staging);
	}

	private static async Task WriteDraftFileAsync(DocumentDraftStore drafts, DocumentUri uri, string text, CancellationToken cancellationToken)
	{
		DocumentDraftResult written = await drafts.WriteAsync(TestSnapshots.Create(uri, text), cancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Written, written.Outcome);
	}

	private static string LegacyFileName(DocumentUri uri) =>
		Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.ToString())))[..32] + ".draft.json";

	// Answers only the options, which is all the draft store asks of the documents it serves.
	private sealed class OptionsReader(DocumentStoreOptions? options = null) : IDocumentReader
	{
		public DocumentStoreOptions Options => options ?? DocumentStoreOptions.Default;

		public IReadOnlyList<DocumentSnapshot> GetSnapshots() => [];

		public IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderFolder(string? folderPath) => [];

		public bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
		{
			snapshot = null;
			return false;
		}

		public bool TryGetSnapshot(DocumentKey documentKey, [NotNullWhen(true)] out DocumentSnapshot? snapshot) =>
			throw new NotSupportedException();
	}
}
