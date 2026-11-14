using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Open_DirectoryPath_ReportsIsDirectoryWithoutTrackingIt()
	{
		using var temp = new TemporaryDirectory();
		string directoryPath = Path.Combine(temp.Path, "folder");
		Directory.CreateDirectory(directoryPath);
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		// A directory is not a document: the open is rejected instead of being tracked as a new
		// empty document whose writes and deletes could never succeed.
		DocumentOpenResult result = await store.OpenAsync(directoryPath, s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.IsDirectory, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(directoryPath), out _));
	}
}
