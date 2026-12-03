namespace Nickelony.Toolkit.Commands.Surface.Tests;

/// <summary>
/// Pins the context menus a surface builds from a list of commands, and the title and the busy state a menu
/// item follows.
/// </summary>
[TestClass]
public sealed class CommandSurfaceContextMenuTests
{
	private static string[] Describe(IReadOnlyList<SurfaceEntry> entries)
	{
		return
		[
			.. entries.Select(entry =>
				entry switch
				{
					SurfaceCommand command => command.CommandId,
					SurfaceMenu menu => $"{menu.Title}>",
					_ => "-",
				}
			),
		];
	}

	private static CommandSurface CreateSurface(out CommandRunner runner, params CommandDescriptor[] extra)
	{
		runner = new CommandRunner(new CommandCatalog([.. TestSurfaceCatalogs.Create([]).Descriptors, .. extra]));
		return new CommandSurface(runner);
	}

	[TestMethod]
	public void CreateContextMenu_ListsTheCommandsInTheOrderGivenWithTheirTitles()
	{
		using CommandSurface surface = CreateSurface(out _);
		using SurfaceContextMenu menu = surface.CreateContextMenu(["edit.undo", ContextMenuEntry.Separator, "file.save", "hidden.command"]);

		Assert.AreSequenceEqual(["edit.undo", "-", "file.save", "hidden.command"], Describe(menu.Entries));
		Assert.AreEqual("Undo", ((SurfaceCommand)menu.Entries[0]).Title);
		Assert.AreEqual("_Save", ((SurfaceCommand)menu.Entries[2]).HeaderText);
	}

	[TestMethod]
	public void CreateContextMenu_ACommandThatHasNoPlacement_IsListedAllTheSame()
	{
		using CommandSurface surface = CreateSurface(out _);
		using SurfaceContextMenu menu = surface.CreateContextMenu(["hidden.command"]);

		Assert.AreSequenceEqual(["hidden.command"], Describe(menu.Entries));
		Assert.IsEmpty(surface.Menus.SelectMany(top => top.Entries).OfType<SurfaceCommand>().Where(command => command.CommandId == "hidden.command"));
	}

	[TestMethod]
	public void CreateContextMenu_AFormerId_ListsTheCommandThatHasItNow()
	{
		using CommandSurface surface = CreateSurface(out _, TestSurfaceCatalogs.Action("edit.redo", "Redo").WithFormerIds("edit.again"));
		using SurfaceContextMenu menu = surface.CreateContextMenu(["edit.again"]);

		Assert.AreSequenceEqual(["edit.redo"], Describe(menu.Entries));
	}

	[TestMethod]
	public void CreateContextMenu_DropsASeparatorThatComesFirstLastOrTwiceInARow()
	{
		using CommandSurface surface = CreateSurface(out _);

		using SurfaceContextMenu menu = surface.CreateContextMenu([
			ContextMenuEntry.Separator,
			"file.new",
			ContextMenuEntry.Separator,
			ContextMenuEntry.Separator,
			"file.save",
			ContextMenuEntry.Separator,
		]);

		Assert.AreSequenceEqual(["file.new", "-", "file.save"], Describe(menu.Entries));
	}

	[TestMethod]
	public void CreateContextMenu_ASubmenu_HoldsItsOwnEntriesAndIsDroppedWhenEmpty()
	{
		using CommandSurface surface = CreateSurface(out _);

		using SurfaceContextMenu menu = surface.CreateContextMenu([
			"file.new",
			ContextMenuEntry.ForSubmenu("More", ["file.save", ContextMenuEntry.Separator], accessKey: 'M'),
			ContextMenuEntry.ForSubmenu("Nothing", [ContextMenuEntry.Separator]),
		]);

		Assert.AreSequenceEqual(["file.new", "More>"], Describe(menu.Entries));

		var more = (SurfaceMenu)menu.Entries[1];

		Assert.AreSequenceEqual(["file.save"], Describe(more.Entries));
		Assert.AreEqual("_More", more.HeaderText);
	}

	[TestMethod]
	public void CreateContextMenu_NothingToList_GivesAnEmptyMenu()
	{
		using CommandSurface surface = CreateSurface(out _);
		using SurfaceContextMenu menu = surface.CreateContextMenu([ContextMenuEntry.Separator]);

		Assert.IsEmpty(menu.Entries);
	}

	[TestMethod]
	public void CreateContextMenu_ACommandTheCatalogLacks_ThrowsNamingIt()
	{
		using CommandSurface surface = CreateSurface(out _);

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => surface.CreateContextMenu(["file.new", "file.missing"]));

