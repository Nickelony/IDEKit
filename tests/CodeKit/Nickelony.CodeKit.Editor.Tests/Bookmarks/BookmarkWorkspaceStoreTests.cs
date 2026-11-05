using System.Text.Json;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class BookmarkWorkspaceStoreTests
{
	private const string StateFolderName = ".state";

	private static WorkspaceStateStore CreateWorkspace(TemporaryDirectory directory, LocalPathComparisonPolicy? policy = null) =>
		WorkspaceStateStore.CreateInWorkspace(directory.Path, StateFolderName, policy ?? LocalPathComparisonPolicy.CaseSensitive);

	private static string FileOf(WorkspaceStateStore workspace) => Path.Combine(workspace.StateFolderPath, BookmarkWorkspaceStore.FileName);

	private static IReadOnlyList<int> Load(BookmarkWorkspaceStore store, string documentId)
	{
		Assert.IsTrue(store.TryLoad(documentId, out IReadOnlyList<int> lineNumbers), $"The load of {documentId} reported a failure.");
		return lineNumbers;
	}

	[TestMethod]
	public void Constructor_NullWorkspaceState_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new BookmarkWorkspaceStore(null!));

	[TestMethod]
	public void TrySave_ThenTryLoad_RoundTripsTheLineNumbers()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("script.lua");

		Assert.IsTrue(store.TrySave(documentId, [2, 5, 9]));

		Assert.AreSequenceEqual([2, 5, 9], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TrySave_DuplicateAndUnorderedNumbers_AreStoredOnceInOrder()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("script.lua");

		Assert.IsTrue(store.TrySave(documentId, [5, 1, 5, 0, -3]));

		Assert.AreSequenceEqual([1, 5], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TrySave_WritesOneFileForTheWholeWorkspaceAndNothingBesideTheDocument()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		Assert.IsTrue(store.TrySave(directory.GetFilePath("a.lua"), [1]));
		Assert.IsTrue(store.TrySave(Path.Combine(directory.Path, "lib", "b.lua"), [2, 3]));

		Assert.AreEqual(FileOf(workspace), Directory.GetFiles(workspace.StateFolderPath).Single());
		Assert.IsEmpty(Directory.GetFiles(directory.Path));

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));
		JsonElement documents = file.RootElement.GetProperty("documents");

		Assert.AreEqual(1, file.RootElement.GetProperty("version").GetInt32());
		Assert.AreEqual(2, documents.EnumerateObject().Count());
		Assert.AreEqual(1, documents.GetProperty("a.lua")[0].GetInt32());
		Assert.AreEqual(3, documents.GetProperty("lib/b.lua")[1].GetInt32());
	}

	[TestMethod]
	public void TrySave_KeepsTheEntriesOfTheOtherDocuments()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string first = directory.GetFilePath("a.lua");
		string second = directory.GetFilePath("b.lua");

		store.TrySave(first, [1]);
		store.TrySave(second, [2]);
		store.TrySave(first, [3]);

		Assert.AreSequenceEqual([3], [.. Load(store, first)]);
		Assert.AreSequenceEqual([2], [.. Load(store, second)]);
	}

	[TestMethod]
	public void TrySave_FromAnotherStoreOverTheSameFolder_KeepsTheEntryThatStoreWrote()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");

		var first = new BookmarkWorkspaceStore(CreateWorkspace(directory));
		var second = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string firstDocument = directory.GetFilePath("a.lua");
		string secondDocument = directory.GetFilePath("b.lua");

		Assert.IsTrue(first.TrySave(firstDocument, [4]));
		Assert.IsTrue(second.TrySave(secondDocument, [8]));

		Assert.AreSequenceEqual([4], [.. Load(second, firstDocument)]);
		Assert.AreSequenceEqual([8], [.. Load(first, secondDocument)]);
	}

	[TestMethod]
	public void TrySave_FromManyThreadsAndTwoStores_LosesNoEntry()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		BookmarkWorkspaceStore[] stores = [new(CreateWorkspace(directory)), new(CreateWorkspace(directory))];
		const int count = 24;
		bool[] saved = new bool[count];

		Parallel.For(
			fromInclusive: 0,
			toExclusive: count,
			parallelOptions: new ParallelOptions { MaxDegreeOfParallelism = 8 },
			body: index => saved[index] = stores[index % 2].TrySave(directory.GetFilePath($"doc{index}.lua"), [index + 1])
		);

		Assert.IsTrue(saved.All(result => result));

		for (int index = 0; index < count; index++)
			Assert.AreSequenceEqual([index + 1], [.. Load(stores[0], directory.GetFilePath($"doc{index}.lua"))]);
	}

	[TestMethod]
	public void TrySave_EmptySet_RemovesTheEntryOfTheDocumentOnly()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string first = directory.GetFilePath("a.lua");
		string second = directory.GetFilePath("b.lua");

		store.TrySave(first, [1]);
		store.TrySave(second, [2]);

		Assert.IsTrue(store.TrySave(first, []));

		Assert.IsEmpty(Load(store, first));
		Assert.AreSequenceEqual([2], [.. Load(store, second)]);
	}

	[TestMethod]
	public void TrySave_EmptySetForADocumentWithNoEntry_CreatesNoFile()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);

		Assert.IsTrue(new BookmarkWorkspaceStore(workspace).TrySave(directory.GetFilePath("a.lua"), []));

		Assert.IsFalse(Directory.Exists(workspace.StateFolderPath));
	}

	[TestMethod]
	public void TrySave_DegenerateSet_FailsAndKeepsTheEntry()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("a.lua");
		store.TrySave(documentId, [3]);

		Assert.IsFalse(store.TrySave(documentId, [0, -1]));

		Assert.AreSequenceEqual([3], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TryLoad_NothingStored_SucceedsWithAnEmptyList()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		Assert.IsEmpty(Load(store, directory.GetFilePath("never-saved.lua")));

		store.TrySave(directory.GetFilePath("saved.lua"), [1]);

		Assert.IsEmpty(Load(store, directory.GetFilePath("never-saved.lua")));
	}

	[TestMethod]
	public void TrySaveAndTryLoad_OfADocumentOutsideTheRoot_StoreItByItsFullPath()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		using var elsewhere = new TemporaryDirectory("bookmark-elsewhere-");

		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);
		string outside = elsewhere.GetFilePath("far.lua");

		Assert.IsTrue(store.TrySave(outside, [6, 7]));
		Assert.AreSequenceEqual([6, 7], [.. Load(store, outside)]);

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));

		Assert.IsTrue(file.RootElement.GetProperty("documents").TryGetProperty(LocalPath.Normalize(outside), out _));
	}

	[TestMethod]
	public void TheStoredKeysAreRelative_SoACopiedWorkspaceKeepsItsBookmarks()
	{
		using var original = new TemporaryDirectory("bookmark-workspace-");
		using var copy = new TemporaryDirectory("bookmark-workspace-");

		new BookmarkWorkspaceStore(CreateWorkspace(original)).TrySave(Path.Combine(original.Path, "lib", "util.lua"), [12]);

		Directory.CreateDirectory(Path.Combine(copy.Path, StateFolderName));
		File.Copy(FileOf(CreateWorkspace(original)), FileOf(CreateWorkspace(copy)));

		var copied = new BookmarkWorkspaceStore(CreateWorkspace(copy));

		Assert.AreSequenceEqual([12], [.. Load(copied, Path.Combine(copy.Path, "lib", "util.lua"))]);
	}

	[TestMethod]
	public void WhereCaseIsIgnored_TwoSpellingsOfADocumentShareOneEntry()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory, LocalPathComparisonPolicy.CaseInsensitive);
		var store = new BookmarkWorkspaceStore(workspace);

		store.TrySave(Path.Combine(directory.Path, "Lib", "Util.lua"), [1]);
		store.TrySave(Path.Combine(directory.Path, "lib", "util.LUA"), [2]);

		Assert.AreSequenceEqual([2], [.. Load(store, Path.Combine(directory.Path, "LIB", "UTIL.lua"))]);

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));

		Assert.AreEqual(1, file.RootElement.GetProperty("documents").EnumerateObject().Count());
	}

	[TestMethod]
	public void WhereCaseMatters_TwoSpellingsOfADocumentAreTwoEntries()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory, LocalPathComparisonPolicy.CaseSensitive));

		store.TrySave(Path.Combine(directory.Path, "util.lua"), [1]);
		store.TrySave(Path.Combine(directory.Path, "UTIL.lua"), [2]);

		Assert.AreSequenceEqual([1], [.. Load(store, Path.Combine(directory.Path, "util.lua"))]);
		Assert.AreSequenceEqual([2], [.. Load(store, Path.Combine(directory.Path, "UTIL.lua"))]);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("script.lua")]
	[DataRow("relative/script.lua")]
	public void AnIdentifierThatIsNoFullyQualifiedPath_ReportsFailureAndWritesNothing(string documentId)
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		Assert.IsFalse(store.TrySave(documentId, [1]));
		Assert.IsFalse(store.TryLoad(documentId, out IReadOnlyList<int> loaded));
		Assert.IsEmpty(loaded);
		Assert.IsFalse(store.TryRename(documentId, directory.GetFilePath("b.lua")));
		Assert.IsFalse(store.TryRename(directory.GetFilePath("a.lua"), documentId));
		Assert.IsFalse(Directory.Exists(workspace.StateFolderPath));
	}

	[TestMethod]
	[DataRow("{ this is not json")]
	[DataRow("")]
	[DataRow("null")]
	[DataRow("{\"version\": 1, \"documents\": 5}")]
	[DataRow("{\"version\": 2, \"documents\": {\"a.lua\": [1]}}")]
	[DataRow("{\"documents\": {\"a.lua\": [1]}}")]
	public void AFileThatDoesNotParseOrHasAnUnknownVersion_FailsEveryOperationAndStaysAsItWas(string content)
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);
		Directory.CreateDirectory(workspace.StateFolderPath);
		File.WriteAllText(FileOf(workspace), content);
		string document = directory.GetFilePath("a.lua");

		Assert.IsFalse(store.TryLoad(document, out IReadOnlyList<int> loaded));
		Assert.IsEmpty(loaded);
		Assert.IsFalse(store.TrySave(document, [1]));
		Assert.IsFalse(store.TrySave(document, []));
		Assert.IsFalse(store.TryRename(document, directory.GetFilePath("b.lua")));

		Assert.AreEqual(content, File.ReadAllText(FileOf(workspace)));
		Assert.IsEmpty(Directory.GetFiles(workspace.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public void ASave_KeepsThePropertiesOfTheFileThatThisVersionDoesNotKnow()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);
		Directory.CreateDirectory(workspace.StateFolderPath);
		File.WriteAllText(FileOf(workspace), "{\"version\": 1, \"documents\": {}, \"folds\": {\"a.lua\": [4, 5]}}");

		Assert.IsTrue(store.TrySave(directory.GetFilePath("a.lua"), [1]));

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));

		Assert.AreEqual(5, file.RootElement.GetProperty("folds").GetProperty("a.lua")[1].GetInt32());
		Assert.AreSequenceEqual([1], [.. Load(store, directory.GetFilePath("a.lua"))]);
	}

	[TestMethod]
	public void AnEntryThatAHandEditMadeNullOrUnsorted_LoadsAsTheNormalizedSet()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);
		Directory.CreateDirectory(workspace.StateFolderPath);
		File.WriteAllText(FileOf(workspace), "{\"version\": 1, \"documents\": {\"a.lua\": [9, 3, 3, 0], \"b.lua\": null, \"c.lua\": [0, -2]}}");

		Assert.AreSequenceEqual([3, 9], [.. Load(store, directory.GetFilePath("a.lua"))]);
		Assert.IsEmpty(Load(store, directory.GetFilePath("b.lua")));
		Assert.IsEmpty(Load(store, directory.GetFilePath("c.lua")));
	}

	[TestMethod]
	public void TryRename_MovesTheEntryToTheKeyOfTheNewDocument()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string oldId = directory.GetFilePath("old.lua");
		string newId = Path.Combine(directory.Path, "lib", "new.lua");
		string other = directory.GetFilePath("other.lua");

		store.TrySave(oldId, [4, 2]);
		store.TrySave(other, [1]);

		Assert.IsTrue(store.TryRename(oldId, newId));

		Assert.AreSequenceEqual([2, 4], [.. Load(store, newId)]);
		Assert.IsEmpty(Load(store, oldId));
		Assert.AreSequenceEqual([1], [.. Load(store, other)]);
	}

	[TestMethod]
	public void TryRename_WhenNothingIsStoredForTheOldDocument_ClearsWhatTheNewOneHeld()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string newId = directory.GetFilePath("new.lua");
		string other = directory.GetFilePath("other.lua");

		// The document that had these bookmarks was deleted without a store call, so its entry is stale when another document takes the name.
		store.TrySave(newId, [7]);
		store.TrySave(other, [2]);

		Assert.IsTrue(store.TryRename(directory.GetFilePath("never-saved.lua"), newId));

		Assert.IsEmpty(Load(store, newId));
		Assert.AreSequenceEqual([2], [.. Load(store, other)]);
	}

	[TestMethod]
	public void TryRename_WhenNoFileExists_SucceedsAndCreatesNone()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);

		Assert.IsTrue(new BookmarkWorkspaceStore(workspace).TryRename(directory.GetFilePath("a.lua"), directory.GetFilePath("b.lua")));

		Assert.IsFalse(Directory.Exists(workspace.StateFolderPath));
	}

	[TestMethod]
	public void TryRename_WhenTheNewDocumentHoldsNumbers_ReplacesThemWithTheOldOnes()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string oldId = directory.GetFilePath("old.lua");
		string newId = directory.GetFilePath("new.lua");

		store.TrySave(oldId, [1]);
		store.TrySave(newId, [8, 9]);

		Assert.IsTrue(store.TryRename(oldId, newId));

		Assert.AreSequenceEqual([1], [.. Load(store, newId)]);
		Assert.IsEmpty(Load(store, oldId));
	}

	[TestMethod]
	public void TryRename_OfADocumentToItself_SucceedsAndChangesNothing()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("a.lua");
		store.TrySave(documentId, [3]);

		Assert.IsTrue(store.TryRename(documentId, documentId));

		Assert.AreSequenceEqual([3], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TryRename_ToASpellingThatDiffersInCaseOnly_WhereCaseIsIgnored_KeepsTheEntry()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory, LocalPathComparisonPolicy.CaseInsensitive));

		store.TrySave(directory.GetFilePath("a.lua"), [3]);

		Assert.IsTrue(store.TryRename(directory.GetFilePath("a.lua"), directory.GetFilePath("A.LUA")));

		Assert.AreSequenceEqual([3], [.. Load(store, directory.GetFilePath("A.LUA"))]);
	}

	[TestMethod]
	public void TryRename_FromInsideTheRootToOutsideIt_KeysTheEntryByTheFullPath()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		using var elsewhere = new TemporaryDirectory("bookmark-elsewhere-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string inside = directory.GetFilePath("a.lua");
		string outside = elsewhere.GetFilePath("a.lua");

		store.TrySave(inside, [5]);

		Assert.IsTrue(store.TryRename(inside, outside));

		Assert.AreSequenceEqual([5], [.. Load(store, outside)]);
		Assert.IsEmpty(Load(store, inside));
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		using var directory = new TemporaryDirectory("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave(null!, [1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave("a.lua", null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryLoad(null!, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename(null!, "b.lua"));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename("a.lua", null!));
	}
}
