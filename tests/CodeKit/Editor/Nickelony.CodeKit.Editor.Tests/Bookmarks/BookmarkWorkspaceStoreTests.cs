using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class BookmarkWorkspaceStoreTests
{
	private const string StateFolderName = ".state";

	private static WorkspaceStateStore CreateWorkspace(TemporaryFolder directory, LocalPathComparisonPolicy? policy = null) =>
		WorkspaceStateStore.CreateInWorkspace(directory.Path, StateFolderName, policy ?? LocalPathComparisonPolicy.CaseSensitive);

	private static string FileOf(WorkspaceStateStore workspace) => Path.Combine(workspace.StateFolderPath, BookmarkWorkspaceStore.FileName);

	private static IReadOnlyList<int> Load(BookmarkWorkspaceStore store, string documentId)
	{
		Assert.IsTrue(
			store.TryLoad(TestDocumentUris.Of(documentId), out IReadOnlyList<int> lineNumbers),
			$"The load of {documentId} reported a failure."
		);

		return lineNumbers;
	}

	[TestMethod]
	public void Constructor_NullWorkspaceState_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new BookmarkWorkspaceStore(null!));

	[TestMethod]
	public void TrySave_ThenTryLoad_RoundTripsTheLineNumbers()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("script.lua");

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentId), [2, 5, 9]));

		Assert.AreSequenceEqual([2, 5, 9], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TrySave_DuplicateAndUnorderedNumbers_AreStoredOnceInOrder()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("script.lua");

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(documentId), [5, 1, 5, 0, -3]));

		Assert.AreSequenceEqual([1, 5], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TrySave_WritesOneFileForTheWholeWorkspaceAndNothingBesideTheDocument()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(directory.GetFilePath("a.lua")), [1]));
		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "lib", "b.lua")), [2, 3]));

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
		using var directory = new TemporaryFolder("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string first = directory.GetFilePath("a.lua");
		string second = directory.GetFilePath("b.lua");

		store.TrySave(TestDocumentUris.Of(first), [1]);
		store.TrySave(TestDocumentUris.Of(second), [2]);
		store.TrySave(TestDocumentUris.Of(first), [3]);

		Assert.AreSequenceEqual([3], [.. Load(store, first)]);
		Assert.AreSequenceEqual([2], [.. Load(store, second)]);
	}

	[TestMethod]
	public void TrySave_FromAnotherStoreOverTheSameFolder_KeepsTheEntryThatStoreWrote()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");

		var first = new BookmarkWorkspaceStore(CreateWorkspace(directory));
		var second = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string firstDocument = directory.GetFilePath("a.lua");
		string secondDocument = directory.GetFilePath("b.lua");

		Assert.IsTrue(first.TrySave(TestDocumentUris.Of(firstDocument), [4]));
		Assert.IsTrue(second.TrySave(TestDocumentUris.Of(secondDocument), [8]));

		Assert.AreSequenceEqual([4], [.. Load(second, firstDocument)]);
		Assert.AreSequenceEqual([8], [.. Load(first, secondDocument)]);
	}

	[TestMethod]
	public void TrySave_FromManyThreadsAndTwoStores_LosesNoEntry()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		BookmarkWorkspaceStore[] stores = [new(CreateWorkspace(directory)), new(CreateWorkspace(directory))];
		const int count = 24;
		bool[] saved = new bool[count];

		Parallel.For(
			fromInclusive: 0,
			toExclusive: count,
			parallelOptions: new ParallelOptions { MaxDegreeOfParallelism = 8 },
			body: index => saved[index] = stores[index % 2].TrySave(TestDocumentUris.Of(directory.GetFilePath($"doc{index}.lua")), [index + 1])
		);

		Assert.IsTrue(saved.All(result => result));

		for (int index = 0; index < count; index++)
			Assert.AreSequenceEqual([index + 1], [.. Load(stores[0], directory.GetFilePath($"doc{index}.lua"))]);
	}

	[TestMethod]
	public void TrySave_EmptySet_RemovesTheEntryOfTheDocumentOnly()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string first = directory.GetFilePath("a.lua");
		string second = directory.GetFilePath("b.lua");

		store.TrySave(TestDocumentUris.Of(first), [1]);
		store.TrySave(TestDocumentUris.Of(second), [2]);

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(first), []));

		Assert.IsEmpty(Load(store, first));
		Assert.AreSequenceEqual([2], [.. Load(store, second)]);
	}

	[TestMethod]
	public void TrySave_EmptySetForADocumentWithNoEntry_CreatesNoFile()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);

		Assert.IsTrue(new BookmarkWorkspaceStore(workspace).TrySave(TestDocumentUris.Of(directory.GetFilePath("a.lua")), []));

		Assert.IsFalse(Directory.Exists(workspace.StateFolderPath));
	}

	[TestMethod]
	public void TrySave_DegenerateSet_FailsAndKeepsTheEntry()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("a.lua");
		store.TrySave(TestDocumentUris.Of(documentId), [3]);

		Assert.IsFalse(store.TrySave(TestDocumentUris.Of(documentId), [0, -1]));

		Assert.AreSequenceEqual([3], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TryLoad_NothingStored_SucceedsWithAnEmptyList()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		Assert.IsEmpty(Load(store, directory.GetFilePath("never-saved.lua")));

		store.TrySave(TestDocumentUris.Of(directory.GetFilePath("saved.lua")), [1]);

		Assert.IsEmpty(Load(store, directory.GetFilePath("never-saved.lua")));
	}

	[TestMethod]
	public void TrySaveAndTryLoad_OfADocumentOutsideTheRoot_StoreItByItsFullPath()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		using var elsewhere = new TemporaryFolder("bookmark-elsewhere-");

		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);
		string outside = elsewhere.GetFilePath("far.lua");

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(outside), [6, 7]));
		Assert.AreSequenceEqual([6, 7], [.. Load(store, outside)]);

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));

		Assert.IsTrue(file.RootElement.GetProperty("documents").TryGetProperty(LocalPath.Normalize(outside), out _));
	}

	[TestMethod]
	public void TheStoredKeysAreRelative_SoACopiedWorkspaceKeepsItsBookmarks()
	{
		using var original = new TemporaryFolder("bookmark-workspace-");
		using var copy = new TemporaryFolder("bookmark-workspace-");

		new BookmarkWorkspaceStore(CreateWorkspace(original)).TrySave(TestDocumentUris.Of(Path.Combine(original.Path, "lib", "util.lua")), [12]);

		Directory.CreateDirectory(Path.Combine(copy.Path, StateFolderName));
		File.Copy(FileOf(CreateWorkspace(original)), FileOf(CreateWorkspace(copy)));

		var copied = new BookmarkWorkspaceStore(CreateWorkspace(copy));

		Assert.AreSequenceEqual([12], [.. Load(copied, Path.Combine(copy.Path, "lib", "util.lua"))]);
	}

	[TestMethod]
	public void WhereCaseIsIgnored_TwoSpellingsOfADocumentShareOneEntry()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory, LocalPathComparisonPolicy.CaseInsensitive);
		var store = new BookmarkWorkspaceStore(workspace);

		store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "Lib", "Util.lua")), [1]);
		store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "lib", "util.LUA")), [2]);

		Assert.AreSequenceEqual([2], [.. Load(store, Path.Combine(directory.Path, "LIB", "UTIL.lua"))]);

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));

		Assert.AreEqual(1, file.RootElement.GetProperty("documents").EnumerateObject().Count());
	}

	[TestMethod]
	public void WhereCaseMatters_TwoSpellingsOfADocumentAreTwoEntries()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory, LocalPathComparisonPolicy.CaseSensitive));

		store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "util.lua")), [1]);
		store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "UTIL.lua")), [2]);

		Assert.AreSequenceEqual([1], [.. Load(store, Path.Combine(directory.Path, "util.lua"))]);
		Assert.AreSequenceEqual([2], [.. Load(store, Path.Combine(directory.Path, "UTIL.lua"))]);
	}

	[TestMethod]
	[DataRow("untitled:Untitled-1")]
	[DataRow("git:/repo/script.lua?ref=HEAD")]
	[DataRow("inmemory://model/1")]
	public void ADocumentThatIsNoFile_ReportsFailureAndWritesNothing(string documentUri)
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		DocumentUri withoutFile = TestDocumentUris.Of(documentUri);

		Assert.IsFalse(store.TrySave(withoutFile, [1]));
		Assert.IsFalse(store.TryLoad(withoutFile, out IReadOnlyList<int> loaded));
		Assert.IsEmpty(loaded);
		Assert.IsFalse(store.TryRename(withoutFile, TestDocumentUris.Of(directory.GetFilePath("b.lua"))));
		Assert.IsFalse(store.TryRename(TestDocumentUris.Of(directory.GetFilePath("a.lua")), withoutFile));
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
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);
		Directory.CreateDirectory(workspace.StateFolderPath);
		File.WriteAllText(FileOf(workspace), content);
		string document = directory.GetFilePath("a.lua");

		Assert.IsFalse(store.TryLoad(TestDocumentUris.Of(document), out IReadOnlyList<int> loaded));
		Assert.IsEmpty(loaded);
		Assert.IsFalse(store.TrySave(TestDocumentUris.Of(document), [1]));
		Assert.IsFalse(store.TrySave(TestDocumentUris.Of(document), []));
		Assert.IsFalse(store.TryRename(TestDocumentUris.Of(document), TestDocumentUris.Of(directory.GetFilePath("b.lua"))));

		Assert.AreEqual(content, File.ReadAllText(FileOf(workspace)));
		Assert.IsEmpty(Directory.GetFiles(workspace.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public void AFailure_IsLoggedWithItsOutcomeWhereTheStoreTurnsItIntoFalse()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		using var logger = new RecordingLogger();

		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace, logger);

		Directory.CreateDirectory(workspace.StateFolderPath);
		File.WriteAllText(FileOf(workspace), "{ this is not json");

		DocumentUri document = TestDocumentUris.Of(directory.GetFilePath("a.lua"));

		Assert.IsFalse(store.TryLoad(document, out _));
		Assert.IsFalse(store.TrySave(document, [1]));

		Assert.HasCount(2, logger.Entries);
		Assert.IsTrue(logger.Entries.All(entry => entry.Level == LogLevel.Warning));
		Assert.Contains("could not be read", logger.Messages[0]);
		Assert.Contains("was not written", logger.Messages[1]);
	}

	[TestMethod]
	public void ASuccessfulOperation_LogsNothing()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		using var logger = new RecordingLogger();

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory), logger);
		DocumentUri document = TestDocumentUris.Of(directory.GetFilePath("a.lua"));

		Assert.IsTrue(store.TrySave(document, [3]));
		Assert.IsTrue(store.TryLoad(document, out _));
		Assert.IsTrue(store.TryRename(document, TestDocumentUris.Of(directory.GetFilePath("b.lua"))));

		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void ASave_KeepsThePropertiesOfTheFileThatThisVersionDoesNotKnow()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);
		Directory.CreateDirectory(workspace.StateFolderPath);
		File.WriteAllText(FileOf(workspace), "{\"version\": 1, \"documents\": {}, \"folds\": {\"a.lua\": [4, 5]}}");

		Assert.IsTrue(store.TrySave(TestDocumentUris.Of(directory.GetFilePath("a.lua")), [1]));

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));

		Assert.AreEqual(5, file.RootElement.GetProperty("folds").GetProperty("a.lua")[1].GetInt32());
		Assert.AreSequenceEqual([1], [.. Load(store, directory.GetFilePath("a.lua"))]);
	}

	[TestMethod]
	public void AnEntryThatAHandEditMadeNullOrUnsorted_LoadsAsTheNormalizedSet()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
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
		using var directory = new TemporaryFolder("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string oldId = directory.GetFilePath("old.lua");
		string newId = Path.Combine(directory.Path, "lib", "new.lua");
		string other = directory.GetFilePath("other.lua");

		store.TrySave(TestDocumentUris.Of(oldId), [4, 2]);
		store.TrySave(TestDocumentUris.Of(other), [1]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(oldId), TestDocumentUris.Of(newId)));

		Assert.AreSequenceEqual([2, 4], [.. Load(store, newId)]);
		Assert.IsEmpty(Load(store, oldId));
		Assert.AreSequenceEqual([1], [.. Load(store, other)]);
	}

	[TestMethod]
	public void TryRename_WhenNothingIsStoredForTheOldDocument_ClearsWhatTheNewOneHeld()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string newId = directory.GetFilePath("new.lua");
		string other = directory.GetFilePath("other.lua");

		// The document that had these bookmarks was deleted without a store call, so its entry is stale when another document takes the name.
		store.TrySave(TestDocumentUris.Of(newId), [7]);
		store.TrySave(TestDocumentUris.Of(other), [2]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(directory.GetFilePath("never-saved.lua")), TestDocumentUris.Of(newId)));

		Assert.IsEmpty(Load(store, newId));
		Assert.AreSequenceEqual([2], [.. Load(store, other)]);
	}

	[TestMethod]
	public void TryRename_WhenNoFileExists_SucceedsAndCreatesNone()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);

		Assert.IsTrue(
			new BookmarkWorkspaceStore(workspace).TryRename(
				TestDocumentUris.Of(directory.GetFilePath("a.lua")),
				TestDocumentUris.Of(directory.GetFilePath("b.lua"))
			)
		);

		Assert.IsFalse(Directory.Exists(workspace.StateFolderPath));
	}

	[TestMethod]
	public void TryRename_WhenTheNewDocumentHoldsNumbers_ReplacesThemWithTheOldOnes()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string oldId = directory.GetFilePath("old.lua");
		string newId = directory.GetFilePath("new.lua");

		store.TrySave(TestDocumentUris.Of(oldId), [1]);
		store.TrySave(TestDocumentUris.Of(newId), [8, 9]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(oldId), TestDocumentUris.Of(newId)));

		Assert.AreSequenceEqual([1], [.. Load(store, newId)]);
		Assert.IsEmpty(Load(store, oldId));
	}

	[TestMethod]
	public void TryRename_OfADocumentToItself_SucceedsAndChangesNothing()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string documentId = directory.GetFilePath("a.lua");
		store.TrySave(TestDocumentUris.Of(documentId), [3]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(documentId), TestDocumentUris.Of(documentId)));

		Assert.AreSequenceEqual([3], [.. Load(store, documentId)]);
	}

	[TestMethod]
	public void TryRename_ToASpellingThatDiffersInCaseOnly_WhereCaseIsIgnored_KeepsTheEntry()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory, LocalPathComparisonPolicy.CaseInsensitive));

		store.TrySave(TestDocumentUris.Of(directory.GetFilePath("a.lua")), [3]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(directory.GetFilePath("a.lua")), TestDocumentUris.Of(directory.GetFilePath("A.LUA"))));

		Assert.AreSequenceEqual([3], [.. Load(store, directory.GetFilePath("A.LUA"))]);
	}

	[TestMethod]
	public void TryRename_FromInsideTheRootToOutsideIt_KeysTheEntryByTheFullPath()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		using var elsewhere = new TemporaryFolder("bookmark-elsewhere-");

		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string inside = directory.GetFilePath("a.lua");
		string outside = elsewhere.GetFilePath("a.lua");

		store.TrySave(TestDocumentUris.Of(inside), [5]);

		Assert.IsTrue(store.TryRename(TestDocumentUris.Of(inside), TestDocumentUris.Of(outside)));

		Assert.AreSequenceEqual([5], [.. Load(store, outside)]);
		Assert.IsEmpty(Load(store, inside));
	}

	[TestMethod]
	public async Task TheAsyncMembers_SaveLoadAndRenameLikeTheSynchronousOnes()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		DocumentUri oldUri = TestDocumentUris.Of(directory.GetFilePath("old.lua"));
		DocumentUri newUri = TestDocumentUris.Of(directory.GetFilePath("new.lua"));

		Assert.IsTrue(await store.TrySaveAsync(oldUri, [5, 2]));

		BookmarkLoadResult loaded = await store.LoadAsync(oldUri);

		Assert.IsTrue(loaded.Succeeded);
		Assert.AreSequenceEqual([2, 5], [.. loaded.LineNumbers]);

		Assert.IsTrue(await store.TryRenameAsync(oldUri, newUri));

		Assert.AreSequenceEqual([2, 5], [.. (await store.LoadAsync(newUri)).LineNumbers]);
		Assert.IsEmpty((await store.LoadAsync(oldUri)).LineNumbers);
	}

	[TestMethod]
	public async Task TheAsyncMembers_AFailureReportsFalse_AndAnUnreadableFileFailsTheLoad()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		DocumentUri document = TestDocumentUris.Of(directory.GetFilePath("a.lua"));

		Directory.CreateDirectory(workspace.StateFolderPath);
		File.WriteAllText(FileOf(workspace), "not json");

		Assert.IsFalse((await store.LoadAsync(document)).Succeeded);
		Assert.IsFalse(await store.TrySaveAsync(document, [1]));
		Assert.IsFalse(await store.TryRenameAsync(document, TestDocumentUris.Of(directory.GetFilePath("b.lua"))));
		Assert.IsFalse((await store.LoadAsync(TestDocumentUris.Of("untitled:Untitled-1"))).Succeeded);
	}

	[TestMethod]
	public async Task TheAsyncMembers_ACanceledToken_CancelsTheTask()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));
		using var canceled = new CancellationTokenSource();

		DocumentUri document = TestDocumentUris.Of(directory.GetFilePath("a.lua"));

		Assert.IsTrue(store.TrySave(document, [4]));

		await canceled.CancelAsync();

		Task<BookmarkLoadResult> load = store.LoadAsync(document, canceled.Token);
		Task<bool> save = store.TrySaveAsync(document, [1], canceled.Token);

		await Assert.ThrowsAsync<OperationCanceledException>(() => load);
		await Assert.ThrowsAsync<OperationCanceledException>(() => save);

		Assert.IsTrue(load.IsCanceled);
		Assert.IsTrue(save.IsCanceled);

		Assert.AreSequenceEqual([4], [.. Load(store, directory.GetFilePath("a.lua"))]);
	}

	[TestMethod]
	public void TryRenameFolder_MovesEveryEntryBelowTheFolderInOnePublish()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string oldFolder = Path.Combine(directory.Path, "old");
		string newFolder = Path.Combine(directory.Path, "moved", "new");

		store.TrySave(TestDocumentUris.Of(Path.Combine(oldFolder, "a.lua")), [1]);
		store.TrySave(TestDocumentUris.Of(Path.Combine(oldFolder, "sub", "b.lua")), [2, 3]);
		store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "older", "c.lua")), [4]);
		store.TrySave(TestDocumentUris.Of(directory.GetFilePath("d.lua")), [5]);

		Assert.IsTrue(store.TryRenameFolder(TestDocumentUris.Of(oldFolder), TestDocumentUris.Of(newFolder)));

		Assert.AreSequenceEqual([1], [.. Load(store, Path.Combine(newFolder, "a.lua"))]);
		Assert.AreSequenceEqual([2, 3], [.. Load(store, Path.Combine(newFolder, "sub", "b.lua"))]);
		Assert.IsEmpty(Load(store, Path.Combine(oldFolder, "a.lua")));
		Assert.IsEmpty(Load(store, Path.Combine(oldFolder, "sub", "b.lua")));

		// A sibling that shares the name prefix of the folder is no document of it.
		Assert.AreSequenceEqual([4], [.. Load(store, Path.Combine(directory.Path, "older", "c.lua"))]);
		Assert.AreSequenceEqual([5], [.. Load(store, directory.GetFilePath("d.lua"))]);
	}

	[TestMethod]
	public void TryRenameFolder_WritesTheFileOnce()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		string oldFolder = Path.Combine(directory.Path, "old");

		for (int index = 0; index < 5; index++)
			store.TrySave(TestDocumentUris.Of(Path.Combine(oldFolder, $"{index}.lua")), [index + 1]);

		// One save is one publish of the file, however the file system reports a publish, so it calibrates the count.
		int onePublish = CountFileEvents(workspace, () => store.TrySave(TestDocumentUris.Of(directory.GetFilePath("other.lua")), [1]));

		Assert.IsGreaterThan(0, onePublish);

		// The count tells a loop from one update: five saves publish the file five times.
		int fivePublishes = CountFileEvents(
			workspace,
			() =>
			{
				for (int index = 0; index < 5; index++)
					store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "loop", $"{index}.lua")), [index + 1]);
			}
		);

		Assert.IsGreaterThan(onePublish * 2, fivePublishes);

		int folderPublishes = CountFileEvents(
			workspace,
			() => Assert.IsTrue(store.TryRenameFolder(TestDocumentUris.Of(oldFolder), TestDocumentUris.Of(Path.Combine(directory.Path, "new"))))
		);

		Assert.AreEqual(onePublish, folderPublishes, "Five documents moved in one publish, not five.");

		using var file = JsonDocument.Parse(File.ReadAllBytes(FileOf(workspace)));
		string[] keys = [.. file.RootElement.GetProperty("documents").EnumerateObject().Select(property => property.Name)];

		Assert.AreEqual(11, keys.Length);
		Assert.AreEqual(5, keys.Count(key => key.StartsWith("new/", StringComparison.Ordinal)));
	}

	// Counts the events that the file system raises in the state folder while the action runs, and waits until they stop.
	private static int CountFileEvents(WorkspaceStateStore workspace, Action action)
	{
		int count = 0;

		using var watcher = new FileSystemWatcher(workspace.StateFolderPath)
		{
			NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
		};

		watcher.Created += (_, _) => Interlocked.Increment(ref count);
		watcher.Changed += (_, _) => Interlocked.Increment(ref count);
		watcher.Renamed += (_, _) => Interlocked.Increment(ref count);
		watcher.Deleted += (_, _) => Interlocked.Increment(ref count);
		watcher.EnableRaisingEvents = true;

		action();

		int previous = -1;

		while (previous != Volatile.Read(ref count))
		{
			previous = Volatile.Read(ref count);
			Thread.Sleep(300);
		}

		return count;
	}

	[TestMethod]
	public void TryRenameFolder_AFolderWithNoEntry_SucceedsAndCreatesNoFile()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		Assert.IsTrue(
			store.TryRenameFolder(
				TestDocumentUris.Of(Path.Combine(directory.Path, "old")),
				TestDocumentUris.Of(Path.Combine(directory.Path, "new"))
			)
		);

		Assert.IsFalse(File.Exists(FileOf(workspace)));
	}

	[TestMethod]
	public void TryRenameFolder_ToTheSameFolder_ChangesNothing()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string document = Path.Combine(directory.Path, "old", "a.lua");
		store.TrySave(TestDocumentUris.Of(document), [1]);

		DocumentUri folder = TestDocumentUris.Of(Path.Combine(directory.Path, "old"));

		Assert.IsTrue(store.TryRenameFolder(folder, folder));
		Assert.AreSequenceEqual([1], [.. Load(store, document)]);
	}

	[TestMethod]
	public void TryRenameFolder_WhereCaseIsIgnored_MovesTheEntriesWhateverTheSpellingOfTheFolder()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory, LocalPathComparisonPolicy.CaseInsensitive));

		store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "Old", "a.lua")), [1]);

		Assert.IsTrue(
			store.TryRenameFolder(
				TestDocumentUris.Of(Path.Combine(directory.Path, "OLD")),
				TestDocumentUris.Of(Path.Combine(directory.Path, "new"))
			)
		);

		Assert.AreSequenceEqual([1], [.. Load(store, Path.Combine(directory.Path, "new", "a.lua"))]);
		Assert.IsEmpty(Load(store, Path.Combine(directory.Path, "Old", "a.lua")));
	}

	[TestMethod]
	public void TryRemoveFolder_RemovesEveryEntryBelowTheFolderAndKeepsTheOthers()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		string folder = Path.Combine(directory.Path, "gone");

		store.TrySave(TestDocumentUris.Of(Path.Combine(folder, "a.lua")), [1]);
		store.TrySave(TestDocumentUris.Of(Path.Combine(folder, "sub", "b.lua")), [2]);
		store.TrySave(TestDocumentUris.Of(Path.Combine(directory.Path, "gone-not", "c.lua")), [3]);

		Assert.IsTrue(store.TryRemoveFolder(TestDocumentUris.Of(folder)));

		Assert.IsEmpty(Load(store, Path.Combine(folder, "a.lua")));
		Assert.IsEmpty(Load(store, Path.Combine(folder, "sub", "b.lua")));
		Assert.AreSequenceEqual([3], [.. Load(store, Path.Combine(directory.Path, "gone-not", "c.lua"))]);
	}

	[TestMethod]
	public void TryRemoveFolder_AFolderWithNoEntry_SucceedsAndCreatesNoFile()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		WorkspaceStateStore workspace = CreateWorkspace(directory);
		var store = new BookmarkWorkspaceStore(workspace);

		Assert.IsTrue(store.TryRemoveFolder(TestDocumentUris.Of(Path.Combine(directory.Path, "gone"))));
		Assert.IsFalse(File.Exists(FileOf(workspace)));
	}

	[TestMethod]
	public void TryRemove_RemovesTheEntryOfTheDocumentOnly()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		store.TrySave(TestDocumentUris.Of(directory.GetFilePath("a.lua")), [1]);
		store.TrySave(TestDocumentUris.Of(directory.GetFilePath("b.lua")), [2]);

		Assert.IsTrue(store.TryRemove(TestDocumentUris.Of(directory.GetFilePath("a.lua"))));
		Assert.IsEmpty(Load(store, directory.GetFilePath("a.lua")));
		Assert.AreSequenceEqual([2], [.. Load(store, directory.GetFilePath("b.lua"))]);
	}

	[TestMethod]
	[DataRow("untitled:Untitled-1")]
	[DataRow("git:/repo/folder?ref=HEAD")]
	public void TheFolderMembers_AFolderThatIsNoFile_ReportFalse(string folderUri)
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		DocumentUri folder = TestDocumentUris.Of(folderUri);

		Assert.IsFalse(store.TryRenameFolder(folder, TestDocumentUris.Of(directory.Path)));
		Assert.IsFalse(store.TryRenameFolder(TestDocumentUris.Of(directory.Path), folder));
		Assert.IsFalse(store.TryRemoveFolder(folder));
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		using var directory = new TemporaryFolder("bookmark-workspace-");
		var store = new BookmarkWorkspaceStore(CreateWorkspace(directory));

		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySaveAsync(null!, [1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySaveAsync(TestDocumentUris.Of("a.lua"), null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.LoadAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRenameAsync(null!, TestDocumentUris.Of("b.lua")));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRenameFolder(null!, TestDocumentUris.Of("b")));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRemoveFolder(null!));

		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave(null!, [1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySave(TestDocumentUris.Of("a.lua"), null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryLoad(null!, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename(null!, TestDocumentUris.Of("b.lua")));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.TryRename(TestDocumentUris.Of("a.lua"), null!));
	}
}
