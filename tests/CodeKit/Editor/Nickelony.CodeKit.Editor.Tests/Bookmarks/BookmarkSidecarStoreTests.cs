using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class BookmarkSidecarStoreTests
{
	private const string Extension = ".bkmrk";

	[TestMethod]
	public void Constructor_NullExtension_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new BookmarkSidecarStore(null!));

	[TestMethod]
	[DataRow("", DisplayName = "Empty")]
	[DataRow("   ", DisplayName = "WhitespaceOnly")]
	public void Constructor_BlankExtension_Throws(string extension) =>
		Assert.ThrowsExactly<ArgumentException>(() => new BookmarkSidecarStore(extension));

	[TestMethod]
	[DataRow(".", DisplayName = "DotOnly")]
	[DataRow("a/b", DisplayName = "ForwardSlash")]
	[DataRow("x\\y", DisplayName = "Backslash")]
	public void Constructor_UnusableExtension_Throws(string extension) =>
		Assert.ThrowsExactly<ArgumentException>(() => new BookmarkSidecarStore(extension));

	[TestMethod]
	public void TrySave_ThenTryLoad_RoundTripsTheStoredLineNumbers()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentPath), [2, 5, 9]));
		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([2, 5, 9], [.. restored]);
	}

	[TestMethod]
	public void TrySave_DuplicateAndUnorderedNumbers_AreStoredOnceInOrder()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentPath), [5, 1, 5]));
		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([1, 5], [.. restored]);
	}

	[TestMethod]
	public void AFolderAtTheSidecarPath_FailsTheLoadAndTheSaveAndLogsBoth()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		using var logger = new RecordingLogger();

		string documentPath = directory.GetFilePath("script.lua");

		Directory.CreateDirectory(SidecarLineFile.GetSidecarPath(documentPath, Extension));

		var store = new BookmarkSidecarStore(Extension, logger);

		Assert.IsFalse(store.TryLoad(TestDocumentUris.Of(documentPath), out _));
		Assert.IsFalse(store.TrySave(TestDocumentUris.Of(documentPath), [1]));

		Assert.IsNotEmpty(logger.Entries);
		Assert.IsTrue(logger.Entries.All(entry => entry.Level == LogLevel.Warning));
		Assert.Contains("A folder occupies", logger.Messages[0]);
	}

	[TestMethod]
	public void ASuccessfulOperation_LogsNothing()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		using var logger = new RecordingLogger();

		var store = new BookmarkSidecarStore(Extension, logger);
		DocumentUri document = TestDocumentUris.Of(directory.GetFilePath("script.lua"));

		Assert.IsTrue(store.TrySave(document, [4]));
		Assert.IsTrue(store.TryLoad(document, out _));
		Assert.IsTrue(store.TryRename(document, TestDocumentUris.Of(directory.GetFilePath("renamed.lua"))));

		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void TrySave_WritesTheSidecarNextToTheDocument()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentPath), [1]));
		Assert.IsTrue(File.Exists(documentPath + Extension), "The sidecar must sit next to the document.");
	}

	[TestMethod]
	public void TrySave_EmptyList_DeletesTheSidecar()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentPath), [4]));
		Assert.IsTrue(File.Exists(documentPath + Extension));

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentPath), []));
		Assert.IsFalse(File.Exists(documentPath + Extension), "An empty set deletes the sidecar.");
		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TrySave_OnlyIgnoredNumbers_FailsAndKeepsTheExistingSidecar()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentPath), [1, 2]));

		// Entries below one are ignored while at least one valid entry remains; a non-empty set whose
		// entries are all ignored is a caller bug that must not delete the saved lines.
		Assert.IsFalse(store.TrySave(TestDocumentUris.Of(documentPath), [0, -3]));
		Assert.IsTrue(File.Exists(documentPath + Extension), "A rejected set must keep the existing sidecar.");
		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([1, 2], [.. restored]);
	}

	[TestMethod]
	public void TrySave_CustomExtension_IsHonored()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(".markers");

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentPath), [3]));

		Assert.IsTrue(File.Exists(documentPath + ".markers"));
		Assert.IsFalse(File.Exists(documentPath + Extension));
	}

	[TestMethod]
	public void TrySave_UnwritablePath_FailsAndTryLoadReportsNothingStored()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string blockerPath = directory.GetFilePath("blocker");

		File.WriteAllText(blockerPath, "not a directory");

		// 'blocker' is a file, so a sidecar path below it cannot be written or read.
		string blockedDocumentPath = Path.Combine(blockerPath, "script.lua");
		var store = new BookmarkSidecarStore(Extension);

		Assert.IsFalse(store.TrySave(TestDocumentUris.Of(blockedDocumentPath), [1]));

		// No sidecar exists at the blocked path, so the load reports success with an empty list.
		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(blockedDocumentPath), out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TryLoad_MissingSidecar_SucceedsWithNoLineNumbers()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("missing.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TryLoad_SkipsMalformedEntriesAndNormalizesOrdering()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(Extension);

		// The sidecar is written raw so the load normalization is exercised directly: a skipped
		// non-integer, a duplicate, and unordered entries.
		File.WriteAllLines(documentPath + Extension, ["7", "not-a-number", "3", "3", "1", "0"]);

		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([1, 3, 7], [.. restored]);
	}

	[TestMethod]
	public void TryLoad_EmptyFileAndOnlyIgnoredEntries_SucceedWithNoLineNumbers()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(Extension);

		File.WriteAllText(documentPath + Extension, string.Empty);

		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> emptyFile));
		Assert.IsEmpty(emptyFile);

		File.WriteAllLines(documentPath + Extension, ["0", string.Empty, "x"]);

		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> ignoredEntries));
		Assert.IsEmpty(ignoredEntries);
	}

	[TestMethod]
	public void TryLoad_SidecarPathOccupiedByDirectory_Fails()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		Directory.CreateDirectory(documentPath + Extension);

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsFalse(store.TryLoad(TestDocumentUris.Of(documentPath), out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TrySave_NullArguments_Throw()
	{
		var store = new BookmarkSidecarStore(Extension);

		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave(null!, [1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave(TestDocumentUris.Of("untitled:file.lua"), null!));
	}

	[TestMethod]
	public void TryLoad_NullFilePath_Throws()
	{
		var store = new BookmarkSidecarStore(Extension);
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryLoad(null!, out _));
	}

	[TestMethod]
	public void TryRename_MovesTheSidecarWithTheDocument()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");

		string oldPath = directory.GetFilePath("script.lua");
		string newPath = directory.GetFilePath("renamed.lua");

		var store = new BookmarkSidecarStore(Extension);
		store.TrySave(TestDocumentUris.Of(oldPath), [4, 2]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(oldPath), TestDocumentUris.Of(newPath)));

		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(newPath), out IReadOnlyList<int> moved));
		Assert.AreSequenceEqual([2, 4], [.. moved]);
		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(oldPath), out IReadOnlyList<int> old));
		Assert.IsEmpty(old);
		Assert.IsFalse(File.Exists(oldPath + Extension));
	}

	[TestMethod]
	public void TryRename_WhenNothingIsStoredForTheOldDocument_ClearsWhatTheNewOneHeld()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");

		string oldPath = directory.GetFilePath("script.lua");
		string newPath = directory.GetFilePath("renamed.lua");

		// The document that had this sidecar was deleted and left the sidecar behind, so it is stale when another document takes the name.
		var store = new BookmarkSidecarStore(Extension);
		store.TrySave(TestDocumentUris.Of(newPath), [7]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(oldPath), TestDocumentUris.Of(newPath)));

		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(newPath), out IReadOnlyList<int> cleared));
		Assert.IsEmpty(cleared);
		Assert.IsFalse(File.Exists(newPath + Extension));
	}

	[TestMethod]
	public void TryRename_WhenTheNewDocumentHoldsNumbers_ReplacesThemWithTheOldOnes()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");

		string oldPath = directory.GetFilePath("script.lua");
		string newPath = directory.GetFilePath("renamed.lua");

		var store = new BookmarkSidecarStore(Extension);

		store.TrySave(TestDocumentUris.Of(oldPath), [1]);
		store.TrySave(TestDocumentUris.Of(newPath), [8, 9]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(oldPath), TestDocumentUris.Of(newPath)));

		Assert.IsTrue(store.TryLoad(TestDocumentUris.Of(newPath), out IReadOnlyList<int> replaced));
		Assert.AreSequenceEqual([1], [.. replaced]);
	}

	[TestMethod]
	[DataRow("untitled:Untitled-1")]
	[DataRow("git:/repo/script.lua?ref=HEAD")]
	public void ADocumentWithoutAFile_ReportsFailureForEveryMember(string documentUri)
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");

		var store = new BookmarkSidecarStore(Extension);

		DocumentUri withoutFile = TestDocumentUris.Of(documentUri);
		DocumentUri file = TestDocumentUris.Of(directory.GetFilePath("script.lua"));

		Assert.IsFalse(store.TrySave(withoutFile, [1]));
		Assert.IsFalse(store.TryLoad(withoutFile, out IReadOnlyList<int> loaded));
		Assert.IsEmpty(loaded);
		Assert.IsFalse(store.TryRename(withoutFile, file));
		Assert.IsFalse(store.TryRename(file, withoutFile));
		Assert.IsEmpty(Directory.GetFiles(directory.Path));
	}

	[TestMethod]
	public async Task TheAsyncMembers_SaveLoadAndRenameLikeTheSynchronousOnes()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");

		var store = new BookmarkSidecarStore(Extension);

		DocumentUri oldUri = TestDocumentUris.Of(directory.GetFilePath("old.lua"));
		DocumentUri newUri = TestDocumentUris.Of(directory.GetFilePath("new.lua"));

		Assert.IsTrue(await store.TrySaveAsync(oldUri, [5, 2]));

		BookmarkLoadResult loaded = await store.LoadAsync(oldUri);

		Assert.IsTrue(loaded.Succeeded);
		Assert.AreSequenceEqual([2, 5], [.. loaded.LineNumbers]);

		Assert.IsTrue(await store.TryRenameAsync(oldUri, newUri));
		Assert.AreSequenceEqual([2, 5], [.. (await store.LoadAsync(newUri)).LineNumbers]);
	}

	[TestMethod]
	public async Task TheAsyncMembers_ACanceledToken_CancelsBeforeTheyStart()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		var store = new BookmarkSidecarStore(Extension);
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		DocumentUri document = TestDocumentUris.Of(directory.GetFilePath("a.lua"));

		await Assert.ThrowsAsync<TaskCanceledException>(() => store.TrySaveAsync(document, [1], canceled.Token));
		Assert.IsFalse(File.Exists(directory.GetFilePath("a.lua") + Extension));
	}

	[TestMethod]
	public void TryRemove_Default_DeletesTheSidecar()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		var store = new BookmarkSidecarStore(Extension);

		DocumentUri document = TestDocumentUris.Of(directory.GetFilePath("a.lua"));

		store.TrySave(document, [1]);

		Assert.IsTrue(((IBookmarkStore)store).TryRemove(document));
		Assert.IsFalse(File.Exists(directory.GetFilePath("a.lua") + Extension));
	}

	[TestMethod]
	public void TheFolderMembers_HaveNothingToDoBecauseTheSidecarsMoveAndGoWithTheFolder()
	{
		using var directory = new TemporaryFolder("bookmark-sidecar-");
		var store = new BookmarkSidecarStore(Extension);

		DocumentUri folder = TestDocumentUris.Of(Path.Combine(directory.Path, "folder"));
		DocumentUri other = TestDocumentUris.Of(Path.Combine(directory.Path, "other"));

		Assert.IsTrue(store.TryRenameFolder(folder, other));
		Assert.IsTrue(store.TryRemoveFolder(folder));
		Assert.IsEmpty(Directory.GetFileSystemEntries(directory.Path));

		DocumentUri withoutFile = TestDocumentUris.Of("untitled:Untitled-1");

		Assert.IsFalse(store.TryRenameFolder(withoutFile, other));
		Assert.IsFalse(store.TryRenameFolder(folder, withoutFile));
		Assert.IsFalse(store.TryRemoveFolder(withoutFile));
	}

	[TestMethod]
	public void TryRename_NullArguments_Throw()
	{
		var store = new BookmarkSidecarStore(Extension);

		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename(null!, TestDocumentUris.Of("untitled:renamed.lua")));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename(TestDocumentUris.Of("untitled:script.lua"), null!));
	}
}
