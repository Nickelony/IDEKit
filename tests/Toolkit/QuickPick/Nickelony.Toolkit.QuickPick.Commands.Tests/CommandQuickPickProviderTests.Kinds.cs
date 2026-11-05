using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands.Tests;

public sealed partial class CommandQuickPickProviderTests
{
	private static async Task<string[]> KeysAsync(CommandQuickPickProvider provider) => [.. (await ListAsync(provider)).Select(item => item.Key)];

	[TestMethod]
	public async Task GetItemsAsync_ACommandThatNeedsArguments_IsNotListed()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save"), TestCommands.NeedsArguments("rooms.rotate", "Rotate rooms")]);
		Assert.AreSequenceEqual(["file.save"], await KeysAsync(CreateProvider(catalog)));
	}

	[TestMethod]
	public async Task GetItemsAsync_APresetOfACommandThatNeedsArguments_IsListedAndItsTargetIsNot()
	{
		CommandDescriptor rotate = TestCommands.NeedsArguments("rooms.rotate", "Rotate rooms");

		CommandDescriptor clockwise = CommandDescriptor
			.Preset("rooms.rotateClockwise", rotate, new TestCommands.CountArguments(-1))
			.WithTitle("Rotate clockwise");

		var catalog = new CommandCatalog([rotate, clockwise]);

		Assert.AreSequenceEqual(["rooms.rotateClockwise"], await KeysAsync(CreateProvider(catalog)));
	}

	[TestMethod]
	public async Task GetItemsAsync_ACommandWhoseArgumentsAllHaveADefault_IsListed()
	{
		var catalog = new CommandCatalog([TestCommands.AllDefaults("view.margin")]);
		Assert.AreSequenceEqual(["view.margin"], await KeysAsync(CreateProvider(catalog)));
	}

	[TestMethod]
	public async Task GetItemsAsync_AQueryCommand_IsNotListedByDefault()
	{
		var catalog = new CommandCatalog([
			TestCommands.Simple("file.save", "Save"),
			TestCommands.Simple("view.selection", "Selection", kind: CommandKind.Query),
		]);

		Assert.AreSequenceEqual(["file.save"], await KeysAsync(CreateProvider(catalog)));
	}

	[TestMethod]
	public async Task GetItemsAsync_AQueryCommand_IsListedWhenTheOptionAsksForQueries()
	{
		var catalog = new CommandCatalog([
			TestCommands.Simple("file.save", "Save"),
			TestCommands.Simple("view.selection", "Selection", kind: CommandKind.Query),
		]);

		CommandQuickPickProvider provider = CreateProvider(catalog, options: new CommandQuickPickOptions { IncludeQueries = true });

		Assert.AreSequenceEqual(["file.save", "view.selection"], await KeysAsync(provider));
	}

	[TestMethod]
	public async Task GetItemsAsync_AnInteractiveCommand_IsListedBecauseAPersonIsPresent()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("window.settings", "Settings", kind: CommandKind.Interactive)]);
		Assert.AreSequenceEqual(["window.settings"], await KeysAsync(CreateProvider(catalog)));
	}

	[TestMethod]
	public void Options_TheDefaultsListNoQueriesAndATextCannotBeNull()
	{
		Assert.IsFalse(CommandQuickPickOptions.Default.IncludeQueries);
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandQuickPickOptions { Name = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandQuickPickOptions { Placeholder = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandQuickPickOptions { EmptyText = null! });
	}
}
