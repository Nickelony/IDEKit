namespace Nickelony.Toolkit.Commands.Surface.Tests;

[TestClass]
public sealed class CommandSurfaceTests
{
	private static string[] Describe(IReadOnlyList<SurfaceEntry> entries)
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

	[TestMethod]
	public void Menus_ListTheCommandsByPlacement_WithASeparatorAndASubmenu()
	{
		var runner = new CommandRunner(TestSurfaceCatalogs.Create([]));
		using var surface = new CommandSurface(runner);

		Assert.AreSequenceEqual(["File", "Edit"], surface.Menus.Select(menu => menu.Title));
		Assert.AreSequenceEqual(["file.new", "File/Recent>", "-", "file.save"], Describe(surface.Menus[0].Entries));
		Assert.IsInstanceOfType<SurfaceSeparator>(surface.Menus[0].Entries[2]);
		Assert.AreSequenceEqual(["edit.undo", "view.wordWrap"], Describe(surface.Menus[1].Entries));

		var recent = (SurfaceMenu)surface.Menus[0].Entries[1];

		Assert.AreEqual("Recent", recent.Title);
		Assert.AreSequenceEqual(["file.openRecent"], Describe(recent.Entries));
	}

	[TestMethod]
	public void Menus_LeaveOutACommandWithNoPlacement_AndNeverStartTheSeparatorAMenu()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("Only", beginsGroup: true),
			TestSurfaceCatalogs.Action("b", "B"),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		Assert.AreSequenceEqual(["a"], Describe(surface.Menus.Single().Entries));
	}

	[TestMethod]
	public void Toolbars_ListTheCommandsOfTheNamedToolbar_WithTheIconAndTheSeparator()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));

		SurfaceToolbar toolbar = surface.Toolbars.Single();

		Assert.AreEqual("Main", toolbar.Name);
		Assert.AreSequenceEqual(["file.new", "file.save", "-", "edit.undo"], Describe(toolbar.Entries));
		Assert.AreEqual("new", ((SurfaceCommand)toolbar.Entries[0]).IconKey);
	}

	[TestMethod]
	public void Toolbars_FollowThePlacementOrder_ApartFromTheMenusAndKeepTheCatalogOrderForTheSameOrder()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("file.save", "Save").WithMenuPlacement("File").WithToolbarPlacement("Main"),
			TestSurfaceCatalogs.Action("edit.undo", "Undo").WithMenuPlacement("File").WithToolbarPlacement("Main"),
			TestSurfaceCatalogs.Action("nav.back", "Back").WithMenuPlacement("File").WithToolbarPlacement("Main", order: -2),
			TestSurfaceCatalogs.Action("nav.forward", "Forward").WithMenuPlacement("File").WithToolbarPlacement("Main", order: -1),
			TestSurfaceCatalogs.Action("view.zoom", "Zoom").WithMenuPlacement("File").WithToolbarPlacement("Main", order: 5),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		// The toolbar puts Back and Forward first and Zoom last, and the commands of the order 0 keep their catalog order between them.
		Assert.AreSequenceEqual(["nav.back", "nav.forward", "file.save", "edit.undo", "view.zoom"], Describe(surface.Toolbars.Single().Entries));

		// The menu is the catalog order, whatever the toolbar does.
		Assert.AreSequenceEqual(["file.save", "edit.undo", "nav.back", "nav.forward", "view.zoom"], Describe(surface.Menus.Single().Entries));
	}

	[TestMethod]
	public void Placement_IsThePlacementThatPutTheItemOnItsMenuOrToolbar_AndNullInAContextMenu()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("file.save", "Save").WithMenuPlacement("File/Recent").WithToolbarPlacement("Main", order: 3),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		var onMenu = (SurfaceCommand)((SurfaceMenu)surface.Menus.Single().Entries.Single()).Entries.Single();
		var onToolbar = (SurfaceCommand)surface.Toolbars.Single().Entries.Single();

		Assert.AreEqual("File/Recent", onMenu.Placement?.Container);
		Assert.AreEqual("Main", onToolbar.Placement?.Container);
		Assert.AreEqual(3, onToolbar.Placement?.Order);

		using SurfaceContextMenu menu = surface.CreateContextMenu(["file.save"]);

		Assert.IsNull(((SurfaceCommand)menu.Entries.Single()).Placement);
	}

	[TestMethod]
	public void Toolbars_ASeparatorStaysBeforeItsCommandWhereverTheCommandLands()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main"),
			TestSurfaceCatalogs.Action("b", "B").WithToolbarPlacement("Main", beginsGroup: true, order: 1),
			TestSurfaceCatalogs.Action("c", "C").WithToolbarPlacement("Main", order: 0),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		Assert.AreSequenceEqual(["a", "c", "-", "b"], Describe(surface.Toolbars.Single().Entries));
	}

	[TestMethod]
	public void HeaderText_MarksTheAccessKeyInThePlainTitle_AndDoublesAnUnderscore()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("a", "Save as").WithAccessKey('A').WithMenuPlacement("File"),
			TestSurfaceCatalogs.Action("b", "read_me").WithAccessKey('M').WithMenuPlacement("File"),
			TestSurfaceCatalogs.Action("c", "Close").WithAccessKey('Z').WithMenuPlacement("File"),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));
		SurfaceCommand[] commands = [.. surface.Menus.Single().Entries.OfType<SurfaceCommand>()];

		Assert.AreEqual("S_ave as", commands[0].HeaderText);
		Assert.AreEqual("Save as", commands[0].Title);
		Assert.AreEqual("read___me", commands[1].HeaderText);
		Assert.AreEqual("Close", commands[2].HeaderText);
	}

	[TestMethod]
	public void IsEnabled_FollowsTheAvailabilityWhenTheHostNotifiesTheRunner()
	{
		string? reason = null;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));
		using var surface = new CommandSurface(runner);

		var save = (SurfaceCommand)surface.Menus[0].Entries[^1];

		int changes = 0;
		int canExecuteChanges = 0;

		save.Changed += (_, _) => changes++;
		save.Command.CanExecuteChanged += (_, _) => canExecuteChanges++;

		Assert.IsTrue(save.IsEnabled);
		Assert.IsTrue(save.Command.CanExecute(null));

		reason = "Nothing to save.";
		runner.RaiseCommandStateChanged("file.save");

		Assert.IsFalse(save.IsEnabled);
		Assert.AreEqual("Nothing to save.", save.UnavailableReason);
		Assert.IsFalse(save.Command.CanExecute(null));
		Assert.AreEqual(1, canExecuteChanges);
		Assert.AreEqual(1, changes);

		reason = null;
		runner.RaiseCommandStateChanged();

		Assert.IsTrue(save.IsEnabled);
		Assert.IsNull(save.UnavailableReason);
		Assert.AreEqual(2, canExecuteChanges);
	}

	[TestMethod]
	public void CommandStateChanged_ForAnotherCommand_LeavesTheItemAlone()
	{
		string? reason = null;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));
		using var surface = new CommandSurface(runner);
		var save = (SurfaceCommand)surface.Menus[0].Entries[^1];

		reason = "Nothing to save.";
		runner.RaiseCommandStateChanged("edit.undo");

		Assert.IsTrue(save.IsEnabled);

		surface.Refresh();

		Assert.IsFalse(save.IsEnabled);
	}

	[TestMethod]
	public void IsChecked_FollowsTheCheckedStateOfTheCommand()
	{
		bool wrapped = false;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], wordWrap: () => wrapped));
		using var surface = new CommandSurface(runner);
		var wrap = (SurfaceCommand)surface.Menus[1].Entries[^1];

		Assert.IsTrue(wrap.IsCheckable);
		Assert.IsFalse(wrap.IsChecked);

		wrapped = true;
		runner.RaiseCommandStateChanged("view.wordWrap");

		Assert.IsTrue(wrap.IsChecked);

		var undo = (SurfaceCommand)surface.Menus[1].Entries[0];

		Assert.IsFalse(undo.IsCheckable);
		Assert.IsFalse(undo.IsChecked);
	}

	[TestMethod]
	public void ShortcutText_ComesFromTheHook_AndFollowsARefresh()
	{
		Dictionary<string, string> shortcuts = new() { ["file.save"] = "Ctrl+S" };

		using var surface = new CommandSurface(
			new CommandRunner(TestSurfaceCatalogs.Create([])),
			new CommandSurfaceHooks { GetShortcutText = descriptor => shortcuts.GetValueOrDefault(descriptor.Id) }
		);

		var save = (SurfaceCommand)surface.Menus[0].Entries[^1];
		var undo = (SurfaceCommand)surface.Menus[1].Entries[0];

		Assert.AreEqual("Ctrl+S", save.ShortcutText);
		Assert.AreEqual(string.Empty, undo.ShortcutText);

		shortcuts["file.save"] = "Ctrl+Shift+S";
		surface.Refresh();

		Assert.AreEqual("Ctrl+Shift+S", save.ShortcutText);
	}

	[TestMethod]
	public void Hooks_TranslateTheTitleOfACommand_AndTheHeaderOfAMenuOnARebuild()
	{
		string language = "en";

		using var surface = new CommandSurface(
			new CommandRunner(TestSurfaceCatalogs.Create([])),

			new CommandSurfaceHooks
			{
				GetTitle = descriptor => language == "de" && descriptor.Id == "file.save" ? "Speichern" : null,
				GetMenuTitle = path => language == "de" && path == "File" ? "Datei" : null,

				GetMenuAccessKey = path =>
					path != "File" ? null
					: language == "de" ? 'D'
					: 'F',
			}
		);

		var save = (SurfaceCommand)surface.Menus[0].Entries[^1];

		Assert.AreEqual("Save", save.Title);
		Assert.AreEqual("_File", surface.Menus[0].HeaderText);

		language = "de";
		surface.Refresh();

		Assert.AreEqual("Speichern", save.Title);
		Assert.AreEqual("File", surface.Menus[0].Title);

		surface.Rebuild();

		Assert.AreEqual("Datei", surface.Menus[0].Title);
		Assert.AreEqual("_Datei", surface.Menus[0].HeaderText);
	}

	[TestMethod]
	public void Command_Execute_StartsTheCommandOnTheRunner()
	{
		List<string> runs = [];
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create(runs)));

		((SurfaceCommand)surface.Menus[0].Entries[0]).Command.Execute(null);

		Assert.AreSequenceEqual(["file.new"], runs);
	}

	[TestMethod]
	public void Rebuilt_FollowsAChangeOfANotifyingCatalog()
	{
		var catalog = new FakeNotifyingCatalog([TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One")]);
		using var surface = new CommandSurface(new CommandRunner(catalog));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		Assert.AreSequenceEqual(["One"], surface.Menus.Select(menu => menu.Title));

		catalog.Replace([
			TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One"),
			TestSurfaceCatalogs.Action("b", "B").WithMenuPlacement("Two"),
		]);

		Assert.AreEqual(1, rebuilt);
		Assert.AreSequenceEqual(["One", "Two"], surface.Menus.Select(menu => menu.Title));
	}

	[TestMethod]
	public void CommandsChanged_OfAFakeCatalog_ReportsTheIdsThatJoinedLeftAndWereReplaced_WhileTheSurfaceRebuilds()
	{
		CommandDescriptor kept = TestSurfaceCatalogs.Action("kept", "Kept").WithMenuPlacement("One");

		var catalog = new FakeNotifyingCatalog([
			kept,
			TestSurfaceCatalogs.Action("old", "Old").WithMenuPlacement("One"),
			TestSurfaceCatalogs.Action("same", "Same").WithMenuPlacement("One"),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		List<CommandsChangedEventArgs> changes = [];

		catalog.CommandsChanged += (_, e) => changes.Add(e);

		catalog.Replace([
			kept,
			TestSurfaceCatalogs.Action("same", "Same again").WithMenuPlacement("One"),
			TestSurfaceCatalogs.Action("new", "New").WithMenuPlacement("Two"),
		]);

		CommandsChangedEventArgs change = Assert.ContainsSingle(changes);

		Assert.AreSequenceEqual(["new"], change.AddedIds);
		Assert.AreSequenceEqual(["old"], change.RemovedIds);
		Assert.AreSequenceEqual(["same"], change.ReplacedIds);
		Assert.IsNull(change.Contributor);
		Assert.AreSequenceEqual(["One", "Two"], surface.Menus.Select(menu => menu.Title));
	}

	[TestMethod]
	public void Rebuilt_ARegistrationOnAMutableCatalogAddsItsCommands_AndDisposingTheHandleRemovesThem()
	{
		var catalog = new MutableCommandCatalog();

		catalog.Register([TestSurfaceCatalogs.Action("host.open", "Open").WithMenuPlacement("File")], "host");

		using var surface = new CommandSurface(new CommandRunner(catalog));

		int rebuilt = 0;
		List<CommandsChangedEventArgs> changes = [];

		surface.Rebuilt += (_, _) => rebuilt++;
		catalog.CommandsChanged += (_, e) => changes.Add(e);

		IDisposable plugin = catalog.Register([TestSurfaceCatalogs.Action("acme.go", "Go").WithMenuPlacement("Acme")], "acme");

		Assert.AreEqual(1, rebuilt);
		Assert.AreSequenceEqual(["File", "Acme"], surface.Menus.Select(menu => menu.Title));
		Assert.AreSequenceEqual(["acme.go"], changes[0].AddedIds);
		Assert.AreEqual("acme", changes[0].Contributor);

		plugin.Dispose();

		Assert.AreEqual(2, rebuilt);
		Assert.AreSequenceEqual(["File"], surface.Menus.Select(menu => menu.Title));
		Assert.AreSequenceEqual(["acme.go"], changes[1].RemovedIds);
	}

	[TestMethod]
	public void Rebuilt_ARegistrationFromAnotherThread_RebuildsOnTheDispatcherThread()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var catalog = new MutableCommandCatalog();
		var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = dispatcher });

		using var surface = new CommandSurface(runner);
		using var rebuilt = new ManualResetEventSlim();

		int rebuiltOn = 0;

		surface.Rebuilt += (_, _) =>
		{
			rebuiltOn = Environment.CurrentManagedThreadId;
			rebuilt.Set();
		};

		catalog.Register([TestSurfaceCatalogs.Action("acme.go", "Go").WithMenuPlacement("Acme")], "acme");

		Assert.IsTrue(rebuilt.Wait(TimeSpan.FromSeconds(10)));
		Assert.AreEqual(dispatcher.ThreadId, rebuiltOn);
		Assert.AreSequenceEqual(["Acme"], surface.Menus.Select(menu => menu.Title));
	}

	[TestMethod]
	public void Rebuilt_RegistrationsOfOneTurnOfTheDispatcher_AreOneRebuildThatSeesAllOfThem()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var catalog = new MutableCommandCatalog();
		var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = dispatcher });

		using var surface = new CommandSurface(runner);
		using var held = new ManualResetEventSlim();

		// The dispatcher thread is busy, so the registrations all come in before it can rebuild.
		_ = dispatcher.InvokeAsync(() => held.Wait(TimeSpan.FromSeconds(10)));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		for (int index = 0; index < 30; index++)
			_ = catalog.Register([TestSurfaceCatalogs.Action($"acme.go{index}", "Go").WithMenuPlacement($"Menu{index}")]);

		held.Set();
		dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();

		Assert.AreEqual(1, rebuilt);
		Assert.HasCount(30, surface.Menus);
	}

	[TestMethod]
	public void BeginUpdate_HoldsTheRebuildsBackUntilTheScopeEnds_AndRebuildsOnce()
	{
		var catalog = new MutableCommandCatalog();

		using var surface = new CommandSurface(new CommandRunner(catalog));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		IDisposable scope = surface.BeginUpdate();

		for (int index = 0; index < 10; index++)
			_ = catalog.Register([TestSurfaceCatalogs.Action($"acme.go{index}", "Go").WithMenuPlacement($"Menu{index}")]);

		Assert.AreEqual(0, rebuilt);
		Assert.IsEmpty(surface.Menus);

		scope.Dispose();
		scope.Dispose();

		Assert.AreEqual(1, rebuilt);
		Assert.HasCount(10, surface.Menus);
	}

	[TestMethod]
	public void BeginUpdate_NestedScopes_RebuildWhenTheOutermostEnds()
	{
		var catalog = new MutableCommandCatalog();

		using var surface = new CommandSurface(new CommandRunner(catalog));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		IDisposable outer = surface.BeginUpdate();
		IDisposable inner = surface.BeginUpdate();

		_ = catalog.Register([TestSurfaceCatalogs.Action("acme.go", "Go").WithMenuPlacement("Acme")]);

		inner.Dispose();

		Assert.AreEqual(0, rebuilt);

		outer.Dispose();

		Assert.AreEqual(1, rebuilt);
	}

	[TestMethod]
	public void BeginUpdate_AScopeThatEndsWhileARebuildIsQueued_LeavesNothingPendingForTheNextScope()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var catalog = new MutableCommandCatalog();
		var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = dispatcher });

		using var surface = new CommandSurface(runner);
		using var held = new ManualResetEventSlim();

		_ = dispatcher.InvokeAsync(() => held.Wait(TimeSpan.FromSeconds(10)));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		// The first registration queues a rebuild, and the second is made inside a scope that ends before the queue ran.
		_ = catalog.Register([TestSurfaceCatalogs.Action("acme.one", "One").WithMenuPlacement("One")]);

		using (surface.BeginUpdate())
			_ = catalog.Register([TestSurfaceCatalogs.Action("acme.two", "Two").WithMenuPlacement("Two")]);

		held.Set();
		dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();

		Assert.AreEqual(1, rebuilt);
		Assert.HasCount(2, surface.Menus);

		surface.BeginUpdate().Dispose();
		dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();

		Assert.AreEqual(1, rebuilt, "A scope that saw no change rebuilds nothing.");
	}

	[TestMethod]
	public void BeginUpdate_ARebuildQueuedBeforeTheScopeOpened_RunsOnceAtTheEndOfTheScope()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var catalog = new MutableCommandCatalog();
		var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = dispatcher });

		using var surface = new CommandSurface(runner);
		using var held = new ManualResetEventSlim();

		_ = dispatcher.InvokeAsync(() => held.Wait(TimeSpan.FromSeconds(10)));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		_ = catalog.Register([TestSurfaceCatalogs.Action("acme.one", "One").WithMenuPlacement("One")]);

		IDisposable scope = surface.BeginUpdate();

		held.Set();
		dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();

		Assert.AreEqual(0, rebuilt, "The queued rebuild waits inside the scope.");
		Assert.IsEmpty(surface.Menus);

		scope.Dispose();
		dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();

		Assert.AreEqual(1, rebuilt);
		Assert.HasCount(1, surface.Menus);
	}

	[TestMethod]
	public void BeginUpdate_AScopeWithNoChange_RebuildsNothing()
	{
		var catalog = new MutableCommandCatalog();

		using var surface = new CommandSurface(new CommandRunner(catalog));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		surface.BeginUpdate().Dispose();

		Assert.AreEqual(0, rebuilt);
	}

	[TestMethod]
	public void Rebuilt_ASubscriberThatThrows_ReportsTheFaultAndLetsTheRegistrationReturnItsHandle()
	{
		var catalog = new MutableCommandCatalog();
		List<Exception> faults = [];

		using var surface = new CommandSurface(new CommandRunner(catalog), reportFault: faults.Add);

		surface.Rebuilt += (_, _) => throw new InvalidOperationException("The emitter failed.");

		IDisposable handle = catalog.Register([TestSurfaceCatalogs.Action("acme.go", "Go").WithMenuPlacement("Acme")]);

		Assert.AreEqual("The emitter failed.", Assert.ContainsSingle(faults).Message);

		handle.Dispose();

		Assert.HasCount(2, faults);
	}

	[TestMethod]
	public void Rebuild_ASubscriberOfRebuiltThatThrows_DoesNotReachTheCallerAndTheLaterSubscribersStillRun()
	{
		List<Exception> faults = [];
		InvalidOperationException failure = new("The emitter failed.");

		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])), reportFault: faults.Add);

		int later = 0;

		surface.Rebuilt += (_, _) => throw failure;
		surface.Rebuilt += (_, _) => later++;

		surface.Rebuild();

		Assert.AreEqual(1, later);
		Assert.AreSame(failure, Assert.ContainsSingle(faults));
	}

	[TestMethod]
	public void Rebuild_ASubscriberOfRebuiltThatThrowsAndNoReportFault_DropsTheFault()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));

		surface.Rebuilt += (_, _) => throw new InvalidOperationException("The emitter failed.");

		surface.Rebuild();

		Assert.IsNotEmpty(surface.Menus);
	}

	[TestMethod]
	public void Rebuild_AReporterThatThrows_DoesNotReachTheCaller()
	{
		using var surface = new CommandSurface(
			new CommandRunner(TestSurfaceCatalogs.Create([])),
			reportFault: _ => throw new InvalidOperationException("The reporter failed.")
		);

		surface.Rebuilt += (_, _) => throw new InvalidOperationException("The emitter failed.");

		surface.Rebuild();
	}

	[TestMethod]
	public void Changed_ASubscriberThatThrows_DoesNotReachTheRefreshAndTheLaterSubscribersStillRun()
	{
		string? reason = null;
		List<Exception> faults = [];

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));
		using var surface = new CommandSurface(runner, reportFault: faults.Add);

		var save = (SurfaceCommand)surface.Menus[0].Entries[^1];
		InvalidOperationException failure = new("The control failed.");
		int later = 0;

		save.Changed += (_, _) => throw failure;
		save.Changed += (_, _) => later++;

		reason = "Nothing to save.";
		runner.RaiseCommandStateChanged("file.save");

		Assert.IsFalse(save.IsEnabled, "The state changed before the event.");
		Assert.AreEqual(1, later);
		Assert.AreSame(failure, Assert.ContainsSingle(faults));

		reason = null;
		surface.Refresh();

		Assert.IsTrue(save.IsEnabled);
		Assert.AreEqual(2, later);
		Assert.HasCount(2, faults);
	}

	[TestMethod]
	public void Changed_ASubscriberOfAContextMenuCommandThatThrows_ReportsTheFaultOfTheSurface()
	{
		string? reason = null;
		List<Exception> faults = [];

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));
		using var surface = new CommandSurface(runner, reportFault: faults.Add);
		using SurfaceContextMenu menu = surface.CreateContextMenu([ContextMenuEntry.ForCommand("file.save")]);

		var save = (SurfaceCommand)menu.Entries[0];

		save.Changed += (_, _) => throw new InvalidOperationException("The control failed.");

		reason = "Nothing to save.";
		surface.Refresh();

		Assert.IsFalse(save.IsEnabled);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public void Dispose_AfterTheChangeWasQueued_DoesNotRebuild()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var catalog = new MutableCommandCatalog();
		var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = dispatcher });
		var surface = new CommandSurface(runner);

		using var held = new ManualResetEventSlim();

		// The dispatcher thread is busy, so the rebuild of the registration waits behind this callback.
		_ = dispatcher.InvokeAsync(() => held.Wait(TimeSpan.FromSeconds(10)));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		catalog.Register([TestSurfaceCatalogs.Action("acme.go", "Go").WithMenuPlacement("Acme")]);

		surface.Dispose();
		held.Set();

		// The queue runs in order, so this call returns after the rebuild of the registration was dropped.
		dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();

		Assert.AreEqual(0, rebuilt);
	}

	[TestMethod]
	public void Dispose_StopsFollowingTheRunnerAndTheCatalog()
	{
		var catalog = new FakeNotifyingCatalog([TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One")]);
		var surface = new CommandSurface(new CommandRunner(catalog));

		int rebuilt = 0;

		surface.Rebuilt += (_, _) => rebuilt++;

		surface.Dispose();
		surface.Dispose();

		catalog.Replace([]);

		Assert.AreEqual(0, rebuilt);
	}

	[TestMethod]
	public void Constructor_ANullRunner_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new CommandSurface(null!));

	[TestMethod]
	public void IsEnabled_OfACommandWhoseCheckThrows_CountsAsEnabledAndUnchecked()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs
				.Action("a", "A")
				.WithMenuPlacement("One")
				.WithAvailability(() => throw new InvalidOperationException("boom"))
				.WithChecked(() => throw new InvalidOperationException("boom")),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));
		var item = (SurfaceCommand)surface.Menus.Single().Entries.Single();

		Assert.IsTrue(item.IsEnabled);
		Assert.IsNull(item.UnavailableReason);
		Assert.IsFalse(item.IsChecked);
	}

	[TestMethod]
	public void Changed_IsNotRaisedWhenARefreshFindsNothingNew()
	{
		string? reason = null;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));
		using var surface = new CommandSurface(runner);
		var save = (SurfaceCommand)surface.Menus[0].Entries[^1];

		int changes = 0;

		save.Changed += (_, _) => changes++;

		surface.Refresh();

		Assert.AreEqual(0, changes);
	}
}
