using System.Text.Json.Nodes;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the save that merges the document with a file another process changed, instead of refusing it.
/// </summary>
[TestClass]
public sealed class JsonDocumentStoreMergeTests
{
	private static readonly JsonDocumentStoreOptions s_merge = new()
	{
		ConflictPolicy = JsonDocumentConflictPolicy.Merge,
		SetProperties = ["Recent"],
	};

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static JsonDocumentStore<FakeEvolvingSettings> CreateStore(
		string path,
		JsonDocumentStoreOptions? options = null,
		JsonDocumentStoreTestHooks? testHooks = null
	)
	{
		return new(
			filePath: path,
			typeInfo: FakeEvolvingSettings.TypeInfo,
			createDefaults: static () => new FakeEvolvingSettings(),
			normalize: FakeEvolvingSettings.Clamp,
			options: options ?? s_merge,
			writer: new AtomicFileWriter(),
			testHooks
		);
	}

	private async Task<JsonObject> ReadFileAsync(string path) => (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!;

	private static string[] Strings(JsonNode? list) => [.. ((JsonArray)list!).Select(member => (string)member!)];

	// A store that saved the first document and a second store that loaded it, so the two hold the same file.
	private async Task<(JsonDocumentStore<FakeEvolvingSettings> First, JsonDocumentStore<FakeEvolvingSettings> Second)> CreateSharedFileAsync(
		string path,
		FakeEvolvingSettings initial
	)
	{
		JsonDocumentStore<FakeEvolvingSettings> first = CreateStore(path);
		await first.SaveAsync(initial, Token);

		JsonDocumentStore<FakeEvolvingSettings> second = CreateStore(path);
		await second.LoadAsync(Token);

		return (first, second);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreAddedToASet_KeepsBothAdditions()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> first, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings { Recent = ["one"] }
		);

		first.Current.Recent.Add("from the first");
		await first.SaveAsync(first.Current, Token);

		second.Current.Recent.Add("from the second");
		JsonDocumentSaveResult saved = await second.SaveAsync(second.Current, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Merged, saved.Outcome);

		Assert.AreSequenceEqual(["one", "from the first", "from the second"], Strings((await ReadFileAsync(path))["Recent"]));
		Assert.AreSequenceEqual(["one", "from the first", "from the second"], second.Current.Recent);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreRemovedFromASet_DoesNotBringTheMemberBack()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> first, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings { Recent = ["a", "b", "c"] }
		);

		first.Current.Recent.Remove("b");
		await first.SaveAsync(first.Current, Token);

		second.Current.Recent.Remove("c");
		second.Current.Name = "second";
		await second.SaveAsync(second.Current, Token);

		Assert.AreSequenceEqual(["a"], Strings((await ReadFileAsync(path))["Recent"]));
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreChangedADifferentProperty_KeepsThatChangeAndSavesItsOwn()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> first, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		first.Current.Size = 50;
		await first.SaveAsync(first.Current, Token);

		second.Current.Name = "mine";
		await second.SaveAsync(second.Current, Token);

		JsonObject written = await ReadFileAsync(path);

		Assert.AreEqual(50, (int)written["Size"]!);
		Assert.AreEqual("mine", (string)written["Name"]!);
		Assert.AreEqual(50, second.Current.Size);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreChangedTheSameProperty_KeepsTheValueOfTheSavingStore()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> first, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		first.Current.Name = "first";
		await first.SaveAsync(first.Current, Token);

		second.Current.Name = "second";
		await second.SaveAsync(second.Current, Token);

