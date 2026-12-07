namespace Nickelony.Toolkit.Commands.Surface.Tests;

/// <summary>
/// Pins the third state of a command, which its context never supports: the surface hides it, and the separators and the
/// submenus that it leaves with nothing to show, where a command that is only unavailable for now stays visible and dimmed.
/// </summary>
[TestClass]
public sealed class CommandSurfaceSupportTests
{
	private static string[] Describe(IEnumerable<SurfaceEntry> entries)
	{
		return
		[
			.. entries.Select(entry =>
				entry switch
				{
					SurfaceCommand command => command.CommandId,
					SurfaceMenu menu => $"{menu.Path}>",
					_ => "-",
				}
			),
		];
	}

	private static string[] DescribeVisible(IReadOnlyList<SurfaceEntry> entries) => Describe(entries.Where(entry => entry.IsVisible));

	private static CommandDescriptor Item(string id, string menu, Func<bool>? isSupported = null, bool beginsGroup = false)
	{
		CommandDescriptor descriptor = TestSurfaceCatalogs.Action(id, id).WithMenuPlacement(menu, beginsGroup);
		return isSupported is null ? descriptor : descriptor.WithSupport(isSupported);
	}

	private static CommandSurface CreateSurface(out CommandRunner runner, params CommandDescriptor[] descriptors)
	{
		runner = new CommandRunner(new CommandCatalog(descriptors));
		return new CommandSurface(runner);
	}

	[TestMethod]
	public void IsVisible_ACommandThatIsUnsupported_IsHiddenWhileADimmedOneStaysVisible()
	{
		using CommandSurface surface = CreateSurface(
			out _,
			Item("edit.cut", "Edit"),
			Item("edit.expand", "Edit", isSupported: () => false),
			TestSurfaceCatalogs.Action("edit.paste", "Paste").WithMenuPlacement("Edit").WithAvailability(() => "Nothing to paste.")
		);

		var expand = (SurfaceCommand)surface.Menus[0].Entries[1];
		var paste = (SurfaceCommand)surface.Menus[0].Entries[2];

		Assert.AreSequenceEqual(["edit.cut", "edit.paste"], DescribeVisible(surface.Menus[0].Entries));
		Assert.IsFalse(expand.IsSupported);
		Assert.IsFalse(expand.IsEnabled);
		Assert.IsFalse(expand.IsVisible);
		Assert.IsTrue(paste.IsSupported);
		Assert.IsFalse(paste.IsEnabled, "The command that is only unavailable for now is dimmed.");
		Assert.IsTrue(paste.IsVisible);
		Assert.AreEqual("Nothing to paste.", paste.UnavailableReason);
	}

	[TestMethod]
	public void IsVisible_ASeparatorBesideHiddenCommands_NeverDanglesOrDoubles()
	{
		bool supported = false;

		using CommandSurface surface = CreateSurface(
			out _,
			Item("a", "Edit", () => supported),
			Item("b", "Edit", beginsGroup: true),
			Item("c", "Edit", beginsGroup: true),
			Item("d", "Edit", () => supported, beginsGroup: true),
			Item("e", "Edit", () => supported),
			Item("f", "Edit", beginsGroup: true),
			Item("g", "Edit", () => supported, beginsGroup: true)
		);

		IReadOnlyList<SurfaceEntry> entries = surface.Menus[0].Entries;

		Assert.AreSequenceEqual(["a", "-", "b", "-", "c", "-", "d", "e", "-", "f", "-", "g"], Describe(entries));
		Assert.AreSequenceEqual(["b", "-", "c", "-", "f"], DescribeVisible(entries), "None before the first, after the last or twice in a row.");

		supported = true;
		surface.Refresh();

		Assert.AreSequenceEqual(["a", "-", "b", "-", "c", "-", "d", "e", "-", "f", "-", "g"], DescribeVisible(entries));
	}

	[TestMethod]
	public void IsVisible_ASubmenuWithNothingLeftToShow_IsHiddenWithItsMenuWhenEveryEntryIs()
	{
		using CommandSurface surface = CreateSurface(
			out _,
			Item("file.new", "File"),
			Item("file.recent1", "File/Recent", isSupported: () => false),
			Item("file.recent2", "File/Recent", isSupported: () => false),
			Item("sel.expand", "Selection", isSupported: () => false),
			Item("sel.shrink", "Selection", isSupported: () => false)
		);

		Assert.AreSequenceEqual(["File"], surface.Menus.Where(menu => menu.IsVisible).Select(menu => menu.Title));
		Assert.AreSequenceEqual(["file.new"], DescribeVisible(surface.Menus[0].Entries));
		Assert.IsFalse(surface.Menus[1].IsVisible);
	}

