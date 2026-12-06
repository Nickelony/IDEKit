using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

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

		Assert.AreEqual(DocumentRenameOutcome.StaleInstance, staleInstance.Outcome);

		DocumentRenameResult staleVersion = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version + 1), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.StaleVersion, staleVersion.Outcome);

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

		Assert.AreEqual(DocumentSaveAsOutcome.StaleInstance, staleInstance.Outcome);

		DocumentSaveAsResult staleVersion = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version + 1), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.StaleVersion, staleVersion.Outcome);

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

		Assert.AreEqual(DocumentDeleteOutcome.StaleInstance, staleInstance.Outcome);

		DocumentDeleteResult staleVersion = await store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version + 1), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.StaleVersion, staleVersion.Outcome);

		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out _));
		Assert.AreEqual(0, fileSystem.Deletes.Count);
	}

	[TestMethod]
	public async Task DefaultIdentity_NamesNoDocumentUri_IsAnArgumentErrorOnEveryStoreMember()
	{
		await using var store = new DocumentStore(new FakeFileSystem("content", s_defaultFormat));

		DocumentRequestIdentity identity = default;
		FileStamp stamp = FileStamp.Missing;

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.SaveAsync(new DocumentSaveRequest(identity, stamp), TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.SaveAsAsync(new DocumentSaveAsRequest(identity, stamp, TestPath("other.lua")), TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.RenameAsync(new DocumentRenameRequest(identity, stamp, TestPath("other.lua")), TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.DeleteAsync(new DocumentDeleteRequest(identity, stamp), TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.ReloadAsync(new DocumentReloadRequest(identity), TestContext.CancellationToken));

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(
			() => store.ResolveExternalConflictAsync(
				new DocumentConflictResolutionRequest(identity, stamp, DocumentConflictResolutionMode.ResolveWithDisk),
				TestContext.CancellationToken
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => store.Replace(new DocumentReplaceRequest(identity, "text", s_defaultFormat)));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.Discard(new DocumentDiscardRequest(identity)));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.Close(new DocumentCloseRequest(identity)));
	}
}