		Assert.AreEqual("second", (string)(await ReadFileAsync(path))["Name"]!);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreRemovedAnEntryOfAMap_KeepsItRemoved()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> first, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings { Shortcuts = { ["open"] = "Ctrl+O", ["save"] = "Ctrl+S" } }
		);

		first.Current.Shortcuts.Remove("open");
		await first.SaveAsync(first.Current, Token);

		second.Current.Shortcuts["save"] = "Ctrl+Shift+S";
		await second.SaveAsync(second.Current, Token);

		var shortcuts = (JsonObject)(await ReadFileAsync(path))["Shortcuts"]!;

		Assert.IsFalse(shortcuts.ContainsKey("open"));
		Assert.AreEqual("Ctrl+Shift+S", (string)shortcuts["save"]!);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreChangedTheFile_RaisesChangedWithTheMergedDocument()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> first, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		List<JsonDocumentLoadResult<FakeEvolvingSettings>> changes = [];

		second.Changed += (_, e) => changes.Add(e.Load);

		first.Current.Size = 50;
		await first.SaveAsync(first.Current, Token);

		second.Current.Name = "mine";
		await second.SaveAsync(second.Current, Token);

		Assert.HasCount(1, changes);
		Assert.AreEqual(JsonDocumentLoadOutcome.Read, changes[0].Outcome);
		Assert.AreEqual(50, changes[0].Value.Size);
		Assert.AreEqual("mine", changes[0].Value.Name);
		Assert.AreSame(second.Current, changes[0].Value);
	}

	[TestMethod]
	public async Task SaveAsync_OverAFileTheStoreSawLast_SavesTheDocumentItWasGivenAndRaisesNothing()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path);
		int raised = 0;

		store.Changed += (_, _) => raised++;

		var document = new FakeEvolvingSettings { Name = "mine" };
		JsonDocumentSaveResult saved = await store.SaveAsync(document, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.AreSame(document, store.Current);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public async Task SaveAsync_OverAFileWithAPropertyTheDocumentDoesNotKnow_KeepsThatProperty()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"x","FromALaterBuild":{"Depth":[1,2]}}""", Token);
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path);

		await store.LoadAsync(Token);
		store.Current.Size = 30;
		JsonDocumentSaveResult saved = await store.SaveAsync(store.Current, Token);

		JsonObject written = await ReadFileAsync(path);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual(30, (int)written["Size"]!);
		Assert.AreEqual(2, (int)written["FromALaterBuild"]!["Depth"]![1]!);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherProcessDeletedTheFile_WritesTheDocumentAgain()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> _, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		File.Delete(path);

		second.Current.Name = "mine";
		await second.SaveAsync(second.Current, Token);

		Assert.AreEqual("mine", (string)(await ReadFileAsync(path))["Name"]!);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherProcessBrokeTheFile_EndsAsAConflictAndRejectsTheFile()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> _, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		await File.WriteAllTextAsync(path, "{ a hand edit with a mistake", Token);

		JsonDocumentSaveResult saved = await second.SaveAsync(second.Current, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, saved.Outcome);
		Assert.IsNotNull(second.RejectionReason);
		Assert.AreEqual("{ a hand edit with a mistake", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherProcessWroteAValueTheDocumentCannotTake_EndsAsAConflictAndRejectsTheFile()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> _, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		await File.WriteAllTextAsync(path, """{"Size":"large"}""", Token);

		second.Current.Name = "mine";
		JsonDocumentSaveResult saved = await second.SaveAsync(second.Current, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, saved.Outcome);
		Assert.IsNotNull(second.RejectionReason);
		Assert.AreEqual("""{"Size":"large"}""", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task SaveAsync_WhenAnotherWriterWinsTheRaceOnce_MergesAgainOverTheNewFile()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		int reads = 0;
		bool racing = false;

		var hooks = new JsonDocumentStoreTestHooks
		{
			AfterMergeRead = async attempt =>
			{
				if (!racing)
					return;

				reads++;

				if (attempt == 1)
					await File.WriteAllTextAsync(path, """{"Name":"base","Size":77}""", Token);
			},
		};

		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path, testHooks: hooks);
		await store.SaveAsync(new FakeEvolvingSettings { Name = "base" }, Token);
		racing = true;

		store.Current.Name = "mine";
		JsonDocumentSaveResult saved = await store.SaveAsync(store.Current, Token);

		JsonObject written = await ReadFileAsync(path);

		Assert.AreEqual(JsonDocumentSaveOutcome.Merged, saved.Outcome);
		Assert.AreEqual(2, reads);
		Assert.AreEqual(77, (int)written["Size"]!);
		Assert.AreEqual("mine", (string)written["Name"]!);
	}

	[TestMethod]
	public async Task SaveAsync_WhenAnotherWriterWinsEveryRace_EndsAsAConflict()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		int writes = 0;
		bool racing = false;

		var hooks = new JsonDocumentStoreTestHooks
		{
			AfterMergeRead = async _ =>
			{
				if (racing)
					await File.WriteAllTextAsync(path, $$"""{"Size":{{++writes}}}""", Token);
			},
		};

		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path, testHooks: hooks);
		await store.SaveAsync(new FakeEvolvingSettings(), Token);
		racing = true;

		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeEvolvingSettings { Name = "mine" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, saved.Outcome);
		Assert.AreEqual(3, writes, "The merge starts over twice and then gives up.");
		Assert.AreEqual(3, store.Current.Size, "The store takes over what the file holds.");
	}

	[TestMethod]
	public async Task SaveAsync_WithACanceledToken_ReportsCanceledAndWritesNothing()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		(JsonDocumentStore<FakeEvolvingSettings> _, JsonDocumentStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		string before = await File.ReadAllTextAsync(path, Token);

		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		JsonDocumentSaveResult saved = await second.SaveAsync(new FakeEvolvingSettings { Name = "never" }, canceled.Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Canceled, saved.Outcome);
		Assert.AreEqual(before, await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task SaveAsync_UnderRefuse_StillEndsAsAConflictAfterAnotherStoreChangedTheFile()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");

		JsonDocumentStore<FakeEvolvingSettings> first = CreateStore(path, JsonDocumentStoreOptions.Default);
		JsonDocumentStore<FakeEvolvingSettings> second = CreateStore(path, JsonDocumentStoreOptions.Default);

		await first.SaveAsync(new FakeEvolvingSettings(), Token);
		await second.LoadAsync(Token);
		await first.SaveAsync(new FakeEvolvingSettings { Size = 50 }, Token);

		JsonDocumentSaveResult saved = await second.SaveAsync(new FakeEvolvingSettings { Name = "mine" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, saved.Outcome);
		Assert.AreEqual(50, (int)(await ReadFileAsync(path))["Size"]!);
	}

	[TestMethod]
	public void Options_WithANullSetName_Throw() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new JsonDocumentStoreOptions { SetProperties = [null!] });
}
