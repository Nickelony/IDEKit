using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands.Tests;

/// <summary>Covers what the palette lists: the text of each item, its order, and the delegates that supply the title, the shortcut and the availability.</summary>
[TestClass]
public sealed partial class CommandQuickPickProviderTests
{
	private static readonly QuickPickRequest s_request = new(string.Empty, []);

	private static async Task<IReadOnlyList<QuickPickItem>> ListAsync(CommandQuickPickProvider provider) => await provider.GetItemsAsync(s_request);

	private static CommandQuickPickProvider CreateProvider(
		ICommandCatalog catalog,
		Func<CommandDescriptor, string>? getTitle = null,
		Func<string, string?>? getShortcutText = null,
		Func<CommandDescriptor, bool>? isEnabled = null,
		CommandQuickPickOptions? options = null
	) => new(catalog, new CommandRunner(catalog), getTitle, getShortcutText, isEnabled, options);

	[TestMethod]
	public async Task GetItemsAsync_ACommand_ShowsItsTitleItsCategoryItsShortcutAndItsId()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save", "File")]);
		CommandQuickPickProvider provider = CreateProvider(catalog, getShortcutText: id => id == "file.save" ? "Ctrl+S" : null);

		QuickPickItem item = (await ListAsync(provider)).Single();

		Assert.AreEqual("file.save", item.Key);
		Assert.AreEqual("Save", item.Label);
		Assert.AreEqual("File", item.Description);
		Assert.AreEqual("File", item.IconKey);
		Assert.AreEqual("Ctrl+S", item.TrailingText);
		Assert.IsTrue(item.IsEnabled);
		Assert.AreEqual("other", item.Group?.Id);
		Assert.AreEqual("other commands", item.Group?.Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_ACommandWithoutATitleOrACategoryOrAShortcut_ShowsItsIdAndNothingElse()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.closeAll")]);

		QuickPickItem item = (await ListAsync(CreateProvider(catalog))).Single();

		Assert.AreEqual("file.closeAll", item.Label);
		Assert.IsNull(item.Description);
		Assert.IsNull(item.IconKey);
		Assert.IsNull(item.TrailingText);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheItemsComeOrderedByTitleIgnoringCaseAndThenById()
	{
		var catalog = new CommandCatalog([
			TestCommands.Simple("b.second", "beta"),
			TestCommands.Simple("z.same", "Alpha"),
			TestCommands.Simple("a.same", "alpha"),
			TestCommands.Simple("c.third", "Gamma"),
		]);

		IReadOnlyList<QuickPickItem> items = await ListAsync(CreateProvider(catalog));

		Assert.AreSequenceEqual(["a.same", "z.same", "b.second", "c.third"], [.. items.Select(item => item.Key)]);
	}

	[TestMethod]
	public async Task GetItemsAsync_AnEmptyShortcutShowsNone()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);

		QuickPickItem item = (await ListAsync(CreateProvider(catalog, getShortcutText: _ => string.Empty))).Single();

