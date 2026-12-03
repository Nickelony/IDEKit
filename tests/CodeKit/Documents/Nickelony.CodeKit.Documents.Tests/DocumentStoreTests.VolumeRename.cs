using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	// A case-insensitive default over a folder that holds a case-sensitive volume.
	private static DocumentStoreOptions SensitiveVolumeBelowInsensitiveDefault()
	{
		return new()
		{
			IdentityPolicy = new DocumentIdentityPolicy
			{
				DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
				VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [TestPath("cs")] = LocalPathComparisonPolicy.CaseSensitive },
			},
		};
	}

	[TestMethod]
	public async Task Rename_CaseOnlyOnACaseSensitiveVolume_ReplacesTheIdentityAndFreesTheOldSpelling()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem, SensitiveVolumeBelowInsensitiveDefault());

		string oldPath = TestPath("cs", "Script.lua");
		string newPath = TestPath("cs", "script.lua");

		DocumentSnapshot initial = (await store.OpenAsync(oldPath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, newPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(initial.DocumentKey, result.Snapshot!.DocumentKey);
		Assert.AreEqual(newPath, result.Snapshot.DocumentUri.LocalPath);
		Assert.AreEqual(newPath, fileSystem.LastMoveDestination);

		// The two spellings are two documents on this volume: the new one is tracked and the old one is free to be opened again.
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(newPath), out _));
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(oldPath), out _));

		DocumentSnapshot reopened = (await store.OpenAsync(oldPath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Assert.AreNotEqual(initial.DocumentKey, reopened.DocumentKey);
		Assert.HasCount(2, store.GetSnapshots());
	}

	[TestMethod]
	public async Task Rename_CaseOnlyOnACaseInsensitiveVolume_KeepsOneIdentityUnderBothSpellings()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem, SensitiveVolumeBelowInsensitiveDefault());

		string oldPath = TestPath("other", "Script.lua");
		string newPath = TestPath("other", "script.lua");

		DocumentSnapshot initial = (await store.OpenAsync(oldPath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult result = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, newPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(initial.DocumentKey, result.Snapshot!.DocumentKey);
		Assert.AreEqual(newPath, result.Snapshot.DisplayName);

		// The volume reads the two spellings as one document, so either finds it and a second open joins it.
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(oldPath), out DocumentSnapshot? byOldSpelling));
		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(newPath), out DocumentSnapshot? byNewSpelling));
		Assert.AreEqual(initial.DocumentKey, byOldSpelling!.DocumentKey);
		Assert.AreEqual(initial.DocumentKey, byNewSpelling!.DocumentKey);
		Assert.HasCount(1, store.GetSnapshots());
	}
}
