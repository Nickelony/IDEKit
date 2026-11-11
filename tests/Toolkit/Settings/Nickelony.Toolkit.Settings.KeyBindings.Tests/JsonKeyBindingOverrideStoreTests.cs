using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.Settings.KeyBindings.Tests;

/// <summary>Covers the key-binding override store over a settings file: a service that persists through it, and the rejected-file rule.</summary>
[TestClass]
public sealed class JsonKeyBindingOverrideStoreTests
{
	private const string Save = "save";

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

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
	public async Task AServiceOverAFileOfInvalidJson_StartsWithTheDefaultsAndRefusesToOverwriteTheFile()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("keybindings.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);
		JsonKeyBindingOverrideStore store = JsonKeyBindingOverrideStore.Create(path);

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: Token);
		KeyBindingOutcome outcome = await service.ApplyAsync(Save, [new KeyStroke(KeyCode.F6, KeyModifiers.None)], cancellationToken: Token);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(Save)[0]);
		Assert.AreEqual(KeyBindingOutcome.PersistenceFailed, outcome);
		Assert.IsNotNull(store.RejectionReason);
		Assert.AreEqual("{ not json", await File.ReadAllTextAsync(path, Token));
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
