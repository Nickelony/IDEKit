using System.Globalization;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands.Tests;

/// <summary>
/// Covers what the palette lists: the text of each item, its order, and the hooks and availability checks
/// that supply the title, the category, the shortcut and the reason.
/// </summary>
[TestClass]
public sealed partial class CommandQuickPickProviderTests
{
	private static readonly QuickPickRequest s_request = new(string.Empty, []);

	private static async Task<IReadOnlyList<QuickPickItem>> ListAsync(CommandQuickPickProvider provider) => await provider.GetItemsAsync(s_request);

	private static CommandQuickPickProvider CreateProvider(
		ICommandCatalog catalog,
		CommandQuickPickHooks? hooks = null,
		CommandQuickPickOptions? options = null,
		Action<Exception>? reportFault = null
	)
	{
		return new(new CommandRunner(catalog), hooks, options, reportFault);
	}

	[TestMethod]
	public async Task GetItemsAsync_ACommand_ShowsItsTitleItsCategoryItsShortcutAndItsId()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save", "File")]);

		CommandQuickPickProvider provider = CreateProvider(
			catalog,
			new CommandQuickPickHooks { GetShortcutText = descriptor => descriptor.Id == "file.save" ? "Ctrl+S" : null }
		);

		QuickPickItem item = (await ListAsync(provider)).Single();

		Assert.AreEqual("file.save", item.Key);
		Assert.AreEqual("Save", item.Label);
		Assert.AreEqual("File", item.Description);
		Assert.AreEqual("File", item.IconKey);
		Assert.AreEqual("Ctrl+S", item.TrailingText);
		Assert.IsTrue(item.IsEnabled);
		Assert.IsNull(item.Detail);
		Assert.AreEqual("other", item.Group?.Id);
		Assert.AreEqual("other commands", item.Group?.Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_ACommand_CarriesItsDescriptorAsTheTagOfTheItem()
	{
		CommandDescriptor save = TestCommands.Simple("file.save", "Save", "File");

		QuickPickItem item = (await ListAsync(CreateProvider(new CommandCatalog([save])))).Single();

		Assert.AreSame(save, item.Tag);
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
	public async Task GetItemsAsync_TheOrderFollowsTheCurrentUiCulture()
	{
		var catalog = new CommandCatalog([
			TestCommands.Simple("a.z", "Zebra"),
			TestCommands.Simple("b.a", "Äpfel"),
			TestCommands.Simple("c.o", "Orange"),
		]);

		CommandQuickPickProvider provider = CreateProvider(catalog);
		CultureInfo original = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
			IReadOnlyList<QuickPickItem> german = await ListAsync(provider);

			CultureInfo.CurrentUICulture = new CultureInfo("sv-SE");
			IReadOnlyList<QuickPickItem> swedish = await ListAsync(provider);

			Assert.AreSequenceEqual(["b.a", "c.o", "a.z"], [.. german.Select(item => item.Key)], "German sorts the umlaut with its base letter.");
			Assert.AreSequenceEqual(["c.o", "a.z", "b.a"], [.. swedish.Select(item => item.Key)], "Swedish sorts the umlaut after z.");
		}
		finally
		{
			CultureInfo.CurrentUICulture = original;
		}
	}

	[TestMethod]
	public async Task GetItemsAsync_AnEmptyShortcutShowsNone()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);

		QuickPickItem item = (await ListAsync(CreateProvider(catalog, new CommandQuickPickHooks { GetShortcutText = _ => string.Empty }))).Single();

