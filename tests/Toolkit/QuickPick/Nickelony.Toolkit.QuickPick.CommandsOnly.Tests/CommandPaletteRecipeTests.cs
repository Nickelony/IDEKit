using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.QuickPick.CommandsOnly.Tests;

/// <summary>
/// Pins the command palette recipe of the quick pick guide: a host that references the key bindings and the quick pick only builds
/// the items of the command mode from a <see cref="KeyBindingCatalog"/>, filters them and runs the command that the user accepts.
/// The project has no reference to a CodeKit package, so the recipe compiles without one.
/// </summary>
[TestClass]
public sealed class CommandPaletteRecipeTests
{
	private static class PaletteCommand
	{
		internal const string FormatDocument = nameof(FormatDocument);
		internal const string SaveFile = nameof(SaveFile);
		internal const string CloseAll = nameof(CloseAll);
	}

	// The host keeps the title and the category of each command by id; the catalog holds only its key bindings.
	private static readonly Dictionary<string, (string? Title, string? Category)> s_labels = new(StringComparer.Ordinal)
	{
		[PaletteCommand.FormatDocument] = ("Format Document", "Edit"),
		[PaletteCommand.SaveFile] = ("Save File", "File"),
		[PaletteCommand.CloseAll] = (null, "File"),
	};

	private static KeyBindingCatalog CreateCatalog(KeyBindingPlatformProfile platform)
	{
		return new([
			new KeyBindingDescriptor(
				PaletteCommand.FormatDocument,
				KeyBindingRemappingPolicy.Remappable,
				platform.PrimaryStroke(KeyCode.F, KeyModifiers.Shift)
			),

			new KeyBindingDescriptor(PaletteCommand.SaveFile, KeyBindingRemappingPolicy.Remappable, platform.PrimaryStroke(KeyCode.S)),

			new KeyBindingDescriptor(PaletteCommand.CloseAll, KeyBindingRemappingPolicy.Remappable),
		]);
	}

	[TestMethod]
	public void Open_TheRecipeOverACommandCatalog_ListsEveryCommandWithItsTitleItsCategoryAndItsShortcut()
	{
		KeyBindingPlatformProfile platform = KeyBindingPlatformProfile.Windows;
		KeyBindingCatalog catalog = CreateCatalog(platform);

		var service = new KeyBindingService(
			catalog,
			new FakeKeyBindingOverrideStore(),
			new KeyBindingServiceOptions { DisplayTextFormatter = new DesktopKeyDisplayTextFormatter(platform) }
		);

		var provider = new FakeCommandQuickPickProvider(catalog, service, s_labels, canRunNow: _ => true, run: _ => { });

		using var host = new QuickPickTestHost(provider);

		host.Open(">");

		// A command without a title shows its command id, and the items are ordered by that label.
		Assert.AreSequenceEqual(["CloseAll", "Format Document", "Save File"], [.. host.Labels]);

		QuickPickItem[] items = [.. host.Controller.State.Rows.Where(row => row.Item is not null).Select(row => row.Item!)];

		Assert.AreSequenceEqual(["File", "Edit", "File"], [.. items.Select(item => item.Description)]);
		Assert.AreSequenceEqual([string.Empty, "Ctrl+Shift+F", "Ctrl+S"], [.. items.Select(item => item.TrailingText)]);

		Assert.AreSequenceEqual(
			[PaletteCommand.CloseAll, PaletteCommand.FormatDocument, PaletteCommand.SaveFile],
			[.. items.Select(item => (string)item.Tag!)]
		);
	}

	[TestMethod]
	public void Accept_TheRecipeOverACommandCatalog_RunsTheCommandOfTheActiveRow()
	{
		KeyBindingPlatformProfile platform = KeyBindingPlatformProfile.Windows;
		KeyBindingCatalog catalog = CreateCatalog(platform);

		var service = new KeyBindingService(catalog, new FakeKeyBindingOverrideStore());
		List<string> executed = [];

		var provider = new FakeCommandQuickPickProvider(catalog, service, s_labels, canRunNow: _ => true, run: executed.Add);

		using var host = new QuickPickTestHost(provider);

		host.Open(">");
		host.Type(">save");

		Assert.AreSequenceEqual(["Save File"], [.. host.Labels]);
		Assert.IsTrue(host.Accept());
		Assert.AreSequenceEqual([PaletteCommand.SaveFile], [.. executed]);
		Assert.IsFalse(host.Controller.State.IsOpen);
	}

	[TestMethod]
	public void Open_ACommandThatDoesNotApplyNow_IsListedDisabledAndNeverRuns()
	{
		KeyBindingPlatformProfile platform = KeyBindingPlatformProfile.Windows;
		KeyBindingCatalog catalog = CreateCatalog(platform);

		var service = new KeyBindingService(catalog, new FakeKeyBindingOverrideStore());
		List<string> executed = [];

		var provider = new FakeCommandQuickPickProvider(
			catalog,
			service,
			s_labels,
			canRunNow: command => command != PaletteCommand.SaveFile,
			run: executed.Add
		);

		using var host = new QuickPickTestHost(provider);

		host.Open(">");
		host.Type(">save");

		Assert.AreSequenceEqual(["Save File"], [.. host.Labels]);
		Assert.IsFalse(host.Controller.State.Rows.Single(row => row.Item is not null).Item!.IsEnabled);
		Assert.IsFalse(host.Accept());
		Assert.IsEmpty(executed);
	}
}
