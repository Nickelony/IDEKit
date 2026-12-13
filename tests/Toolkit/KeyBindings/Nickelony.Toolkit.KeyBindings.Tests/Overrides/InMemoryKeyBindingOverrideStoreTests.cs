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
		Assert.AreEqual(1, store.GetOverrides().Entries.Count);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ReloadAsync());
		Assert.AreSequenceEqual([(KeyChord)s_f6], [.. service.GetBindings(SaveCommand)]);
	}

	[TestMethod]
	public async Task CreateAsync_OverInitialOverrides_AppliesThem()
	{
		KeyBindingService service = await KeyBindingService.CreateAsync(
			CreateCatalog(),
			new InMemoryKeyBindingOverrideStore(await CreateRebindingAsync())
		);

		Assert.AreSequenceEqual([(KeyChord)s_f6], [.. service.GetBindings(SaveCommand)]);
	}

	[TestMethod]
	public async Task SaveAsync_WithACanceledToken_IsCanceled_AndKeepsTheStoredSnapshot()
	{
		var store = new InMemoryKeyBindingOverrideStore();

		Task<bool> save = store.SaveAsync(await CreateRebindingAsync(), new CancellationToken(canceled: true));

		await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => save);
		Assert.IsEmpty(store.GetOverrides().Entries);
	}

	[TestMethod]
	public async Task SaveAsync_KeepsACopy_SoALaterChangeOfTheSnapshotDoesNotReachTheNextLoad()
	{
		var store = new InMemoryKeyBindingOverrideStore();
		KeyBindingOverrides snapshot = await CreateRebindingAsync();

		Assert.IsTrue(await store.SaveAsync(snapshot, CancellationToken.None));
		snapshot.Entries.Clear();

		Assert.AreEqual(1, (await store.LoadAsync(CancellationToken.None)).Entries.Count);
	}

	[TestMethod]
	public async Task GetOverrides_ReturnsACopy_ThatTheCallerCanChange()
	{
		var store = new InMemoryKeyBindingOverrideStore(await CreateRebindingAsync());

		store.GetOverrides().Entries.Clear();

		Assert.AreEqual(1, store.GetOverrides().Entries.Count);
	}

	[TestMethod]
	public async Task Constructor_KeepsACopy_SoALaterChangeOfTheInitialOverridesDoesNotReachTheFirstLoad()
	{
		KeyBindingOverrides initial = await CreateRebindingAsync();
		var store = new InMemoryKeyBindingOverrideStore(initial);

		initial.Entries.Clear();

		Assert.AreEqual(1, (await store.LoadAsync(CancellationToken.None)).Entries.Count);
	}

	[TestMethod]
	public async Task LoadAsync_ReturnsACopy_SoAChangeOfTheResultDoesNotReachTheNextLoad()
	{
		var store = new InMemoryKeyBindingOverrideStore(await CreateRebindingAsync());

		(await store.LoadAsync(CancellationToken.None)).Entries.Clear();

		Assert.AreEqual(1, (await store.LoadAsync(CancellationToken.None)).Entries.Count);
	}

	[TestMethod]
	public void Constructor_OverADocumentWithANullEntry_ThrowsInvalidDataException()
	{
		var malformed = new KeyBindingOverrides();
		malformed.Entries.Add(null!);

		Assert.ThrowsExactly<InvalidDataException>(() => new InMemoryKeyBindingOverrideStore(malformed));
	}

	[TestMethod]
	public async Task SaveAsync_OfADocumentWithANullEntryList_ThrowsInvalidDataException_AndKeepsTheStoredSnapshot()
	{
		var store = new InMemoryKeyBindingOverrideStore();
		var malformed = new KeyBindingOverrides { Entries = null! };

		Assert.ThrowsExactly<InvalidDataException>(() => store.SaveAsync(malformed, CancellationToken.None));
		Assert.IsEmpty((await store.LoadAsync(CancellationToken.None)).Entries);
	}

	[TestMethod]
	public async Task SaveAsync_OfAMalformedDocument_WithACanceledToken_IsCanceled_AndKeepsTheStoredSnapshot()
	{
		var store = new InMemoryKeyBindingOverrideStore(await CreateRebindingAsync());
		var malformed = new KeyBindingOverrides { Entries = null! };

		Task<bool> save = store.SaveAsync(malformed, new CancellationToken(canceled: true));

		await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => save);
		Assert.AreEqual(1, store.GetOverrides().Entries.Count);
	}

	[TestMethod]
	public void SaveAsync_OfANullDocument_WithACanceledToken_ThrowsArgumentNullException()
	{
		var store = new InMemoryKeyBindingOverrideStore();

		Assert.ThrowsExactly<ArgumentNullException>(() => store.SaveAsync(null!, new CancellationToken(canceled: true)));
	}

	// A rebinding that the service itself saved, so the document is one the service accepts.
	private static async Task<KeyBindingOverrides> CreateRebindingAsync()
	{
		var store = new InMemoryKeyBindingOverrideStore();
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);
		await service.ApplyAsync(SaveCommand, [s_f6]);

		return store.GetOverrides();
	}

	private static KeyBindingCatalog CreateCatalog() =>
		new([new KeyBindingDescriptor(SaveCommand, KeyBindingRemappingPolicy.Remappable, s_controlS)]);
}
