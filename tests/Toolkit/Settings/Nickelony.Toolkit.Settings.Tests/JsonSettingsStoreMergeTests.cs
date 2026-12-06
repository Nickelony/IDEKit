using System.Text.Json.Nodes;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the save that merges the document with a file another process changed, instead of refusing it.
/// </summary>
[TestClass]
public sealed class JsonSettingsStoreMergeTests
{
	private static readonly JsonSettingsStoreOptions s_merge = new()
	{
		ConflictPolicy = JsonSettingsConflictPolicy.Merge,
		SetValuedProperties = ["Recent"],
	};

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static JsonSettingsStore<FakeEvolvingSettings> CreateStore(
		string path,
		JsonSettingsStoreOptions? options = null,
		JsonSettingsStoreTestHooks? testHooks = null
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
	private async Task<(JsonSettingsStore<FakeEvolvingSettings> First, JsonSettingsStore<FakeEvolvingSettings> Second)> CreateSharedFileAsync(
		string path,
		FakeEvolvingSettings initial
	)
	{
		JsonSettingsStore<FakeEvolvingSettings> first = CreateStore(path);
		await first.SaveAsync(initial, Token);

		JsonSettingsStore<FakeEvolvingSettings> second = CreateStore(path);
		await second.LoadAsync(Token);

		return (first, second);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreAddedToASet_KeepsBothAdditions()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> first, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings { Recent = ["one"] }
		);

		first.Current.Recent.Add("from the first");
		await first.SaveAsync(first.Current, Token);

		second.Current.Recent.Add("from the second");
		JsonSettingsSaveResult saved = await second.SaveAsync(second.Current, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Merged, saved.Outcome);

		Assert.AreSequenceEqual(["one", "from the first", "from the second"], Strings((await ReadFileAsync(path))["Recent"]));
		Assert.AreSequenceEqual(["one", "from the first", "from the second"], second.Current.Recent);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherStoreRemovedFromASet_DoesNotBringTheMemberBack()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> first, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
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
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> first, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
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
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> first, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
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
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> first, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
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
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> first, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		List<JsonSettingsLoadResult<FakeEvolvingSettings>> changes = [];

		second.Changed += (_, e) => changes.Add(e.Load);

		first.Current.Size = 50;
		await first.SaveAsync(first.Current, Token);

		second.Current.Name = "mine";
		await second.SaveAsync(second.Current, Token);

		Assert.HasCount(1, changes);
		Assert.AreEqual(JsonSettingsLoadOutcome.Read, changes[0].Outcome);
		Assert.AreEqual(50, changes[0].Value.Size);
		Assert.AreEqual("mine", changes[0].Value.Name);
		Assert.AreSame(second.Current, changes[0].Value);
	}

	[TestMethod]
	public async Task SaveAsync_OverAFileTheStoreSawLast_SavesTheDocumentItWasGivenAndRaisesNothing()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonSettingsStore<FakeEvolvingSettings> store = CreateStore(path);
		int raised = 0;

		store.Changed += (_, _) => raised++;

