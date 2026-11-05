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
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(documentPath, [2, 5, 9]));
		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([2, 5, 9], [.. restored]);
	}

	[TestMethod]
	public void TrySave_DuplicateAndUnorderedNumbers_AreStoredOnceInOrder()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(documentPath, [5, 1, 5]));
		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([1, 5], [.. restored]);
	}

	[TestMethod]
	public void TrySave_WritesTheSidecarNextToTheDocument()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(documentPath, [1]));
		Assert.IsTrue(File.Exists(documentPath + Extension), "The sidecar must sit next to the document.");
	}

	[TestMethod]
	public void TrySave_EmptyList_DeletesTheSidecar()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(documentPath, [4]));
		Assert.IsTrue(File.Exists(documentPath + Extension));

		Assert.IsTrue(store.TrySave(documentPath, []));
		Assert.IsFalse(File.Exists(documentPath + Extension), "An empty set deletes the sidecar.");
		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TrySave_OnlyIgnoredNumbers_FailsAndKeepsTheExistingSidecar()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TrySave(documentPath, [1, 2]));

		// Entries below one are ignored while at least one valid entry remains; a non-empty set whose
		// entries are all ignored is a caller bug that must not delete the saved lines.
		Assert.IsFalse(store.TrySave(documentPath, [0, -3]));
		Assert.IsTrue(File.Exists(documentPath + Extension), "A rejected set must keep the existing sidecar.");
		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([1, 2], [.. restored]);
	}

	[TestMethod]
	public void TrySave_CustomExtension_IsHonored()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(".markers");

		Assert.IsTrue(store.TrySave(documentPath, [3]));

		Assert.IsTrue(File.Exists(documentPath + ".markers"));
		Assert.IsFalse(File.Exists(documentPath + Extension));
	}

	[TestMethod]
	public void TrySave_UnwritablePath_FailsAndTryLoadReportsNothingStored()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string blockerPath = directory.GetFilePath("blocker");

		File.WriteAllText(blockerPath, "not a directory");

		// 'blocker' is a file, so a sidecar path below it cannot be written or read.
		string blockedDocumentPath = Path.Combine(blockerPath, "script.lua");
		var store = new BookmarkSidecarStore(Extension);

		Assert.IsFalse(store.TrySave(blockedDocumentPath, [1]));

		// No sidecar exists at the blocked path, so the load reports success with an empty list.
		Assert.IsTrue(store.TryLoad(blockedDocumentPath, out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TryLoad_MissingSidecar_SucceedsWithNoLineNumbers()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("missing.lua");

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TryLoad_SkipsMalformedEntriesAndNormalizesOrdering()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(Extension);

		// The sidecar is written raw so the load normalization is exercised directly: a skipped
		// non-integer, a duplicate, and unordered entries.
		File.WriteAllLines(documentPath + Extension, ["7", "not-a-number", "3", "3", "1", "0"]);

		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> restored));
		Assert.AreSequenceEqual([1, 3, 7], [.. restored]);
	}

	[TestMethod]
	public void TryLoad_EmptyFileAndOnlyIgnoredEntries_SucceedWithNoLineNumbers()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");
		var store = new BookmarkSidecarStore(Extension);

		File.WriteAllText(documentPath + Extension, string.Empty);

		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> emptyFile));
		Assert.IsEmpty(emptyFile);

		File.WriteAllLines(documentPath + Extension, ["0", string.Empty, "x"]);

		Assert.IsTrue(store.TryLoad(documentPath, out IReadOnlyList<int> ignoredEntries));
		Assert.IsEmpty(ignoredEntries);
	}

	[TestMethod]
	public void TryLoad_SidecarPathOccupiedByDirectory_Fails()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");
		string documentPath = directory.GetFilePath("script.lua");

		Directory.CreateDirectory(documentPath + Extension);

		var store = new BookmarkSidecarStore(Extension);

		Assert.IsFalse(store.TryLoad(documentPath, out IReadOnlyList<int> restored));
		Assert.IsEmpty(restored);
	}

	[TestMethod]
	public void TrySave_NullArguments_Throw()
	{
		var store = new BookmarkSidecarStore(Extension);

		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave(null!, [1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave("file.lua", null!));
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
		using var directory = new TemporaryDirectory("bookmark-sidecar-");

		string oldPath = directory.GetFilePath("script.lua");
		string newPath = directory.GetFilePath("renamed.lua");

		var store = new BookmarkSidecarStore(Extension);
		store.TrySave(oldPath, [4, 2]);

		Assert.IsTrue(store.TryRename(oldPath, newPath));

		Assert.IsTrue(store.TryLoad(newPath, out IReadOnlyList<int> moved));
		Assert.AreSequenceEqual([2, 4], [.. moved]);
		Assert.IsTrue(store.TryLoad(oldPath, out IReadOnlyList<int> old));
		Assert.IsEmpty(old);
		Assert.IsFalse(File.Exists(oldPath + Extension));
	}

	[TestMethod]
	public void TryRename_WhenNothingIsStoredForTheOldDocument_ClearsWhatTheNewOneHeld()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");

		string oldPath = directory.GetFilePath("script.lua");
		string newPath = directory.GetFilePath("renamed.lua");

		// The document that had this sidecar was deleted and left the sidecar behind, so it is stale when another document takes the name.
		var store = new BookmarkSidecarStore(Extension);
		store.TrySave(newPath, [7]);

		Assert.IsTrue(store.TryRename(oldPath, newPath));

		Assert.IsTrue(store.TryLoad(newPath, out IReadOnlyList<int> cleared));
		Assert.IsEmpty(cleared);
		Assert.IsFalse(File.Exists(newPath + Extension));
	}

	[TestMethod]
	public void TryRename_WhenTheNewDocumentHoldsNumbers_ReplacesThemWithTheOldOnes()
	{
		using var directory = new TemporaryDirectory("bookmark-sidecar-");

		string oldPath = directory.GetFilePath("script.lua");
		string newPath = directory.GetFilePath("renamed.lua");

		var store = new BookmarkSidecarStore(Extension);

		store.TrySave(oldPath, [1]);
		store.TrySave(newPath, [8, 9]);

		Assert.IsTrue(store.TryRename(oldPath, newPath));

		Assert.IsTrue(store.TryLoad(newPath, out IReadOnlyList<int> replaced));
		Assert.AreSequenceEqual([1], [.. replaced]);
	}

	[TestMethod]
	public void TryRename_BlankPath_ReportsFailure()
	{
		var store = new BookmarkSidecarStore(Extension);

		Assert.IsFalse(store.TryRename(" ", "renamed.lua"));
		Assert.IsFalse(store.TryRename("script.lua", " "));
	}

	[TestMethod]
	public void TryRename_NullArguments_Throw()
	{
		var store = new BookmarkSidecarStore(Extension);

		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename(null!, "renamed.lua"));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename("script.lua", null!));
	}
}
