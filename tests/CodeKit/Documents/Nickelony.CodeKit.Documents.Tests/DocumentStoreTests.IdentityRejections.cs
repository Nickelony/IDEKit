using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task Rename_IdentityRejections_ReportTheirOutcomes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = TestPath("renamed.lua");

		DocumentRenameResult notFound = await store.RenameAsync(
			new DocumentRenameRequest(
				new(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of(TestPath("absent.lua")), 0),
				initial.OnDiskStamp,
				destinationPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.DocumentNotFound, notFound.Outcome);

		DocumentRenameResult staleInstance = await store.RenameAsync(
			new DocumentRenameRequest(
				new(new DocumentKey(Guid.NewGuid()), initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				destinationPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.StaleDocumentInstance, staleInstance.Outcome);

		DocumentRenameResult staleVersion = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version + 1), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.StaleDocument, staleVersion.Outcome);

		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));

		Assert.AreEqual(DocumentOpenOutcome.Opened, (await store.OpenAsync(destinationPath, s_openOptions, TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public async Task SaveAs_IdentityRejections_ReportTheirOutcomes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = TestPath("copy.lua");

		DocumentSaveAsResult notFound = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of(TestPath("absent.lua")), 0),
				initial.OnDiskStamp,
				destinationPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.DocumentNotFound, notFound.Outcome);

		DocumentSaveAsResult staleInstance = await store.SaveAsAsync(
			new DocumentSaveAsRequest(
				new(new DocumentKey(Guid.NewGuid()), initial.DocumentUri, initial.Version),
				initial.OnDiskStamp,
				destinationPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.StaleDocumentInstance, staleInstance.Outcome);

		DocumentSaveAsResult staleVersion = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version + 1), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.StaleDocument, staleVersion.Outcome);

		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	public async Task Delete_IdentityRejections_ReportTheirOutcomes()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentDeleteResult notFound = await store.DeleteAsync(
			new DocumentDeleteRequest(new(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of(TestPath("absent.lua")), 0), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.DocumentNotFound, notFound.Outcome);

		DocumentDeleteResult staleInstance = await store.DeleteAsync(
			new DocumentDeleteRequest(new(new DocumentKey(Guid.NewGuid()), initial.DocumentUri, initial.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.StaleDocumentInstance, staleInstance.Outcome);

		DocumentDeleteResult staleVersion = await store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version + 1), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.StaleDocument, staleVersion.Outcome);

		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.Deletes.Count);
	}
}