		var document = new FakeEvolvingSettings { Name = "mine" };
		JsonSettingsSaveResult saved = await store.SaveAsync(document, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Saved, saved.Outcome);
		Assert.AreNotSame(document, store.Current, "The store keeps a copy of its own.");
		Assert.AreEqual("mine", store.Current.Name);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public async Task SaveAsync_OverAFileWithAPropertyTheDocumentDoesNotKnow_KeepsThatProperty()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"x","FromALaterBuild":{"Depth":[1,2]}}""", Token);
		JsonSettingsStore<FakeEvolvingSettings> store = CreateStore(path);

		await store.LoadAsync(Token);
		store.Current.Size = 30;
		JsonSettingsSaveResult saved = await store.SaveAsync(store.Current, Token);

		JsonObject written = await ReadFileAsync(path);

		Assert.AreEqual(JsonSettingsSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual(30, (int)written["Size"]!);
		Assert.AreEqual(2, (int)written["FromALaterBuild"]!["Depth"]![1]!);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherProcessDeletedTheFile_WritesTheDocumentAgain()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> _, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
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
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> _, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		await File.WriteAllTextAsync(path, "{ a hand edit with a mistake", Token);

		JsonSettingsSaveResult saved = await second.SaveAsync(second.Current, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, saved.Outcome);
		Assert.IsNotNull(second.RejectionReason);
		Assert.AreEqual("{ a hand edit with a mistake", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task SaveAsync_AfterAnotherProcessWroteAValueTheDocumentCannotTake_EndsAsAConflictAndRejectsTheFile()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> _, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		await File.WriteAllTextAsync(path, """{"Size":"large"}""", Token);

		second.Current.Name = "mine";
		JsonSettingsSaveResult saved = await second.SaveAsync(second.Current, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, saved.Outcome);
		Assert.IsNotNull(second.RejectionReason);
		Assert.AreEqual("""{"Size":"large"}""", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task SaveAsync_WhenAnotherWriterWinsTheRaceOnce_MergesAgainOverTheNewFile()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		int reads = 0;
		bool racing = false;

		var hooks = new JsonSettingsStoreTestHooks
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

		JsonSettingsStore<FakeEvolvingSettings> store = CreateStore(path, testHooks: hooks);
		await store.SaveAsync(new FakeEvolvingSettings { Name = "base" }, Token);
		racing = true;

		store.Current.Name = "mine";
		JsonSettingsSaveResult saved = await store.SaveAsync(store.Current, Token);

		JsonObject written = await ReadFileAsync(path);

		Assert.AreEqual(JsonSettingsSaveOutcome.Merged, saved.Outcome);
		Assert.AreEqual(2, reads);
		Assert.AreEqual(77, (int)written["Size"]!);
		Assert.AreEqual("mine", (string)written["Name"]!);
	}

	[TestMethod]
	public async Task SaveAsync_WhenAnotherWriterWinsEveryRace_EndsAsAConflict()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		int writes = 0;
		bool racing = false;

		var hooks = new JsonSettingsStoreTestHooks
		{
			AfterMergeRead = async _ =>
			{
				if (racing)
					await File.WriteAllTextAsync(path, $$"""{"Size":{{++writes}}}""", Token);
			},
		};

		JsonSettingsStore<FakeEvolvingSettings> store = CreateStore(path, testHooks: hooks);
		await store.SaveAsync(new FakeEvolvingSettings(), Token);
		racing = true;

		JsonSettingsSaveResult saved = await store.SaveAsync(new FakeEvolvingSettings { Name = "mine" }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, saved.Outcome);
		Assert.AreEqual(3, writes, "The merge starts over twice and then gives up.");
		Assert.AreEqual(3, store.Current.Size, "The store takes over what the file holds.");
	}

	[TestMethod]
	public async Task SaveAsync_WithACanceledToken_ReportsCanceledAndWritesNothing()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		(JsonSettingsStore<FakeEvolvingSettings> _, JsonSettingsStore<FakeEvolvingSettings> second) = await CreateSharedFileAsync(
			path,
			new FakeEvolvingSettings()
		);

		string before = await File.ReadAllTextAsync(path, Token);

		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		JsonSettingsSaveResult saved = await second.SaveAsync(new FakeEvolvingSettings { Name = "never" }, canceled.Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Canceled, saved.Outcome);
		Assert.AreEqual(before, await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task SaveAsync_UnderRefuse_StillEndsAsAConflictAfterAnotherStoreChangedTheFile()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		JsonSettingsStore<FakeEvolvingSettings> first = CreateStore(path, JsonSettingsStoreOptions.Default);
		JsonSettingsStore<FakeEvolvingSettings> second = CreateStore(path, JsonSettingsStoreOptions.Default);

		await first.SaveAsync(new FakeEvolvingSettings(), Token);
		await second.LoadAsync(Token);
		await first.SaveAsync(new FakeEvolvingSettings { Size = 50 }, Token);

		JsonSettingsSaveResult saved = await second.SaveAsync(new FakeEvolvingSettings { Name = "mine" }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, saved.Outcome);
		Assert.AreEqual(50, (int)(await ReadFileAsync(path))["Size"]!);
	}

	[TestMethod]
	public void Options_WithANullSetName_Throw() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new JsonSettingsStoreOptions { SetValuedProperties = [null!] });
}
