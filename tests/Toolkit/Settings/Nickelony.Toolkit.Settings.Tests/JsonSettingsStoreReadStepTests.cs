using System.Text.Json.Nodes;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the read steps of a store: they reshape the JSON object of every file before the document type reads it,
/// after the upgrade steps, and a step that throws rejects the file.
/// </summary>
[TestClass]
public sealed class JsonSettingsStoreReadStepTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	// The number member of the document reads a number only, so a file that holds it as text is reshaped first.
	private static void WriteSizeAsNumber(JsonObject document)
	{
		if (document["Size"] is JsonValue { } size && size.TryGetValue(out string? text))
			document["Size"] = int.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
	}

	private static JsonSettingsStore<FakeEvolvingSettings> CreateStore(string path, JsonSettingsStoreOptions options)
	{
		return new(
			filePath: path,
			typeInfo: FakeEvolvingSettings.TypeInfo,
			createDefaults: static () => new FakeEvolvingSettings(),
			normalize: null,
			options: options,
			writer: new AtomicFileWriter()
		);
	}

	[TestMethod]
	public async Task LoadAsync_AFileThatTheDocumentTypeCannotRead_ReadsOnceAStepReshapedIt()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"tomb","Size":"42"}""", Token);

		JsonSettingsLoadResult<FakeEvolvingSettings> without = await CreateStore(path, new JsonSettingsStoreOptions()).LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Rejected, without.Outcome, "Text where a number goes rejects the file.");

		JsonSettingsLoadResult<FakeEvolvingSettings> with = await CreateStore(path, new JsonSettingsStoreOptions { ReadSteps = [WriteSizeAsNumber] })
			.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Read, with.Outcome);
		Assert.AreEqual(42, with.Value.Size);
		Assert.AreEqual("tomb", with.Value.Name);
	}

	[TestMethod]
	public async Task LoadAsync_AStepThatFindsNothingToDo_LeavesTheFileAlone()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"tomb","Size":42}""", Token);

		JsonSettingsLoadResult<FakeEvolvingSettings> load = await CreateStore(path, new JsonSettingsStoreOptions { ReadSteps = [WriteSizeAsNumber] })
			.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Read, load.Outcome);
		Assert.AreEqual(42, load.Value.Size);
	}

	[TestMethod]
	public async Task LoadAsync_TheStepsRunInOrderAfterTheUpgrades()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Width":"7"}""", Token);

		List<string> seen = [];

		var options = new JsonSettingsStoreOptions
		{
			Upgrades =
			[
				static document =>
				{
					document["Size"] = document["Width"]?.DeepClone();
					document.Remove("Width");
				},
			],

			ReadSteps =
			[
				document =>
				{
					seen.Add($"first sees Size={document["Size"]}");
					WriteSizeAsNumber(document);
				},

				document => seen.Add($"second sees Size={document["Size"]}"),
			],
		};

		JsonSettingsLoadResult<FakeEvolvingSettings> load = await CreateStore(path, options).LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Read, load.Outcome);
		Assert.AreEqual(7, load.Value.Size);
		Assert.AreSequenceEqual(["first sees Size=7", "second sees Size=7"], seen);
	}

	[TestMethod]
	public async Task LoadAsync_AStepThatThrows_RejectsTheFileAndNamesTheStep()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"tomb","Size":"many"}""", Token);

		JsonSettingsStore<FakeEvolvingSettings> store = CreateStore(path, new JsonSettingsStoreOptions { ReadSteps = [WriteSizeAsNumber] });

		JsonSettingsLoadResult<FakeEvolvingSettings> load = await store.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Rejected, load.Outcome);
		Assert.IsInstanceOfType<FormatException>(load.Exception);
		Assert.Contains("read step 0", load.RejectionReason!);
		Assert.AreEqual(JsonSettingsSaveOutcome.Rejected, (await store.SaveAsync(new FakeEvolvingSettings(), Token)).Outcome);
		Assert.AreEqual("""{"Name":"tomb","Size":"many"}""", await File.ReadAllTextAsync(path, Token), "The file stays as it is.");
	}

	[TestMethod]
	public async Task SaveAsync_RunsNoStep_AndWritesTheDocumentAsItsTypeSerializesIt()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("settings.json");
		int calls = 0;

		JsonSettingsStore<FakeEvolvingSettings> store = CreateStore(path, new JsonSettingsStoreOptions { ReadSteps = [_ => calls++] });

		JsonSettingsSaveResult saved = await store.SaveAsync(new FakeEvolvingSettings { Name = "tomb", Size = 5 }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual(0, calls);
		Assert.Contains("\"Size\": 5", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public void ReadSteps_DefaultToNone_AndRefuseANullListOrANullStep()
	{
		Assert.IsEmpty(JsonSettingsStoreOptions.Default.ReadSteps);
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new JsonSettingsStoreOptions { ReadSteps = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new JsonSettingsStoreOptions { ReadSteps = [null!] });
	}
}
