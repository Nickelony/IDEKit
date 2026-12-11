namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class InMemoryKeyBindingOverrideStoreTests
{
	private const string SaveCommand = "file.save";

	private static readonly KeyStroke s_controlS = new(KeyCode.S, KeyModifiers.Control);
	private static readonly KeyStroke s_f6 = new(KeyCode.F6, KeyModifiers.None);

	[TestMethod]
	public async Task CreateAsync_OverAnEmptyStore_StartsFromTheCatalogDefaults()
	{
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), new InMemoryKeyBindingOverrideStore());

		Assert.AreSequenceEqual([(KeyChord)s_controlS], [.. service.GetBindings(SaveCommand)]);
	}

	[TestMethod]
	public async Task ApplyAsync_SavesTheSnapshot_AndReloadKeepsTheBindingsOfTheSession()
	{
		var store = new InMemoryKeyBindingOverrideStore();
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(SaveCommand, [s_f6]));
		Assert.AreEqual(1, store.Overrides.Entries.Count);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ReloadAsync());
		Assert.AreSequenceEqual([(KeyChord)s_f6], [.. service.GetBindings(SaveCommand)]);
	}

	[TestMethod]
	public async Task CreateAsync_OverInitialOverrides_AppliesThem()
	{
		var seed = new InMemoryKeyBindingOverrideStore();
		KeyBindingService seeded = await KeyBindingService.CreateAsync(CreateCatalog(), seed);
		await seeded.ApplyAsync(SaveCommand, [s_f6]);

		KeyBindingService service = await KeyBindingService.CreateAsync(
			CreateCatalog(),
			new InMemoryKeyBindingOverrideStore(seed.Overrides)
		);

		Assert.AreSequenceEqual([(KeyChord)s_f6], [.. service.GetBindings(SaveCommand)]);
	}

	[TestMethod]
	public async Task SaveAsync_WithACanceledToken_IsCanceled_AndKeepsTheStoredSnapshot()
	{
		var initial = new KeyBindingOverrides();
		var store = new InMemoryKeyBindingOverrideStore(initial);

		Task<bool> save = store.SaveAsync(new KeyBindingOverrides(), new CancellationToken(canceled: true));

		await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => save);
		Assert.AreSame(initial, store.Overrides);
	}

	private static KeyBindingCatalog CreateCatalog() =>
		new([new KeyBindingDescriptor(SaveCommand, KeyBindingRemappingPolicy.Remappable, s_controlS)]);
}
