using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.QuickPick.Commands;

namespace Nickelony.Toolkit.QuickPick.CommandsOnly.Tests;

/// <summary>
/// Pins the command palette recipe of the quick pick guide: a host that references the commands,
/// the key bindings and the quick pick only lists the commands of a catalog with the shortcuts of the key bindings,
/// filters them and runs the command that the user accepts. The project has no reference to a CodeKit package,
/// so the recipe compiles without one.
/// </summary>
[TestClass]
public sealed class CommandPaletteRecipeTests
{
	private static class PaletteCommand
	{
		internal const string FormatDocument = "edit.formatDocument";
		internal const string SaveFile = "file.save";
		internal const string CloseAll = "file.closeAll";
	}

	private static CommandDescriptor Command(string id, string? title, string category, List<string> ran)
	{
		CommandDescriptor command = CommandDescriptor
			.CreateWithoutResult(
				id,
				CommandKind.Action,

				(_, _) =>
				{
					ran.Add(id);
					return Task.CompletedTask;
				}
			)
			.WithCategory(category);

		return title is null ? command : command.WithTitle(title);
	}

	private static CommandCatalog CreateCommands(List<string> ran)
	{
		return new([
			Command(id: PaletteCommand.FormatDocument, title: "Format Document", category: "Edit", ran),
			Command(id: PaletteCommand.SaveFile, title: "Save File", category: "File", ran),
			Command(id: PaletteCommand.CloseAll, title: null, category: "File", ran),
		]);
	}

	// The key bindings name the commands by id and know nothing of the commands, so the host joins them by the id.
	private static KeyBindingService CreateKeyBindings(PrimaryModifierProfile primary, KeyDisplayProfile display)
	{
		return KeyBindingService
			.CreateAsync(
				new KeyBindingCatalog([
					new KeyBindingDescriptor(
						PaletteCommand.FormatDocument,
						KeyBindingRemappingPolicy.Remappable,
						primary.Stroke(KeyCode.F, KeyModifiers.Shift)
					),

					new KeyBindingDescriptor(PaletteCommand.SaveFile, KeyBindingRemappingPolicy.Remappable, primary.Stroke(KeyCode.S)),
					new KeyBindingDescriptor(PaletteCommand.CloseAll, KeyBindingRemappingPolicy.Remappable),
				]),

				new RecordingOverrideStore(),
				new KeyBindingServiceOptions { DisplayTextFormatter = new DesktopKeyDisplayTextFormatter(display) }
			)
			.GetAwaiter()
			.GetResult();
	}

	[TestMethod]
	public void Open_TheRecipeOverACommandCatalog_ListsEveryCommandWithItsTitleItsCategoryAndItsShortcut()
	{
		List<string> ran = [];
		CommandCatalog catalog = CreateCommands(ran);
		KeyBindingService keyBindings = CreateKeyBindings(PrimaryModifierProfile.Windows, KeyDisplayProfile.Windows);

		var provider = new CommandQuickPickProvider(
			new CommandRunner(catalog),
			new CommandQuickPickHooks { GetShortcutText = descriptor => keyBindings.GetShortcutText(descriptor.Id) }
		);

		using var host = new QuickPickTestHost(provider);

		host.Open(">");

		// A command without a title shows its command id, and the items are ordered by that label.
		Assert.AreSequenceEqual([PaletteCommand.CloseAll, "Format Document", "Save File"], [.. host.Labels]);

		QuickPickItem[] items = [.. host.Controller.State.Rows.Where(row => row.Item is not null).Select(row => row.Item!)];

		Assert.AreSequenceEqual(["File", "Edit", "File"], [.. items.Select(item => item.Description)]);
		Assert.AreSequenceEqual([null, "Ctrl+Shift+F", "Ctrl+S"], [.. items.Select(item => item.TrailingText)]);

		Assert.AreSequenceEqual(
			[PaletteCommand.CloseAll, PaletteCommand.FormatDocument, PaletteCommand.SaveFile],
			[.. items.Select(item => item.Key)]
		);

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Accept_TheRecipeOverACommandCatalog_RunsTheCommandOfTheActiveRow()
	{
		List<string> ran = [];
		CommandCatalog catalog = CreateCommands(ran);

		var provider = new CommandQuickPickProvider(new CommandRunner(catalog));

		using var host = new QuickPickTestHost(provider);

		host.Open(">");
		host.Type(">save");

		Assert.AreSequenceEqual(["Save File"], [.. host.Labels]);
		Assert.IsTrue(host.Accept());
		Assert.AreSequenceEqual([PaletteCommand.SaveFile], [.. ran]);
		Assert.IsFalse(host.Controller.State.IsOpen);
	}

	[TestMethod]
	public void Open_ACommandThatDoesNotApplyNow_IsListedDisabledAndNeverRuns()
	{
		List<string> ran = [];

		var catalog = new CommandCatalog([
			Command(id: PaletteCommand.SaveFile, title: "Save File", category: "File", ran).WithAvailability(() => "Open a document first."),
		]);

		var provider = new CommandQuickPickProvider(new CommandRunner(catalog));

		using var host = new QuickPickTestHost(provider);

		host.Open(">");
		host.Type(">save");

		Assert.AreSequenceEqual(["Save File"], [.. host.Labels]);
		Assert.IsFalse(host.Controller.State.Rows.Single(row => row.Item is not null).Item!.IsEnabled);
		Assert.AreEqual("Open a document first.", host.Controller.State.Rows.Single(row => row.Item is not null).Item!.Detail);
		Assert.IsFalse(host.Accept());
		Assert.IsEmpty(ran);
	}
}