		Assert.Contains("file.missing", exception.Message);
	}

	[TestMethod]
	public void CreateContextMenu_ACommandThatNeedsArguments_Throws()
	{
		var rotate = CommandDescriptor.Create<ArgumentsWithoutDefault, int>("rooms.rotate", CommandKind.Action, (_, _, _) => Task.FromResult(1));
		using CommandSurface surface = CreateSurface(out _, rotate);

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => surface.CreateContextMenu(["rooms.rotate"]));

		Assert.Contains("rooms.rotate", exception.Message);
	}

	[TestMethod]
	public void CreateContextMenu_NullListOrEntry_Throws()
	{
		using CommandSurface surface = CreateSurface(out _);

		Assert.ThrowsExactly<ArgumentNullException>(() => surface.CreateContextMenu(null!));
		Assert.ThrowsExactly<ArgumentException>(() => surface.CreateContextMenu(["file.new", null!]));
		Assert.ThrowsExactly<ArgumentNullException>(() => ContextMenuEntry.ForCommand(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => ContextMenuEntry.ForSubmenu(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => ContextMenuEntry.ForSubmenu("More", null!));
	}

	[TestMethod]
	public void CreateContextMenu_TheCommandsFollowTheStateUntilTheMenuIsDisposed()
	{
		string? reason = null;
		CommandDescriptor build = TestSurfaceCatalogs.Action("level.build", "Build").WithAvailability(() => reason);

		using CommandSurface surface = CreateSurface(out CommandRunner runner, build);
		SurfaceContextMenu menu = surface.CreateContextMenu(["level.build"]);
		var item = (SurfaceCommand)menu.Entries[0];

		Assert.IsTrue(item.IsEnabled);

		reason = "No level is open.";
		runner.RaiseCommandStateChanged("level.build");

		Assert.IsFalse(item.IsEnabled);
		Assert.AreEqual("No level is open.", item.UnavailableReason);

		menu.Dispose();
		menu.Dispose();

		reason = null;
		runner.RaiseCommandStateChanged();

		Assert.IsFalse(item.IsEnabled, "A disposed menu is no longer refreshed.");
	}

	[TestMethod]
	public void Refresh_ReadsTheCommandsOfAnOpenContextMenuToo()
	{
		string? reason = "No level is open.";
		CommandDescriptor build = TestSurfaceCatalogs.Action("level.build", "Build").WithAvailability(() => reason);

		using CommandSurface surface = CreateSurface(out _, build);
		using SurfaceContextMenu menu = surface.CreateContextMenu(["level.build"]);

		var item = (SurfaceCommand)menu.Entries[0];

		reason = null;
		surface.Refresh();

		Assert.IsTrue(item.IsEnabled);
	}

	[TestMethod]
	public void Rebuild_LeavesAnOpenContextMenuFollowingItsCommands()
	{
		string? reason = null;
		CommandDescriptor build = TestSurfaceCatalogs.Action("level.build", "Build").WithAvailability(() => reason);

		using CommandSurface surface = CreateSurface(out CommandRunner runner, build);
		using SurfaceContextMenu menu = surface.CreateContextMenu(["level.build"]);

		var item = (SurfaceCommand)menu.Entries[0];

		surface.Rebuild();

		reason = "No level is open.";
		runner.RaiseCommandStateChanged("level.build");

		Assert.IsFalse(item.IsEnabled);
	}

	[TestMethod]
	public void Title_OfACommandWithAContextTitle_FollowsTheStateTheHostAnnounces()
	{
		bool pinned = false;

		CommandDescriptor pin = TestSurfaceCatalogs
			.Action("tab.pin", "Pin tab")
			.WithMenuPlacement("Tab")
			.WithContextTitle(() => pinned ? "Unpin tab" : null);

		var runner = new CommandRunner(new CommandCatalog([pin]));
		using var surface = new CommandSurface(runner);
		var item = (SurfaceCommand)surface.Menus.Single().Entries.Single();

		Assert.AreEqual("Pin tab", item.Title);

		pinned = true;
		runner.RaiseCommandStateChanged("tab.pin");

		Assert.AreEqual("Unpin tab", item.Title);
		Assert.AreEqual("Unpin tab", item.HeaderText);
	}

	[TestMethod]
	public void Title_TheHookWinsOverTheContextTitle_AndSeesItThroughTheDescriptor()
	{
		CommandDescriptor pin = TestSurfaceCatalogs.Action("tab.pin", "Pin tab").WithMenuPlacement("Tab").WithContextTitle(() => "Unpin tab");

		using var surface = new CommandSurface(
			new CommandRunner(new CommandCatalog([pin])),
			new CommandSurfaceHooks { GetTitle = descriptor => descriptor.GetContextTitle() is "Unpin tab" ? "Tab freigeben" : null }
		);

		Assert.AreEqual("Tab freigeben", ((SurfaceCommand)surface.Menus.Single().Entries.Single()).Title);
	}

	[TestMethod]
	public void Title_AContextTitleThatThrows_FallsBackToTheTitle()
	{
		CommandDescriptor pin = TestSurfaceCatalogs
			.Action("tab.pin", "Pin tab")
			.WithMenuPlacement("Tab")
			.WithContextTitle(() => throw new InvalidOperationException("No tab."));

		using var surface = new CommandSurface(new CommandRunner(new CommandCatalog([pin])));

		Assert.AreEqual("Pin tab", ((SurfaceCommand)surface.Menus.Single().Entries.Single()).Title);
	}

	[TestMethod]
	public async Task IsEnabled_OfASingleRunCommand_IsFalseWhileItRunsAndSaysWhy()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		CommandDescriptor build = CommandDescriptor
			.CreateWithoutResult("level.build", CommandKind.Action, async (_, _) => await gate.Task)
			.WithTitle("Build level")
			.WithMenuPlacement("Level")
			.WithSingleRun();

		var runner = new CommandRunner(new CommandCatalog([build]));
		using var surface = new CommandSurface(runner);
		var item = (SurfaceCommand)surface.Menus.Single().Entries.Single();

		Assert.IsTrue(item.IsEnabled);

		Task<CommandRunResult> run = runner.RunAsync(new CommandRunRequest("level.build"));

		Assert.IsFalse(item.IsEnabled);
		Assert.AreEqual("'Build level' is already running.", item.UnavailableReason);

		gate.SetResult();
		await run;

		Assert.IsTrue(item.IsEnabled);
		Assert.IsNull(item.UnavailableReason);
	}

	private sealed record ArgumentsWithoutDefault(int QuarterTurns);
}
