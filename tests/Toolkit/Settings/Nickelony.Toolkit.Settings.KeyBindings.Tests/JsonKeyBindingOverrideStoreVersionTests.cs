using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.Settings.KeyBindings.Tests;

/// <summary>
/// Covers the document of the schema version before the names, whose JSON stores the modifiers of a stroke as numbers,
/// through the store made by reflection and the store made over generated metadata.
/// </summary>
[TestClass]
public sealed class JsonKeyBindingOverrideStoreVersionTests
{
	private const string Save = "save";

	private const string Find = "find";

	private const string Version4Json = """
		{
		  "version": 4,
		  "commands": [
		    { "id": "save", "bindings": [ { "strokes": [ { "key": "F6", "modifiers": 6 } ] } ] }
		  ]
		}
		""";

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static KeyBindingCatalog CreateCatalog()
	{
		return new([
			new KeyBindingDescriptor(Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)),
			new KeyBindingDescriptor(Find, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.F, KeyModifiers.Control)),
		]);
	}

	public static IEnumerable<object[]> Stores()
	{
		yield return ["reflection"];
		yield return ["generated"];
	}

	private static JsonKeyBindingOverrideStore CreateStore(string kind, string path) =>
		kind == "reflection"
			? JsonKeyBindingOverrideStore.Create(path)
			: JsonKeyBindingOverrideStore.Create(path, TestKeyBindingOverridesContext.Default.KeyBindingOverrides);

	[TestMethod]
	[DynamicData(nameof(Stores))]
	public async Task AVersion4File_ReadsTheFlagNumbers_AndTheNextSaveWritesNamesAtTheCurrentVersion(string kind)
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("keybindings.json");
		await File.WriteAllTextAsync(path, Version4Json, Token);

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), CreateStore(kind, path), cancellationToken: Token);

		Assert.AreEqual(new KeyStroke(KeyCode.F6, KeyModifiers.Control | KeyModifiers.Shift), service.GetBindings(Save)[0]);

		KeyBindingOutcome outcome = await service.ApplyAsync(Find, [new KeyStroke(KeyCode.F7, KeyModifiers.None)], cancellationToken: Token);

		string written = await File.ReadAllTextAsync(path, Token);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.Contains($"\"version\": {KeyBindingOverrides.CurrentVersion}", written);
		Assert.Contains("\"modifiers\": \"Control, Shift\"", written);
		Assert.DoesNotContain("\"modifiers\": 6", written);
	}

	[TestMethod]
	[DynamicData(nameof(Stores))]
	public async Task ACurrentVersionFile_RoundTripsThroughTheStore(string kind)
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("keybindings.json");
		KeyStroke f6 = new(KeyCode.F6, KeyModifiers.Control | KeyModifiers.Alt);

		KeyBindingService first = await KeyBindingService.CreateAsync(CreateCatalog(), CreateStore(kind, path), cancellationToken: Token);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await first.ApplyAsync(Save, [f6], cancellationToken: Token));
		Assert.Contains("\"modifiers\": \"Control, Alt\"", await File.ReadAllTextAsync(path, Token));

		KeyBindingService second = await KeyBindingService.CreateAsync(CreateCatalog(), CreateStore(kind, path), cancellationToken: Token);

		Assert.AreEqual(f6, second.GetBindings(Save)[0]);
	}

	[TestMethod]
	[DynamicData(nameof(Stores))]
	public async Task ACurrentVersionFileWithAFlagNumber_IsRefusedWhole(string kind)
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("keybindings.json");
		await File.WriteAllTextAsync(path, Version4Json.Replace("\"version\": 4", $"\"version\": {KeyBindingOverrides.CurrentVersion}"), Token);

		JsonKeyBindingOverrideStore store = CreateStore(kind, path);

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => store.LoadAsync(Token));
	}

	[TestMethod]
	[DynamicData(nameof(Stores))]
	public async Task AVersion4FileWithANumberThatNamesNoFlag_SkipsTheBindingAndKeepsTheDefault(string kind)
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("keybindings.json");
		await File.WriteAllTextAsync(path, Version4Json.Replace("\"modifiers\": 6", "\"modifiers\": 1024"), Token);

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), CreateStore(kind, path), cancellationToken: Token);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(Save)[0]);
	}
}
