using System.Text.Json.Nodes;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the properties whose value has a kind their member cannot take, and the policy that passes them over.
/// </summary>
[TestClass]
public sealed class JsonDocumentStoreMismatchTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static JsonDocumentStore<FakeEvolvingSettings> CreateStore(string path, JsonDocumentStoreOptions options)
	{
		return new(
			filePath: path,
			typeInfo: FakeEvolvingSettings.TypeInfo,
			createDefaults: static () => new FakeEvolvingSettings(),
			normalize: FakeEvolvingSettings.Clamp,
			options,
			writer: new AtomicFileWriter()
		);
	}

	private static readonly JsonDocumentStoreOptions s_useDefault = new() { MismatchPolicy = JsonDocumentMismatchPolicy.UseDefault };

	[TestMethod]
	public async Task LoadAsync_ByDefault_RejectsAFileWithAPropertyOfTheWrongKind()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"x","Size":"large"}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, JsonDocumentStoreOptions.Default).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Rejected, load.Outcome);
		Assert.IsEmpty(load.PropertyIssues);
	}

	[TestMethod]
	public async Task LoadAsync_UnderUseDefault_GivesTheWrongPropertyItsDefaultAndReadsTheRest()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"x","Size":"large","Recent":["a"]}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, s_useDefault).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual("x", load.Value.Name);
		Assert.AreEqual(10, load.Value.Size);

		Assert.AreSequenceEqual(["a"], load.Value.Recent);

		JsonDocumentPropertyIssue issue = load.PropertyIssues.Single();

		Assert.AreEqual("Size", issue.PropertyName);
		Assert.Contains("could not be converted", issue.Reason);
	}

	[TestMethod]
	public async Task LoadAsync_UnderUseDefault_ReportsEveryPropertyItPassedOver()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":5,"Size":"large","Recent":"a"}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, s_useDefault).LoadAsync(Token);

		Assert.AreSequenceEqual(
			["Name", "Size", "Recent"],
			[.. load.PropertyIssues.Select(issue => issue.PropertyName)],
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		Assert.AreEqual("default", load.Value.Name);
	}

	[TestMethod]
	public async Task LoadAsync_UnderUseDefault_StillRejectsAFileThatIsNoObject()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, "[1, 2]", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, s_useDefault).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Rejected, load.Outcome);
	}

	[TestMethod]
	public async Task LoadAsync_UnderUseDefault_StillAppliesTheNormalizeStepToWhatItReads()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":5,"Size":9000}""", Token);

		JsonDocumentLoadResult<FakeEvolvingSettings> load = await CreateStore(path, s_useDefault).LoadAsync(Token);

		Assert.AreEqual(100, load.Value.Size);
	}

	[TestMethod]
	public async Task SaveAsync_UnderUseDefault_WritesTheDefaultOverTheWrongValue()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"x","Size":"large"}""", Token);
		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path, s_useDefault);

		await store.LoadAsync(Token);
		JsonDocumentSaveResult saved = await store.SaveAsync(store.Current, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual(10, (int)((JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!)["Size"]!);
	}

	[TestMethod]
	public async Task SaveAsync_UnderUseDefaultAndMerge_KeepsTheWrongValueUntilTheDocumentChangesIt()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"x","Size":"large"}""", Token);

		var options = new JsonDocumentStoreOptions
		{
			MismatchPolicy = JsonDocumentMismatchPolicy.UseDefault,
			ConflictPolicy = JsonDocumentConflictPolicy.Merge,
		};

		JsonDocumentStore<FakeEvolvingSettings> store = CreateStore(path, options);

		await store.LoadAsync(Token);
		store.Current.Name = "renamed";
		await store.SaveAsync(store.Current, Token);

		var untouched = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!;

		Assert.AreEqual("renamed", (string)untouched["Name"]!);
		Assert.AreEqual("large", (string)untouched["Size"]!, "The user's value stays until the host changes the setting.");

		store.Current.Size = 20;
		await store.SaveAsync(store.Current, Token);

		Assert.AreEqual(20, (int)((JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!)["Size"]!);
	}

	[TestMethod]
	public void Options_WithAnUndefinedPolicy_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonDocumentStoreOptions { MismatchPolicy = (JsonDocumentMismatchPolicy)42 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonDocumentStoreOptions { ConflictPolicy = (JsonDocumentConflictPolicy)42 });
	}
}
