using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.Settings.KeyBindings.Tests;

/// <summary>Covers the key-binding override store over a settings file: a service that persists through it, and the rejected-file rule.</summary>
[TestClass]
public sealed class JsonKeyBindingOverrideStoreTests
{
	private const string Save = "save";

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static string CreateOverridesJson(string commandId, string key) =>
		$$"""{"version": {{KeyBindingOverrides.CurrentVersion}}, "commands": [{"id": "{{commandId}}", "bindings": [{"strokes": [{"key": "{{key}}", "modifiers": 0}]}]}]}""";

	private static KeyBindingCatalog CreateCatalog()
	{
		return new([
			new KeyBindingDescriptor(Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)),
			new KeyBindingDescriptor("find", KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.F, KeyModifiers.Control)),
		]);
	}

	[TestMethod]
	public async Task AServiceOverTheStore_PersistsARebindingThatAnotherServiceReads()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("keybindings.json");
		KeyStroke f6 = new(KeyCode.F6, KeyModifiers.None);

		KeyBindingService first = await KeyBindingService.CreateAsync(CreateCatalog(), JsonKeyBindingOverrideStore.Create(path), cancellationToken: Token);
		KeyBindingOutcome outcome = await first.ApplyAsync(Save, [f6], cancellationToken: Token);

		KeyBindingService second = await KeyBindingService.CreateAsync(CreateCatalog(), JsonKeyBindingOverrideStore.Create(path), cancellationToken: Token);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		StringAssert.Contains(await File.ReadAllTextAsync(path, Token), "\"commands\"");
		Assert.AreEqual(f6, second.GetBindings(Save)[0]);
	}

	[TestMethod]
	public async Task AServiceOverAFileOfInvalidJson_RefusesTheDocument_AndAfterTheHostRejectsItStartsWithTheDefaults()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("keybindings.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);
		JsonKeyBindingOverrideStore store = JsonKeyBindingOverrideStore.Create(path);

		InvalidDataException refusal = await Assert.ThrowsExactlyAsync<InvalidDataException>(
			() => KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: Token)
		);

		store.Reject(refusal.Message);

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: Token);
		KeyBindingOutcome outcome = await service.ApplyAsync(Save, [new KeyStroke(KeyCode.F6, KeyModifiers.None)], cancellationToken: Token);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(Save)[0]);
		Assert.AreEqual(KeyBindingOutcome.PersistenceFailed, outcome);
		Assert.AreEqual(refusal.Message, store.RejectionReason);
		Assert.AreEqual("{ not json", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task AServiceCreatedOverAnEmptyDocumentAfterTheReject_StartsWithTheDefaultsAndLeavesTheFileAlone()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("keybindings.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);
		JsonKeyBindingOverrideStore store = JsonKeyBindingOverrideStore.Create(path);

		InvalidDataException refusal = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => store.LoadAsync(Token));

		store.Reject(refusal.Message);

		KeyBindingService service = KeyBindingService.Create(CreateCatalog(), store, new KeyBindingOverrides());
		KeyBindingOutcome outcome = await service.ApplyAsync(Save, [new KeyStroke(KeyCode.F6, KeyModifiers.None)], cancellationToken: Token);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(Save)[0]);
		Assert.AreEqual(KeyBindingOutcome.PersistenceFailed, outcome);
		Assert.AreEqual("{ not json", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task ApplyAsync_OverAnExistingFileWithADispatcher_RaisesBindingsChangedOnTheDispatcherThreadEveryTime()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("keybindings.json");
		await File.WriteAllTextAsync(path, CreateOverridesJson(Save, "F6"), Token);

		using var dispatcher = new DedicatedThreadDispatcher("Key bindings UI");

		KeyBindingService service = await KeyBindingService.CreateAsync(
			catalog: CreateCatalog(),
			overridesStore: JsonKeyBindingOverrideStore.Create(path),
			options: new KeyBindingServiceOptions { Dispatcher = dispatcher },
			cancellationToken: Token
		);

		var raisedOnTheDispatcher = new List<bool>();

		service.BindingsChanged += (_, _) => raisedOnTheDispatcher.Add(dispatcher.CheckAccess());

		KeyCode[] keys = [KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F4, KeyCode.F5];

		foreach (KeyCode key in keys)
			Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(Save, [new KeyStroke(key, KeyModifiers.None)], cancellationToken: Token));

		await dispatcher.InvokeAsync(static () => { });

		Assert.AreSequenceEqual([true, true, true, true, true], raisedOnTheDispatcher);
	}

	[TestMethod]
	public async Task ReloadAsync_OverABrokenFileAndThenAFixedOne_KeepsTheBindingsAndThenAppliesTheFix()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("keybindings.json");

		KeyStroke f6 = new(KeyCode.F6, KeyModifiers.None);
		KeyStroke f7 = new(KeyCode.F7, KeyModifiers.None);

		JsonKeyBindingOverrideStore store = JsonKeyBindingOverrideStore.Create(path);

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: Token);
		await service.ApplyAsync(Save, [f6], cancellationToken: Token);

		await File.WriteAllTextAsync(path, "{ not json", Token);

		KeyBindingOutcome broken = await service.ReloadAsync(Token);
		KeyBindingOutcome refusedSave = await service.ApplyAsync("find", [f7], cancellationToken: Token);

		await File.WriteAllTextAsync(path, CreateOverridesJson(Save, "F7"), Token);

		KeyBindingOutcome repaired = await service.ReloadAsync(Token);

		Assert.AreEqual(KeyBindingOutcome.InvalidOverrides, broken);
		Assert.AreEqual(KeyBindingOutcome.PersistenceFailed, refusedSave, "The broken file stays as the user left it.");
		Assert.AreEqual(KeyBindingOutcome.Succeeded, repaired);
		Assert.IsNull(store.RejectionReason, "A later successful read ends the rejection that a parse failure caused.");
		Assert.AreEqual(f7, service.GetBindings(Save)[0].Strokes[0]);
	}

	[TestMethod]
	public async Task LoadAsync_AfterAHostReject_ReturnsNoOverridesWithoutReadingTheFile()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("keybindings.json");
		JsonKeyBindingOverrideStore store = JsonKeyBindingOverrideStore.Create(path);

		await File.WriteAllTextAsync(path, """{"version": 99, "commands": []}""", Token);
		store.Reject("The service refused version 99.");

		await File.WriteAllTextAsync(path, CreateOverridesJson(Save, "F6"), Token);

		KeyBindingOverrides overrides = await store.LoadAsync(Token);

		Assert.IsEmpty(overrides.Entries);
		Assert.AreEqual("The service refused version 99.", store.RejectionReason);
	}

	[TestMethod]
	public async Task RejectAfterTheServiceRefusedTheDocument_KeepsTheFileAsTheUserWroteIt()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("keybindings.json");
		string unsupported = """{"version": 99, "commands": []}""";

		await File.WriteAllTextAsync(path, unsupported, Token);
		JsonKeyBindingOverrideStore store = JsonKeyBindingOverrideStore.Create(path);

		Exception refusal = await Assert.ThrowsAsync<NotSupportedException>(
			() => KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: Token)
		);

		store.Reject(refusal.Message);

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: Token);
		KeyBindingOutcome outcome = await service.ApplyAsync(Save, [new KeyStroke(KeyCode.F6, KeyModifiers.None)], cancellationToken: Token);

		Assert.AreEqual(refusal.Message, store.RejectionReason);
		Assert.AreEqual(KeyBindingOutcome.PersistenceFailed, outcome);
		Assert.AreEqual(unsupported, await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task LoadAsync_OfAMissingFile_ReturnsNoOverrides()
	{
		using var temp = new TemporaryDirectory();

		KeyBindingOverrides overrides = await JsonKeyBindingOverrideStore.Create(temp.GetFilePath("keybindings.json")).LoadAsync(Token);

		Assert.IsEmpty(overrides.Entries);
	}

	[TestMethod]
	public async Task LoadAsync_WithACanceledToken_ThrowsOperationCanceled()
	{
		using var temp = new TemporaryDirectory();
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();
		JsonKeyBindingOverrideStore store = JsonKeyBindingOverrideStore.Create(temp.GetFilePath("keybindings.json"));

		await Assert.ThrowsAsync<OperationCanceledException>(() => store.LoadAsync(canceled.Token));
	}

	[TestMethod]
	public void Constructor_WithoutAStore_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new JsonKeyBindingOverrideStore(null!));
}
