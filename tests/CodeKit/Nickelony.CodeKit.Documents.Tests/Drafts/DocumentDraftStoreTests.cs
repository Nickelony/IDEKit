using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentDraftStoreTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task WriteAsync_ThenReadAll_RoundTripsTheTextTheFormatAndTheBaseStamp()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("notes.txt");

		File.WriteAllBytes(path, [0xF8, 0xEC, 0x9A]);

		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		TextEncoding windows1250 = TextEncoding.FromCodePage(1250);
		DocumentOpenOptions options = DocumentOpenOptions.Default with { NoBomEncodings = [windows1250] };
		DocumentSnapshot opened = (await documents.OpenAsync(path, options, TestContext.CancellationToken)).Snapshot!;
		TextFileFormat crlf = opened.FileFormat with { LineTerminatorStyle = LineTerminatorStyle.CrLf };
		DocumentSnapshot typed = documents.Replace(new DocumentReplaceRequest(opened.Identity, "typed\r\ntext", crlf)).Snapshot!;

		var drafts = new DocumentDraftStore(Path.Combine(temp.Path, "drafts"));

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
		using var temp = new TemporaryDirectory();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot first = documents.CreateUntitled("one").Snapshot!;
		DocumentSnapshot second = documents.Replace(new DocumentReplaceRequest(first.Identity, "two", first.FileFormat)).Snapshot!;

		var drafts = new DocumentDraftStore(temp.Path);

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
		using var temp = new TemporaryDirectory();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot snapshot = documents.CreateUntitled("text").Snapshot!;
		var drafts = new DocumentDraftStore(temp.Path);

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
		using var temp = new TemporaryDirectory();
		var drafts = new DocumentDraftStore(Path.Combine(temp.Path, "never-created"));

		DocumentDraftResult result = await drafts.DeleteAsync(TestDocumentUris.NonFile, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Deleted, result.Outcome);
		Assert.IsFalse(Directory.Exists(Path.Combine(temp.Path, "never-created")));
	}

	[TestMethod]
	public async Task ReadAllAsync_AbsentFolder_HoldsNoDraft()
	{
		using var temp = new TemporaryDirectory();
		var drafts = new DocumentDraftStore(Path.Combine(temp.Path, "never-created"));

		DocumentDraftReadResult read = await drafts.ReadAllAsync(TestContext.CancellationToken);

		Assert.IsEmpty(read.Drafts);
		Assert.IsEmpty(read.UnreadableFilePaths);
	}

	[TestMethod]
	public async Task ReadAllAsync_FileThatDoesNotParse_IsReportedAndLeftInPlace()
	{
		using var temp = new TemporaryDirectory();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		var drafts = new DocumentDraftStore(temp.Path);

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
		using var temp = new TemporaryDirectory();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot first = documents.CreateUntitled("kept").Snapshot!;
		DocumentSnapshot second = documents.Replace(new DocumentReplaceRequest(first.Identity, "lost", first.FileFormat)).Snapshot!;

		await new DocumentDraftStore(temp.Path).WriteAsync(first, TestContext.CancellationToken);

		AtomicFilePrimitives failing = AtomicFilePrimitives.Default with
		{
			ReplaceFile = static (_, _, _) => throw new IOException("The disk went away."),
			MoveFile = static (_, _) => throw new IOException("The disk went away."),
		};

		var drafts = new DocumentDraftStore(temp.Path, new AtomicFileWriter(failing));

		DocumentDraftResult result = await drafts.WriteAsync(second, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Failed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.WriteFailed, result.Failure!.Code);
		Assert.AreEqual("kept", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task WriteAsync_FolderPathThatIsAFile_FailsWithWriteFailed()
	{
		using var temp = new TemporaryDirectory();
		await using var documents = new DocumentStore(new LocalDocumentFileSystem());

		string blocker = temp.GetFilePath("drafts");
		File.WriteAllText(blocker, "a file, not a folder");

		var drafts = new DocumentDraftStore(blocker);

		DocumentDraftResult result = await drafts.WriteAsync(documents.CreateUntitled("text").Snapshot!, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftOutcome.Failed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.WriteFailed, result.Failure!.Code);
	}

	[TestMethod]
	public void Constructor_RelativeOrBlankFolder_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new DocumentDraftStore("drafts"));
		Assert.ThrowsExactly<ArgumentException>(() => new DocumentDraftStore(" "));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentDraftStore(null!));
	}
}
