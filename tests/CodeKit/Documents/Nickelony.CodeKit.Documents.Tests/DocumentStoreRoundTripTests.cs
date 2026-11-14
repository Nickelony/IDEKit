using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentStoreRoundTripTests
{
	[TestMethod]
	public async Task Commit_PreservesTheByteOrderMarkOfTheOpenedFile()
	{
		using var temp = new TemporaryDirectory();

		string filePath = Path.Combine(temp.Path, "script.lua");
		TextFileFormat format = new(TextEncoding.Utf8, true, LineTerminatorStyle.Lf);

		File.WriteAllBytes(filePath, TextFileCodec.Encode("one", format.Encoding, format.HasBom));

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenOptions options = new() { NoBomEncodings = [TextEncoding.Utf8], NewFileFormat = format };
		DocumentSnapshot opened = (await store.OpenAsync(filePath, options, TestContext.CancellationToken)).Snapshot!;

		// The byte-order mark is detected from the bytes even though the options describe a bomless
		// default, and it must survive the rewrite.
		Assert.IsTrue(opened.FileFormat.HasBom);

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(opened.DocumentKey, opened.DocumentUri, opened.Version), "two", opened.FileFormat)
		);

		DocumentCommitResult committed = await store.CommitAsync(
			new DocumentCommitRequest(
				new(edited.Snapshot!.DocumentKey, edited.Snapshot.DocumentUri, edited.Snapshot.Version),
				edited.Snapshot.OnDiskStamp
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);

		byte[] bytes = File.ReadAllBytes(filePath);

		Assert.IsGreaterThan(3, bytes.Length);
		Assert.AreEqual((byte)0xEF, bytes[0]);
		Assert.AreEqual((byte)0xBB, bytes[1]);
		Assert.AreEqual((byte)0xBF, bytes[2]);
		Assert.AreEqual("two", TextFileCodec.Decode(bytes, noBomEncodings: [TextEncoding.Utf8], encoding: out _, hasBom: out _));
	}

	[TestMethod]
	public async Task RenameDirectory_MovesFilesAndRebasesTrackedDocuments()
	{
		using var temp = new TemporaryDirectory();
		string sourceDirectory = Path.Combine(temp.Path, "folder");
		Directory.CreateDirectory(sourceDirectory);

		string firstPath = Path.Combine(sourceDirectory, "one.lua");
		string secondPath = Path.Combine(sourceDirectory, "two.lua");

		File.WriteAllText(firstPath, "one");
		File.WriteAllText(secondPath, "two");

		string destinationDirectory = Path.Combine(temp.Path, "moved");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenOptions options = new() { NoBomEncodings = [TextEncoding.Utf8], NewFileFormat = TestSnapshots.FileFormat };

		DocumentSnapshot first = (await store.OpenAsync(firstPath, options, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot second = (await store.OpenAsync(secondPath, options, TestContext.CancellationToken)).Snapshot!;

		DocumentDirectoryRenameResult result = await store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(sourceDirectory, destinationDirectory),
			TestContext.CancellationToken
		);

		// The files really moved and every tracked descendant was rebased onto the destination.
		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.IsFalse(File.Exists(firstPath));
		Assert.AreEqual("one", File.ReadAllText(Path.Combine(destinationDirectory, "one.lua")));
		Assert.AreEqual("two", File.ReadAllText(Path.Combine(destinationDirectory, "two.lua")));
		Assert.HasCount(2, result.Snapshots);

		string movedFirstId = Path.Combine(destinationDirectory, "one.lua");

		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(firstPath), out _));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(movedFirstId), out DocumentSnapshot? movedFirst));
		Assert.AreEqual(first.DocumentKey, movedFirst!.DocumentKey);
		Assert.AreEqual(first.Content, movedFirst.Content);

		string movedSecondId = Path.Combine(destinationDirectory, "two.lua");

		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(movedSecondId), out DocumentSnapshot? movedSecond));
		Assert.AreEqual(second.DocumentKey, movedSecond!.DocumentKey);
	}

	public required TestContext TestContext { get; set; }
}