		Assert.IsNull(item.TrailingText);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheTitleDelegateReplacesTheTitleOfTheDescriptor()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);

		QuickPickItem item = (await ListAsync(CreateProvider(catalog, getTitle: descriptor => $"{descriptor.Id}: {descriptor.Title}"))).Single();

		Assert.AreEqual("file.save: Save", item.Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_ATitleDelegateThatReturnsNoTextShowsTheId()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("a.empty", "A"), TestCommands.Simple("b.blank", "B"), TestCommands.Simple("c.null", "C")]);

		IReadOnlyList<QuickPickItem> items = await ListAsync(
			CreateProvider(catalog, getTitle: descriptor => descriptor.Id switch { "a.empty" => string.Empty, "b.blank" => "   ", _ => null! })
		);

		Assert.AreSequenceEqual(["a.empty", "b.blank", "c.null"], [.. items.Select(item => item.Label)]);
	}

	[TestMethod]
	public async Task GetItemsAsync_TwoListingsAcrossAChangeOfLanguage_ShowTheNewTitlesAndShortcuts()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save"), TestCommands.Simple("file.open", "Open")]);

		Dictionary<string, Dictionary<string, string>> titles = new()
		{
			["en"] = new() { ["file.save"] = "Save", ["file.open"] = "Open" },
			["de"] = new() { ["file.save"] = "Speichern", ["file.open"] = "Oeffnen" },
		};

		Dictionary<string, Dictionary<string, string>> shortcuts = new()
		{
			["en"] = new() { ["file.save"] = "Ctrl+S" },
			["de"] = new() { ["file.save"] = "Strg+S" },
		};

		string language = "en";

		CommandQuickPickProvider provider = CreateProvider(
			catalog,
			getTitle: descriptor => titles[language][descriptor.Id],
			getShortcutText: id => shortcuts[language].GetValueOrDefault(id)
		);

		IReadOnlyList<QuickPickItem> english = await ListAsync(provider);

		language = "de";

		IReadOnlyList<QuickPickItem> german = await ListAsync(provider);

		Assert.AreSequenceEqual(["Open", "Save"], [.. english.Select(item => item.Label)]);
		Assert.AreSequenceEqual(["Ctrl+S"], [.. english.Select(item => item.TrailingText).OfType<string>()]);
		Assert.AreSequenceEqual(["Oeffnen", "Speichern"], [.. german.Select(item => item.Label)]);
		Assert.AreSequenceEqual(["Strg+S"], [.. german.Select(item => item.TrailingText).OfType<string>()]);
	}

	[TestMethod]
	public async Task GetItemsAsync_AChangeOfTheCatalogShowsOnTheNextListing()
	{
		var catalog = new FakeCommandCatalog();

		catalog.Add(TestCommands.Simple("file.save", "Save"));

		CommandQuickPickProvider provider = CreateProvider(catalog);
		IReadOnlyList<QuickPickItem> before = await ListAsync(provider);

		catalog.Add(TestCommands.Simple("file.open", "Open"));

		IReadOnlyList<QuickPickItem> after = await ListAsync(provider);

		Assert.HasCount(1, before);
		Assert.AreSequenceEqual(["file.open", "file.save"], [.. after.Select(item => item.Key)]);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheAvailabilityDelegateDimsAnItem()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save"), TestCommands.Simple("edit.format", "Format")]);
		bool hasDocument = false;

		CommandQuickPickProvider provider = CreateProvider(catalog, isEnabled: descriptor => descriptor.Id != "edit.format" || hasDocument);

		IReadOnlyList<QuickPickItem> without = await ListAsync(provider);

		hasDocument = true;

		IReadOnlyList<QuickPickItem> with = await ListAsync(provider);

		Assert.AreSequenceEqual([false, true], [.. without.Select(item => item.IsEnabled)]);
		Assert.AreSequenceEqual([true, true], [.. with.Select(item => item.IsEnabled)]);
	}

	[TestMethod]
	public async Task GetItemsAsync_RunsEveryDelegateBeforeTheTaskIsReturned()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);
		List<string> calls = [];

		CommandQuickPickProvider provider = CreateProvider(
			catalog,
			getTitle: descriptor =>
			{
				calls.Add("title");
				return descriptor.Title!;
			},
			getShortcutText: _ =>
			{
				calls.Add("shortcut");
				return null;
			},
			isEnabled: _ =>
			{
				calls.Add("enabled");
				return true;
			}
		);

		Task<IReadOnlyList<QuickPickItem>> listing = provider.GetItemsAsync(s_request);

		// A delegate that ran after an await could run on a pool thread, where the controller does not expect it.
		Assert.IsTrue(listing.IsCompletedSuccessfully);
		Assert.AreSequenceEqual(["title", "shortcut", "enabled"], [.. calls]);

		await listing;
	}

	[TestMethod]
	public void Open_TheControllerReadsTheDelegatesOnTheThreadItWasCreatedOn()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);
		HashSet<int> threads = [];

		CommandQuickPickProvider provider = CreateProvider(
			catalog,
			getTitle: descriptor =>
			{
				threads.Add(Environment.CurrentManagedThreadId);
				return descriptor.Title!;
			},
			getShortcutText: _ =>
			{
				threads.Add(Environment.CurrentManagedThreadId);
				return null;
			},
			isEnabled: _ =>
			{
				threads.Add(Environment.CurrentManagedThreadId);
				return true;
			}
		);

		using var host = new QuickPickTestHost(provider);

		host.Open(">");

		Assert.AreSequenceEqual([Environment.CurrentManagedThreadId], [.. threads]);
	}

	[TestMethod]
	public void Constructor_ANullCatalogOrRunnerThrows()
	{
		var catalog = new CommandCatalog([]);

		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandQuickPickProvider(null!, new CommandRunner(catalog)));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandQuickPickProvider(catalog, null!));
	}

	[TestMethod]
	public void TheMode_HasTheCommandPrefixTheWordFilterAndTheTextsOfTheOptions()
	{
		var catalog = new CommandCatalog([]);

		CommandQuickPickProvider english = CreateProvider(catalog);
		CommandQuickPickProvider german = CreateProvider(
			catalog,
			options: new CommandQuickPickOptions
			{
				Name = "Befehle",
				Placeholder = "Befehl eingeben",
				EmptyText = "Kein Befehl",
				RecentGroupLabel = "zuletzt",
			}
		);

		Assert.AreEqual(">", english.Prefix);
		Assert.AreEqual(QuickPickFilterMode.Words, english.FilterMode);
		Assert.AreEqual("Commands", english.Name);
		Assert.AreEqual("Type the name of a command to run", english.Placeholder);
		Assert.AreEqual("No matching commands", english.EmptyText);
		Assert.AreEqual("recently used", english.RecentGroup?.Label);

		Assert.AreEqual("Befehle", german.Name);
		Assert.AreEqual("Befehl eingeben", german.Placeholder);
		Assert.AreEqual("Kein Befehl", german.EmptyText);
		Assert.AreEqual("zuletzt", german.RecentGroup?.Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_AGroupLabelOfNullDrawsNoSeparator()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);

		CommandQuickPickProvider provider = CreateProvider(catalog, options: new CommandQuickPickOptions { OtherGroupLabel = null, RecentGroupLabel = null });

		Assert.IsNull((await ListAsync(provider)).Single().Group?.Label);
		Assert.IsNull(provider.RecentGroup?.Label);
	}
}