		Assert.IsNull(item.TrailingText);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheTitleHookReplacesTheTitleOfTheDescriptor()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);

		QuickPickItem item = (
			await ListAsync(CreateProvider(catalog, new CommandQuickPickHooks { GetTitle = descriptor => $"{descriptor.Id}: {descriptor.Title}" }))
		).Single();

		Assert.AreEqual("file.save: Save", item.Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_ATitleHookThatReturnsNoText_ShowsTheTitleOfTheDescriptorAndWithoutOneTheId()
	{
		var catalog = new CommandCatalog([
			TestCommands.Simple("a.empty", "A"),
			TestCommands.Simple("b.blank", "B"),
			TestCommands.Simple("c.null", "C"),
			TestCommands.Simple("d.untitled"),
		]);

		IReadOnlyList<QuickPickItem> items = await ListAsync(
			CreateProvider(
				catalog,

				new CommandQuickPickHooks
				{
					GetTitle = descriptor =>
						descriptor.Id switch
						{
							"a.empty" => string.Empty,
							"b.blank" => "   ",
							_ => null,
						},
				}
			)
		);

		Assert.AreSequenceEqual(["A", "B", "C", "d.untitled"], [.. items.Select(item => item.Label)]);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheCategoryHookTranslatesTheDescriptionAndLeavesTheIconKeyAlone()
	{
		var catalog = new CommandCatalog([
			TestCommands.Simple("file.save", "Save", "File"),
			TestCommands.Simple("edit.undo", "Undo", "Edit"),
			TestCommands.Simple("view.zoom", "Zoom"),
		]);

		var hooks = new CommandQuickPickHooks
		{
			GetCategory = descriptor =>
				descriptor.Category switch
				{
					"File" => "Datei",
					"Edit" => " ",
					_ => "Ansicht",
				},
		};

		IReadOnlyList<QuickPickItem> items = await ListAsync(CreateProvider(catalog, hooks));

		QuickPickItem save = items.Single(item => item.Key == "file.save");
		QuickPickItem undo = items.Single(item => item.Key == "edit.undo");
		QuickPickItem zoom = items.Single(item => item.Key == "view.zoom");

		Assert.AreEqual("Datei", save.Description);
		Assert.AreEqual("File", save.IconKey, "A translation does not change the icon.");
		Assert.AreEqual("Edit", undo.Description, "A blank text shows the category of the descriptor.");
		Assert.AreEqual("Ansicht", zoom.Description);
		Assert.IsNull(zoom.IconKey);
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

			new CommandQuickPickHooks
			{
				GetTitle = descriptor => titles[language][descriptor.Id],
				GetShortcutText = descriptor => shortcuts[language].GetValueOrDefault(descriptor.Id),
			}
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
	public async Task GetItemsAsync_ListsTheCatalogOfTheRunnerAndNoOther()
	{
		var wide = new CommandCatalog([TestCommands.Simple("file.save", "Save"), TestCommands.Simple("run.command", "Run command")]);
		var narrow = new CommandCatalog([TestCommands.Simple("file.save", "Save")]);

		Assert.AreSequenceEqual(["run.command", "file.save"], await KeysAsync(CreateProvider(wide)));
		Assert.AreSequenceEqual(["file.save"], await KeysAsync(CreateProvider(narrow)));
	}

	[TestMethod]
	public async Task GetItemsAsync_ACommandWhoseCheckNamesAReason_IsDimmedWithTheReasonAsItsDetail()
	{
		string? reason = "Open a document first.";

		var catalog = new CommandCatalog([
			TestCommands.Simple("file.save", "Save"),
			TestCommands.Simple("edit.format", "Format", availability: () => reason),
		]);

		CommandQuickPickProvider provider = CreateProvider(catalog);

		IReadOnlyList<QuickPickItem> without = await ListAsync(provider);

		reason = null;

		IReadOnlyList<QuickPickItem> with = await ListAsync(provider);

		Assert.AreSequenceEqual([false, true], [.. without.Select(item => item.IsEnabled)]);
		Assert.AreSequenceEqual(["Open a document first.", null], [.. without.Select(item => item.Detail)]);
		Assert.AreSequenceEqual([true, true], [.. with.Select(item => item.IsEnabled)]);
		Assert.AreSequenceEqual([null, null], [.. with.Select(item => item.Detail)]);
	}

	[TestMethod]
	public async Task GetItemsAsync_ACommandTheContextDoesNotSupport_IsLeftOut_WhileAGreyedOneStaysListed()
	{
		bool supported = false;

		var catalog = new CommandCatalog([
			TestCommands.Simple("file.save", "Save", availability: () => "Nothing to save."),
			TestCommands.Simple("selection.expand", "Expand Selection").WithSupport(() => supported),
		]);

		CommandQuickPickProvider provider = CreateProvider(catalog);

		IReadOnlyList<QuickPickItem> unsupported = await ListAsync(provider);

		supported = true;

		IReadOnlyList<QuickPickItem> supportedNow = await ListAsync(provider);

		Assert.AreSequenceEqual(["file.save"], [.. unsupported.Select(item => item.Key)]);
		Assert.IsFalse(unsupported[0].IsEnabled, "A command that is only unavailable for now is listed, dimmed.");
		Assert.AreSequenceEqual(["selection.expand", "file.save"], [.. supportedNow.Select(item => item.Key)]);
	}

	[TestMethod]
	public async Task GetItemsAsync_AsksTheSupportCheckAndTheAvailabilityCheckOncePerCommand()
	{
		int supportChecks = 0;
		int availabilityChecks = 0;

		var catalog = new CommandCatalog([
			TestCommands
				.Simple("selection.expand", "Expand Selection")
				.WithSupport(() =>
				{
					supportChecks++;
					return true;
				})
				.WithAvailability(() =>
				{
					availabilityChecks++;
					return "Nothing is selected.";
				}),
		]);

		IReadOnlyList<QuickPickItem> items = await ListAsync(CreateProvider(catalog));

		Assert.HasCount(1, items);
		Assert.AreEqual("Nothing is selected.", items[0].Detail);
		Assert.AreEqual(1, supportChecks);
		Assert.AreEqual(1, availabilityChecks);
	}

	[TestMethod]
	public async Task GetItemsAsync_APresetOfAnUnavailableTarget_IsDimmed()
	{
		CommandDescriptor target = TestCommands.NeedsArguments("rooms.rotate").WithAvailability(() => "No rooms are selected.");

		var catalog = new CommandCatalog([
			target,
			CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.CountArguments(-1)).WithTitle("Rotate clockwise"),
		]);

		QuickPickItem item = (await ListAsync(CreateProvider(catalog))).Single();

		Assert.AreEqual("rooms.rotateClockwise", item.Key);
		Assert.IsFalse(item.IsEnabled);
		Assert.AreEqual("No rooms are selected.", item.Detail);
	}

	[TestMethod]
	public async Task GetItemsAsync_ACheckThatThrows_LeavesTheCommandEnabledSoTheRunReportsTheFault()
	{
		var catalog = new CommandCatalog([
			TestCommands.Simple("edit.format", "Format", availability: () => throw new InvalidOperationException("The selection is gone.")),
		]);

		QuickPickItem item = (await ListAsync(CreateProvider(catalog))).Single();

		Assert.IsTrue(item.IsEnabled);
		Assert.IsNull(item.Detail);
	}

	[TestMethod]
	public async Task GetItemsAsync_RunsEveryHookAndCheckBeforeTheTaskIsReturned()
	{
		List<string> calls = [];

		var catalog = new CommandCatalog([
			TestCommands.Simple(
				"file.save",
				"Save",

				availability: () =>
				{
					calls.Add("availability");
					return null;
				}
			),
		]);

		CommandQuickPickProvider provider = CreateProvider(
			catalog,

			new CommandQuickPickHooks
			{
				GetTitle = descriptor =>
				{
					calls.Add("title");
					return descriptor.Title;
				},

				GetCategory = descriptor =>
				{
					calls.Add("category");
					return descriptor.Category;
				},

				GetShortcutText = _ =>
				{
					calls.Add("shortcut");
					return null;
				},
			}
		);

		Task<IReadOnlyList<QuickPickItem>> listing = provider.GetItemsAsync(s_request);

		// A hook that ran after an await could run on a pool thread, where the controller does not expect it.
		Assert.IsTrue(listing.IsCompletedSuccessfully);
		// The checks come first, so a command that is left out runs no hook.
		Assert.AreSequenceEqual(["availability", "title", "shortcut", "category"], [.. calls]);

		await listing;
	}

	[TestMethod]
	public void Open_TheControllerReadsTheHooksAndTheChecksOnTheThreadItWasCreatedOn()
	{
		HashSet<int> threads = [];

		var catalog = new CommandCatalog([
			TestCommands.Simple(
				"file.save",
				"Save",

				availability: () =>
				{
					threads.Add(Environment.CurrentManagedThreadId);
					return null;
				}
			),
		]);

		CommandQuickPickProvider provider = CreateProvider(
			catalog,

			new CommandQuickPickHooks
			{
				GetTitle = descriptor =>
				{
					threads.Add(Environment.CurrentManagedThreadId);
					return descriptor.Title;
				},

				GetShortcutText = _ =>
				{
					threads.Add(Environment.CurrentManagedThreadId);
					return null;
				},
			}
		);

		using var host = new QuickPickTestHost(provider);

		host.Open(">");

		Assert.AreSequenceEqual([Environment.CurrentManagedThreadId], [.. threads]);
	}

	[TestMethod]
	public void Constructor_ANullRunnerThrows() => Assert.ThrowsExactly<ArgumentNullException>(() => new CommandQuickPickProvider(null!));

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

		CommandQuickPickProvider provider = CreateProvider(
			catalog,
			options: new CommandQuickPickOptions { OtherGroupLabel = null, RecentGroupLabel = null }
		);

		Assert.IsNull((await ListAsync(provider)).Single().Group?.Label);
		Assert.IsNull(provider.RecentGroup?.Label);
	}
}
