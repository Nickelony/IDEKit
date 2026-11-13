using System.Text;
using System.Text.Json.Nodes;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>Covers the version of a settings file: the upgrade steps, the version a save writes, and the files from a newer build.</summary>
[TestClass]
public sealed class JsonDocumentStoreUpgradeTests
{
	// Version 0 held the name as "Title" and the size as "Width"; version 1 renamed the title; version 2 renamed the width.
	private static readonly IReadOnlyList<Action<JsonObject>> s_upgrades =
	[
		static document => Rename(document, from: "Title", to: "Name"),
		static document => Rename(document, from: "Width", to: "Size"),
	];

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static void Rename(JsonObject document, string from, string to)
	{
		if (document.TryGetPropertyValue(from, out JsonNode? value))
		{
			document.Remove(from);
			document[to] = value;
		}
	}

	private static JsonDocumentStore<FakeEvolvingSettings> CreateStore(string path, JsonDocumentStoreOptions? options = null)
	{
		return new(
			filePath: path,
			typeInfo: FakeEvolvingSettings.TypeInfo,
			createDefaults: static () => new FakeEvolvingSettings(),
			normalize: FakeEvolvingSettings.Clamp,
			options: options ?? new JsonDocumentStoreOptions { Upgrades = s_upgrades },
			writer: new AtomicFileWriter()
		);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileWithoutAVersion_RunsEveryStepInOrder()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Title":"tomb","Width":42}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual("tomb", load.Value.Name);
		Assert.AreEqual(42, load.Value.Size);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileAtAnEarlierVersion_RunsTheStepsFromThatVersionOnly()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"version":1,"Title":"stays","Width":42}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path).LoadAsync(Token);

		Assert.AreEqual("default", load.Value.Name, "The step that renames Title belongs to version 0.");
		Assert.AreEqual(42, load.Value.Size);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileAtTheCurrentVersion_RunsNoStep()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"version":2,"Title":"stays","Width":42}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path).LoadAsync(Token);

		Assert.AreEqual("default", load.Value.Name);
		Assert.AreEqual(10, load.Value.Size);
	}

	[TestMethod]
	public async Task SaveAsync_WritesTheVersionAsTheFirstProperty()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");

		await CreateStore(path).SaveAsync(new FakeEvolvingSettings { Name = "tomb" }, Token);

		var written = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!;

		Assert.AreEqual("version", written.First().Key);
		Assert.AreEqual(2, (int)written["version"]!);
		Assert.AreEqual("tomb", (string)written["Name"]!);
	}

	[TestMethod]
	public async Task SaveAsync_OverAFileOfAnEarlierVersion_WritesTheDocumentAtTheCurrentVersion()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Title":"tomb","Width":42}""", Token);
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path);

		await store.LoadAsync(Token);
		JsonDocumentSaveResult saved = await store.SaveAsync(store.Current, Token);

		var written = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!;

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual(2, (int)written["version"]!);
		Assert.AreEqual("tomb", (string)written["Name"]!);
		Assert.AreEqual(42, (int)written["Size"]!);
		Assert.IsFalse(written.ContainsKey("Title"));
	}

	[TestMethod]
	public async Task SaveAsync_ThenLoadAsyncInAnotherStore_RunsNoStep()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		int runs = 0;

		var options = new JsonDocumentStoreOptions { Upgrades = [.. s_upgrades, _ => runs++] };

		await CreateStore(path, options).SaveAsync(new FakeEvolvingSettings { Name = "tomb" }, Token);
		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, options).LoadAsync(Token);

		Assert.AreEqual(0, runs);
		Assert.AreEqual("tomb", load.Value.Name);
	}

	[TestMethod]
	[DataRow("""{"version":"two"}""")]
	[DataRow("""{"version":-1}""")]
	[DataRow("""{"version":1.5}""")]
	[DataRow("""{"version":null}""")]
	public async Task LoadAsync_OfAVersionThatIsNoWholeNumber_RejectsTheFile(string json)
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, json, Token);
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await store.LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Rejected, load.Outcome);
		StringAssert.Contains(load.RejectionReason, "not a whole number");

		Assert.AreEqual(JsonDocumentSaveOutcome.Rejected, (await store.SaveAsync(new FakeEvolvingSettings(), Token)).Outcome);
		Assert.AreEqual(json, await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task LoadAsync_OfAStepThatThrows_RejectsTheFileAndNamesTheStep()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Title":"tomb"}""", Token);

		var options = new JsonDocumentStoreOptions { Upgrades = [static _ => throw new InvalidOperationException("no Width")] };

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, options).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Rejected, load.Outcome);

		StringAssert.Contains(load.RejectionReason, "from version 0 failed");
		StringAssert.Contains(load.RejectionReason, "no Width");

		Assert.IsInstanceOfType<InvalidOperationException>(load.Exception);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileFromANewerVersion_RejectsItAndKeepsItByteForByte()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		byte[] original = Encoding.UTF8.GetBytes("""{"version":7,"Name":"from the future","Fancy":true}""");

		await File.WriteAllBytesAsync(path, original, Token);
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await store.LoadAsync(Token);
		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeEvolvingSettings(), Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Rejected, load.Outcome);
		StringAssert.Contains(load.RejectionReason, "newer version");
		Assert.AreEqual(JsonDocumentSaveOutcome.Rejected, saved.Outcome);
		CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(path, Token));
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileFromANewerVersion_UnderMerge_ReadsItAndKeepsItsVersionAndItsUnknownProperties()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"version":7,"Name":"from the future","Fancy":true}""", Token);

		var options = new JsonDocumentStoreOptions { Upgrades = s_upgrades, ConflictPolicy = JsonDocumentConflictPolicy.Merge };
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path, options);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await store.LoadAsync(Token);
		store.Current.Size = 30;
		JsonDocumentSaveResult saved = await store.SaveAsync(store.Current, Token);

		var written = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!;

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual("from the future", load.Value.Name);
		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual(7, (int)written["version"]!);
		Assert.IsTrue((bool)written["Fancy"]!);
		Assert.AreEqual(30, (int)written["Size"]!);
	}

	[TestMethod]
	public async Task LoadAsync_WithoutUpgradeSteps_TreatsAVersionPropertyAsAnyOtherProperty()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"version":"anything","Name":"x"}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, JsonDocumentStoreOptions.Default).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual("x", load.Value.Name);
	}

	[TestMethod]
	public async Task SaveAsync_WithoutUpgradeSteps_WritesNoVersion()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");

		await CreateStore(path, JsonDocumentStoreOptions.Default).SaveAsync(new FakeEvolvingSettings(), Token);

		Assert.IsFalse(((JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!).ContainsKey("version"));
	}

	[TestMethod]
	public async Task VersionPropertyName_NamesThePropertyTheVersionIsStoredIn()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Schema":1,"Title":"stays"}""", Token);
		var options = new JsonDocumentStoreOptions { Upgrades = s_upgrades, VersionPropertyName = "Schema" };
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path, options);

		await store.LoadAsync(Token);
		await store.SaveAsync(store.Current, Token);

		var written = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!;

		Assert.AreEqual(2, (int)written["Schema"]!);
		Assert.AreEqual("default", store.Current.Name);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileWithAByteOrderMark_ReadsIt()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllBytesAsync(path, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("""{"Name":"bom"}""")], Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, JsonDocumentStoreOptions.Default).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual("bom", load.Value.Name);
	}

	[TestMethod]
	public void Options_WithANullStep_Throw() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new JsonDocumentStoreOptions { Upgrades = [null!] });

	[TestMethod]
	public void Options_WithABlankVersionPropertyName_Throw() =>
		Assert.ThrowsExactly<ArgumentException>(() => _ = new JsonDocumentStoreOptions { VersionPropertyName = " " });
}
