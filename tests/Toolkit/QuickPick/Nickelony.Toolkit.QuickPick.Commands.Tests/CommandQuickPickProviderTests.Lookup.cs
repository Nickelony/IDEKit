using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands.Tests;

public sealed partial class CommandQuickPickProviderTests
{
	[TestMethod]
	public async Task GetItemsAsync_ACommandWithFormerIdsAndSearchAliases_CarriesThemOnItsItem()
	{
		CommandDescriptor save = TestCommands.Simple("file.save", "Save").WithFormerIds("file.write").WithSearchAliases("store", "write to disk");

		QuickPickItem item = (await ListAsync(CreateProvider(new CommandCatalog([save])))).Single();

		Assert.AreEqual("file.save", item.Key);
		Assert.AreSequenceEqual(["file.write"], item.FormerKeys);
		Assert.AreSequenceEqual(["store", "write to disk"], item.SearchAliases);
	}

	[TestMethod]
	public async Task GetItemsAsync_ACommandWithoutFormerIdsOrAliases_CarriesNone()
	{
		QuickPickItem item = (await ListAsync(CreateProvider(new CommandCatalog([TestCommands.Simple("file.save", "Save")])))).Single();

		Assert.IsEmpty(item.FormerKeys);
		Assert.IsEmpty(item.SearchAliases);
	}

	[TestMethod]
	public async Task GetItemsAsync_AContextTitle_IsTheLabelUnlessTheHookAnswers()
	{
		bool pinned = false;

		CommandDescriptor pin = TestCommands.Simple("tab.pin", "Pin tab").WithContextTitle(() => pinned ? "Unpin tab" : null);
		CommandQuickPickProvider plain = CreateProvider(new CommandCatalog([pin]));

		Assert.AreEqual("Pin tab", (await ListAsync(plain)).Single().Label);

		pinned = true;

		Assert.AreEqual("Unpin tab", (await ListAsync(plain)).Single().Label);

		CommandQuickPickProvider translated = CreateProvider(
			new CommandCatalog([pin]),
			new CommandQuickPickHooks { GetTitle = descriptor => descriptor.GetContextTitle() is "Unpin tab" ? "Tab freigeben" : null }
		);

		Assert.AreEqual("Tab freigeben", (await ListAsync(translated)).Single().Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_AContextTitleThatThrows_ListsTheCommandUnderItsTitle_AndReportsTheFault()
	{
		CommandDescriptor pin = TestCommands.Simple("tab.pin", "Pin tab").WithContextTitle(() => throw new InvalidOperationException("No tab."));
		List<Exception> faults = [];

		QuickPickItem item = (await ListAsync(CreateProvider(new CommandCatalog([pin]), reportFault: faults.Add))).Single();

		Assert.AreEqual("Pin tab", item.Label);
		Assert.AreEqual("No tab.", Assert.ContainsSingle(faults).Message);
	}

	[TestMethod]
	public async Task GetItemsAsync_AHookThatThrowsForOneCommand_ShowsTheTextOfItsDescriptorAndKeepsTheOthers()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save", "File"), TestCommands.Simple("file.open", "Open", "File")]);
		List<Exception> faults = [];

		CommandQuickPickProvider provider = CreateProvider(
			catalog,

			new CommandQuickPickHooks
			{
				GetTitle = descriptor => descriptor.Id == "file.save" ? throw new InvalidOperationException("title") : "Offnen",
				GetCategory = descriptor => descriptor.Id == "file.open" ? throw new InvalidOperationException("category") : "Datei",
				GetShortcutText = descriptor => descriptor.Id == "file.save" ? "Ctrl+S" : throw new InvalidOperationException("shortcut"),
			},

			reportFault: faults.Add
		);

		IReadOnlyList<QuickPickItem> items = await ListAsync(provider);

		QuickPickItem save = items.Single(static item => item.Key == "file.save");
		QuickPickItem open = items.Single(static item => item.Key == "file.open");

		Assert.AreEqual("Save", save.Label, "A title hook that throws shows the title of the descriptor.");
		Assert.AreEqual("Datei", save.Description);
		Assert.AreEqual("Ctrl+S", save.TrailingText);

		Assert.AreEqual("Offnen", open.Label, "The other commands keep the answers of their hooks.");
		Assert.AreEqual("File", open.Description, "A category hook that throws shows the category of the descriptor.");
		Assert.IsNull(open.TrailingText, "A shortcut hook that throws shows no shortcut.");

		Assert.AreSequenceEqual(["category", "shortcut", "title"], faults.Select(static fault => fault.Message).Order());
	}

	[TestMethod]
	public async Task GetItemsAsync_AHookThatThrows_WithNoReportFault_StillListsTheCommand()
	{
		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save", "File")]);

		CommandQuickPickProvider provider = CreateProvider(
			catalog,
			new CommandQuickPickHooks { GetTitle = _ => throw new InvalidOperationException("title") }
		);

		Assert.AreEqual("Save", (await ListAsync(provider)).Single().Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_ASingleRunCommandThatIsRunning_IsDimmedWithTheReason()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		CommandDescriptor build = TestCommands.WithHandler("level.build", async (_, _) => await gate.Task).WithTitle("Build level").WithSingleRun();

		var runner = new CommandRunner(new CommandCatalog([build]));
		var provider = new CommandQuickPickProvider(runner);

		Assert.IsTrue((await ListAsync(provider)).Single().IsEnabled);

		Task<CommandRunResult> run = runner.RunAsync(new CommandRunRequest("level.build"));
		QuickPickItem busy = (await ListAsync(provider)).Single();

		Assert.IsFalse(busy.IsEnabled);
		Assert.AreEqual("'Build level' is already running.", busy.Detail);

		gate.SetResult();
		await run;

		Assert.IsTrue((await ListAsync(provider)).Single().IsEnabled);
	}
}