	[TestMethod]
	public void IsVisible_AToolbarHidesItsSeparatorsTheSameWay()
	{
		bool supported = false;

		var catalog = new CommandCatalog([
			TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main"),
			TestSurfaceCatalogs.Action("b", "B").WithToolbarPlacement("Main", beginsGroup: true).WithSupport(() => supported),
			TestSurfaceCatalogs.Action("c", "C").WithToolbarPlacement("Main", beginsGroup: true),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		Assert.AreSequenceEqual(["a", "-", "c"], DescribeVisible(surface.Toolbars[0].Entries));

		supported = true;
		surface.Refresh();

		Assert.AreSequenceEqual(["a", "-", "b", "-", "c"], DescribeVisible(surface.Toolbars[0].Entries));
	}

	[TestMethod]
	public void StateChange_UpdatesAnOpenSurfaceAndRaisesVisibilityChangedOncePerEntryThatChanged()
	{
		bool supported = false;

		using CommandSurface surface = CreateSurface(
			out CommandRunner runner,
			Item("sel.all", "Selection"),
			Item("sel.expand", "Selection", () => supported, beginsGroup: true)
		);

		SurfaceMenu selection = surface.Menus[0];
		var expand = (SurfaceCommand)selection.Entries[2];
		var separator = selection.Entries[1];
		var raised = new List<string>();

		expand.VisibilityChanged += (_, _) => raised.Add("expand");
		separator.VisibilityChanged += (_, _) => raised.Add("separator");
		selection.VisibilityChanged += (_, _) => raised.Add("menu");

		Assert.AreSequenceEqual(["sel.all"], DescribeVisible(selection.Entries));

		supported = true;
		runner.RaiseCommandStateChanged("sel.expand");

		Assert.AreSequenceEqual(["sel.all", "-", "sel.expand"], DescribeVisible(selection.Entries));
		Assert.AreSequenceEqual(["expand", "separator"], raised.Order());

		raised.Clear();
		runner.RaiseCommandStateChanged();

		Assert.IsEmpty(raised, "A refresh that changed nothing raises nothing.");

		supported = false;
		runner.RaiseCommandStateChanged();

		Assert.AreSequenceEqual(["sel.all"], DescribeVisible(selection.Entries));
		Assert.AreSequenceEqual(["expand", "separator"], raised.Order());
	}

	[TestMethod]
	public void StateChange_AMenuThatLosesItsLastShownCommand_HidesAndRaisesItsOwnVisibilityChanged()
	{
		bool supported = true;

		using CommandSurface surface = CreateSurface(out CommandRunner runner, Item("sel.expand", "Selection", () => supported));

		var raised = 0;

		surface.Menus[0].VisibilityChanged += (_, _) => raised++;

		supported = false;
		runner.RaiseCommandStateChanged("sel.expand");

		Assert.IsFalse(surface.Menus[0].IsVisible);
		Assert.AreEqual(1, raised);

		supported = true;
		runner.RaiseCommandStateChanged("sel.expand");

		Assert.IsTrue(surface.Menus[0].IsVisible);
		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void StateChange_AHandlerThatThrows_IsReportedAndDoesNotHideTheChangeFromTheNextOne()
	{
		bool supported = false;
		var faults = new List<Exception>();

		var runner = new CommandRunner(new CommandCatalog([Item("sel.expand", "Selection", () => supported)]));
		using var surface = new CommandSurface(runner, reportFault: faults.Add);

		SurfaceEntry expand = surface.Menus[0].Entries[0];
		var seen = 0;

		expand.VisibilityChanged += (_, _) => throw new InvalidOperationException("A handler broke.");
		expand.VisibilityChanged += (_, _) => seen++;

		supported = true;
		runner.RaiseCommandStateChanged();

		Assert.AreEqual(1, seen);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public void CreateContextMenu_AListedCommandThatIsUnsupported_IsHiddenWithItsSeparators()
	{
		bool supported = false;

		using CommandSurface surface = CreateSurface(
			out CommandRunner runner,
			Item("edit.cut", "Edit"),
			Item("sel.expand", "Selection", () => supported),
			Item("edit.paste", "Edit")
		);

		using SurfaceContextMenu menu = surface.CreateContextMenu([
			"edit.cut",
			ContextMenuEntry.Separator,
			"sel.expand",
			ContextMenuEntry.Separator,
			"edit.paste",
		]);

		Assert.AreSequenceEqual(["edit.cut", "-", "edit.paste"], DescribeVisible(menu.Entries));

		supported = true;
		runner.RaiseCommandStateChanged("sel.expand");

		Assert.AreSequenceEqual(["edit.cut", "-", "sel.expand", "-", "edit.paste"], DescribeVisible(menu.Entries));
	}

	[TestMethod]
	public void IsVisible_ASubmenuHiddenBetweenTwoSeparators_CollapsesThemToOne()
	{
		using CommandSurface surface = CreateSurface(
			out _,
			Item("a", "Edit"),
			Item("hidden", "Edit", () => false, beginsGroup: true),
			Item("sub.one", "Edit/Sub", () => false),
			Item("sub.two", "Edit/Sub", () => false),
			Item("b", "Edit", beginsGroup: true)
		);

		IReadOnlyList<SurfaceEntry> entries = surface.Menus[0].Entries;

		Assert.AreSequenceEqual(["a", "-", "hidden", "Edit/Sub>", "-", "b"], Describe(entries));
		Assert.AreSequenceEqual(["a", "-", "b"], DescribeVisible(entries));
	}

	[TestMethod]
	public void IsVisible_ASubmenuThatBeginsAGroupAndIsHidden_LeavesNoSeparator()
	{
		bool supported = false;

		using CommandSurface surface = CreateSurface(
			out CommandRunner runner,
			Item("a", "Edit"),
			Item("sub.one", "Edit/Sub", () => supported, beginsGroup: true),
			Item("sub.two", "Edit/Sub", () => supported)
		);

		IReadOnlyList<SurfaceEntry> entries = surface.Menus[0].Entries;

		Assert.AreSequenceEqual(["a", "-", "Edit/Sub>"], Describe(entries));
		Assert.AreSequenceEqual(["a"], DescribeVisible(entries));

		supported = true;
		runner.RaiseCommandStateChanged();

		Assert.AreSequenceEqual(["a", "-", "Edit/Sub>"], DescribeVisible(entries));
	}

	[TestMethod]
	public void IsVisible_ACommandWhoseSupportCheckThrows_IsSupportedAndShown()
	{
		using CommandSurface surface = CreateSurface(
			out _,
			Item("sel.expand", "Selection", () => throw new InvalidOperationException("The language is gone."))
		);

		var expand = (SurfaceCommand)surface.Menus[0].Entries[0];

		Assert.IsTrue(expand.IsSupported);
		Assert.IsTrue(expand.IsVisible);
		Assert.IsTrue(expand.IsEnabled, "The run starts and reports the fault, as for an availability check that throws.");
	}

	[TestMethod]
	public void IsVisible_AToolbarWhoseCommandsAreAllUnsupported_IsHiddenAndShowsAgain()
	{
		bool supported = false;

		var catalog = new CommandCatalog([
			TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main").WithSupport(() => supported),
			TestSurfaceCatalogs.Action("b", "B").WithToolbarPlacement("Main", beginsGroup: true).WithSupport(() => supported),
			TestSurfaceCatalogs.Action("c", "C").WithToolbarPlacement("Other"),
		]);

		var runner = new CommandRunner(catalog);
		using var surface = new CommandSurface(runner);

		SurfaceToolbar main = surface.Toolbars[0];
		var raised = 0;

		main.VisibilityChanged += (_, _) => raised++;

		Assert.IsFalse(main.IsVisible);
		Assert.IsTrue(surface.Toolbars[1].IsVisible);

		supported = true;
		runner.RaiseCommandStateChanged();

		Assert.IsTrue(main.IsVisible);
		Assert.AreEqual(1, raised);

		supported = false;
		runner.RaiseCommandStateChanged();

		Assert.IsFalse(main.IsVisible);
		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void Refresh_AsksTheSupportCheckAndTheAvailabilityCheckOncePerCommand()
	{
		int supportChecks = 0;
		int availabilityChecks = 0;

		CommandDescriptor command = TestSurfaceCatalogs
			.Action("sel.expand", "Expand")
			.WithMenuPlacement("Selection")
			.WithSupport(() =>
			{
				supportChecks++;
				return true;
			})
			.WithAvailability(() =>
			{
				availabilityChecks++;
				return null;
			});

		using CommandSurface surface = CreateSurface(out CommandRunner runner, command);

		supportChecks = 0;
		availabilityChecks = 0;

		surface.Refresh();

		Assert.AreEqual(1, supportChecks);
		Assert.AreEqual(1, availabilityChecks);

		runner.RaiseCommandStateChanged("sel.expand");

		Assert.AreEqual(2, supportChecks);
		Assert.AreEqual(2, availabilityChecks);
	}

	[TestMethod]
	public void CreateContextMenu_EveryListedCommandUnsupported_ShowsNothing()
	{
		using CommandSurface surface = CreateSurface(out _, Item("sel.expand", "Selection", () => false));
		using SurfaceContextMenu menu = surface.CreateContextMenu(["sel.expand"]);

		Assert.IsEmpty(DescribeVisible(menu.Entries));
	}
}
