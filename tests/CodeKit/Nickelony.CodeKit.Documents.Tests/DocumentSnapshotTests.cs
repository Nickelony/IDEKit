using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentSnapshotTests
{
	[TestMethod]
	public void Content_ReturnsTheCompleteSnapshotText()
	{
		DocumentSnapshot snapshot = TestSnapshots.Create("script.lua", "one\ntwo");
		Assert.AreEqual("one\ntwo", snapshot.Content);
	}

	[TestMethod]
	public void Identity_CarriesTheKeyTheIdAndTheVersion()
	{
		DocumentSnapshot snapshot = TestSnapshots.Create("script.lua", "one");
		Assert.AreEqual(new DocumentRequestIdentity(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), snapshot.Identity);
	}

	[TestMethod]
	public async Task DefaultOpenOptions_OpenAMissingFileAsUtf8WithoutBomWithLf()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult opened = await store.OpenAsync(
			Path.Combine(temp.Path, "new.lua"),
			DocumentOpenOptions.Default,
			CancellationToken.None
		);

		Assert.AreEqual(new TextFileFormat(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.Lf), opened.Snapshot?.FileFormat);
	}

	[TestMethod]
	public async Task Content_StoreCreatedSnapshot_ReturnsTheCapturedStringInstance()
	{
		using var temp = new TemporaryDirectory();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult opened = await store.OpenAsync(
			Path.Combine(temp.Path, "script.lua"),
			DocumentOpenOptions.Default,
			CancellationToken.None
		);

		DocumentSnapshot initial = opened.Snapshot!;

		// A concatenation at run time is a distinct instance, so the reference check fails when the
		// snapshot copies its content instead of handing out the captured string.
		string content = string.Concat("one", "\n", "two");

		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentId, initial.Version), content, initial.FileFormat)
		);

		Assert.AreSame(content, replaced.Snapshot!.Content);
	}
}
