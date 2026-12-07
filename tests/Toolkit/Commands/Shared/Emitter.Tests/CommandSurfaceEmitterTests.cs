#if AVALONIA
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Host = Nickelony.Testing.AvaloniaToolkitTestHost;
using Toolbar = Avalonia.Controls.StackPanel;

namespace Nickelony.Toolkit.Commands.Surface.Avalonia.Tests;

#else
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Host = Nickelony.Testing.WpfToolkitTestHost;
using Toolbar = System.Windows.Controls.ToolBar;

namespace Nickelony.Toolkit.Commands.Surface.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the controls the emitter writes from a surface: the menus, the separators, the submenus, the access keys,
/// the shortcut text, the check marks and the toolbars, and that they follow the surface when it refreshes or rebuilds.
/// </summary>
[STATestClass]
public sealed class CommandSurfaceEmitterTests
{
#if AVALONIA
	private static ToggleState? ToggleStateOrNull(MenuItem item) =>
		ControlAutomationPeer.CreatePeerForElement(item) is IToggleProvider toggle ? toggle.ToggleState : null;
#else
	private static ToggleState? ToggleStateOrNull(MenuItem item)
	{
		object? pattern = UIElementAutomationPeer.CreatePeerForElement(item).GetPattern(PatternInterface.Toggle);
		return pattern is System.Windows.Automation.Provider.IToggleProvider toggle ? toggle.ToggleState : null;
	}
#endif // AVALONIA

	private static ToggleState ToggleStateOf(MenuItem item) =>
		ToggleStateOrNull(item) ?? throw new InvalidOperationException("The item has no toggle state.");

	private static string ShortcutOf(MenuItem item)
	{
#if AVALONIA
		var header = (DockPanel)item.Header!;
		return header.Children.OfType<TextBlock>().Single(child => child is not AccessText).Text ?? string.Empty;
#else
		return item.InputGestureText;
#endif
	}

	private static string HeaderOf(MenuItem item)
	{
#if AVALONIA
		return item.Header is DockPanel header ? header.Children.OfType<AccessText>().Single().Text! : (string)item.Header!;
#else
		return (string)item.Header;
#endif
	}

	// A command that reports a change tells its control through the dispatcher, so the test lets the queued work run first.
	private static void Flush()
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#else
		Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
#endif // AVALONIA
	}

	private static bool IsActive(Control control)
	{
		Flush();

#if AVALONIA
		return control.IsEffectivelyEnabled;
#else
		return control.IsEnabled;
#endif
	}

	private static IEnumerable<object?> ChildrenOf(MenuItem item) => item.Items.Cast<object?>();

	private static IReadOnlyList<object> ControlsOf(Toolbar toolbar)
	{
#if AVALONIA
		return [.. toolbar.Children];
#else
		return [.. toolbar.Items.Cast<object>()];
#endif
	}

	[TestMethod]
	public void CreateMenu_WritesTheMenusTheSeparatorsTheSubmenusAndTheShortcutText()
	{
		var runner = new CommandRunner(TestSurfaceCatalogs.Create([]));

		using var surface = new CommandSurface(
			runner,
			new CommandSurfaceHooks { GetShortcutText = descriptor => descriptor.Id == "file.save" ? "Ctrl+S" : null }
		);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);

		var file = (MenuItem)menu.Items[0]!;
		var edit = (MenuItem)menu.Items[1]!;

		object?[] fileChildren = [.. ChildrenOf(file)];

		Assert.HasCount(2, menu.Items);
		Assert.AreEqual("File", HeaderOf(file));
		Assert.AreEqual("Edit", HeaderOf(edit));

		Assert.HasCount(4, fileChildren);
		Assert.AreEqual("_New", HeaderOf((MenuItem)fileChildren[0]!));
		Assert.AreEqual("Recent", HeaderOf((MenuItem)fileChildren[1]!));
		Assert.IsInstanceOfType<Separator>(fileChildren[2]);
		Assert.AreEqual("_Save", HeaderOf((MenuItem)fileChildren[3]!));
		Assert.AreEqual("Ctrl+S", ShortcutOf((MenuItem)fileChildren[3]!));
		Assert.AreEqual(string.Empty, ShortcutOf((MenuItem)fileChildren[0]!));
	}

	[TestMethod]
	public void CreateMenu_PutsTheItemsInThePlacementOrder_WithASeparatorBeforeASubmenuThatBeginsAGroup()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("edit.undo", "Undo").WithMenuPlacement("Edit"),
			TestSurfaceCatalogs.Action("file.save", "Save").WithMenuPlacement("File", order: 1),
			TestSurfaceCatalogs.Action("file.openRecent", "Reopen last").WithMenuPlacement("File/Recent", beginsGroup: true),
			TestSurfaceCatalogs.Action("file.new", "New").WithMenuPlacement("File", order: -1),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);

		// File holds the lowest order of the catalog, so it comes before Edit.
		var file = (MenuItem)menu.Items[0]!;

		object?[] fileChildren = [.. ChildrenOf(file)];

		Assert.AreEqual("File", HeaderOf(file));
		Assert.AreEqual("Edit", HeaderOf((MenuItem)menu.Items[1]!));

		Assert.HasCount(4, fileChildren);
		Assert.AreEqual("New", HeaderOf((MenuItem)fileChildren[0]!));
		Assert.IsInstanceOfType<Separator>(fileChildren[1]);
		Assert.AreEqual("Recent", HeaderOf((MenuItem)fileChildren[2]!));
		Assert.AreEqual("Save", HeaderOf((MenuItem)fileChildren[3]!));
		Assert.HasCount(1, ChildrenOf((MenuItem)fileChildren[2]!).ToArray(), "The separator stays out of the submenu.");
	}

	[TestMethod]
	public void CreateMenu_AnItemBindsToTheCommandOfTheSurface()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var item = (MenuItem)ChildrenOf((MenuItem)menu.Items[0]!).First()!;

		Assert.AreSame(((SurfaceCommand)surface.Menus[0].Entries[0]).Command, item.Command);
	}

	[TestMethod]
	public void CreateMenu_AnItemFollowsTheAvailabilityOfItsCommand()
	{
		string? reason = null;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));
		using var surface = new CommandSurface(runner);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var save = (MenuItem)ChildrenOf((MenuItem)menu.Items[0]!).Last()!;

		Assert.IsTrue(IsActive(save));

		reason = "Nothing to save.";
		runner.RaiseCommandStateChanged("file.save");

		Assert.IsFalse(IsActive(save));

		reason = null;
		runner.RaiseCommandStateChanged();

		Assert.IsTrue(IsActive(save));
	}

	[TestMethod]
	public void CreateMenu_ACheckedItemShowsTheStateOfItsCommand()
	{
		bool wrapped = false;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], wordWrap: () => wrapped));
		using var surface = new CommandSurface(runner);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var wrap = (MenuItem)ChildrenOf((MenuItem)menu.Items[1]!).Last()!;

		Assert.IsFalse(wrap.IsChecked);

		wrapped = true;
		runner.RaiseCommandStateChanged("view.wordWrap");

		Assert.IsTrue(wrap.IsChecked);
	}

	[TestMethod]
	public void CreateMenu_ACheckedItemExposesItsToggleStateToAutomation()
	{
		bool wrapped = false;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], wordWrap: () => wrapped));
		using var surface = new CommandSurface(runner);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);

		var wrap = (MenuItem)ChildrenOf((MenuItem)menu.Items[1]!).Last()!;
		var save = (MenuItem)ChildrenOf((MenuItem)menu.Items[0]!).Last()!;

		Assert.AreEqual(ToggleState.Off, ToggleStateOf(wrap));

		wrapped = true;
		runner.RaiseCommandStateChanged("view.wordWrap");

		Assert.AreEqual(ToggleState.On, ToggleStateOf(wrap));
#if !AVALONIA
		// An Avalonia menu item reports a toggle state of its own kind for any item, and a WPF item does only while it is checkable.
		Assert.IsNull(ToggleStateOrNull(save), "An item that no command checks has no toggle state.");
#endif // !AVALONIA
	}

	[TestMethod]
	public void CreateMenu_AShortcutFollowsARefresh()
	{
		string shortcut = "Ctrl+S";

		using var surface = new CommandSurface(
			new CommandRunner(TestSurfaceCatalogs.Create([])),
			new CommandSurfaceHooks { GetShortcutText = descriptor => descriptor.Id == "file.save" ? shortcut : null }
		);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var save = (MenuItem)ChildrenOf((MenuItem)menu.Items[0]!).Last()!;

		shortcut = "Ctrl+Alt+S";
		surface.Refresh();

		Assert.AreEqual("Ctrl+Alt+S", ShortcutOf(save));
	}

	[TestMethod]
	public void CreateMenu_AnIconComesFromTheFactory()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface, createIcon: key => $"icon:{key}");
		var item = (MenuItem)ChildrenOf((MenuItem)menu.Items[0]!).First()!;

		Assert.AreEqual("icon:new", item.Icon);
	}

	[TestMethod]
	public void CreateMenu_WritesTheMenusAgainWhenTheSurfaceIsRebuilt()
	{
		var catalog = new FakeNotifyingCatalog([TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One")]);
		using var surface = new CommandSurface(new CommandRunner(catalog));

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);

		Assert.HasCount(1, menu.Items);

		catalog.Replace([
			TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One"),
			TestSurfaceCatalogs.Action("b", "B").WithMenuPlacement("Two"),
		]);

		Assert.HasCount(2, menu.Items);
		Assert.AreEqual("Two", HeaderOf((MenuItem)menu.Items[1]!));
	}

	[TestMethod]
	public void CreateMenu_OnceItsWindowIsGone_StopsFollowingTheSurface_AndCatchesUpWhenItIsShownAgain()
	{
		var catalog = new FakeNotifyingCatalog([TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One")]);
		using var surface = new CommandSurface(new CommandRunner(catalog));

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);

		using var window = Host.ShowInHostWindow(menu);

		catalog.Replace([
			TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One"),
			TestSurfaceCatalogs.Action("b", "B").WithMenuPlacement("Two"),
		]);

		Assert.HasCount(2, menu.Items, "A menu on display follows the surface.");

		window.Content = null;
		Flush();

		catalog.Replace([TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One")]);

		Assert.HasCount(2, menu.Items, "A menu that left its window is no longer written, so the surface does not keep it alive.");

		window.Content = menu;
		Flush();

		Assert.HasCount(1, menu.Items, "A menu that is shown again catches up with the surface.");

		catalog.Replace([
			TestSurfaceCatalogs.Action("c", "C").WithMenuPlacement("Three"),
			TestSurfaceCatalogs.Action("d", "D").WithMenuPlacement("Four"),
		]);

		Assert.HasCount(2, menu.Items);
		Assert.AreEqual("Three", HeaderOf((MenuItem)menu.Items[0]!));
	}

	[TestMethod]
	public void CreateToolbar_OnceItsWindowIsGone_StopsFollowingTheSurface_AndCatchesUpWhenItIsShownAgain()
	{
		var catalog = new FakeNotifyingCatalog([TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main")]);
		using var surface = new CommandSurface(new CommandRunner(catalog));

		Toolbar toolbar = CommandSurfaceEmitter.CreateToolbar(surface, "Main");

		using var window = Host.ShowInHostWindow(toolbar);

		catalog.Replace([
			TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main"),
			TestSurfaceCatalogs.Action("b", "B").WithToolbarPlacement("Main"),
		]);

		Assert.HasCount(2, ControlsOf(toolbar));

		window.Content = null;
		Flush();

		catalog.Replace([TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main")]);

		Assert.HasCount(2, ControlsOf(toolbar), "A toolbar that left its window is no longer written.");

		window.Content = toolbar;
		Flush();

		Assert.HasCount(1, ControlsOf(toolbar), "A toolbar that is shown again catches up with the surface.");
	}

	[TestMethod]
	public void CreateMenu_OnceItsWindowIsGone_NoLongerFollowsTheCommandsOfTheSurface()
	{
		bool wrapped = false;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], wordWrap: () => wrapped));
		using var surface = new CommandSurface(runner);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var wrap = (MenuItem)ChildrenOf((MenuItem)menu.Items[1]!).Last()!;

		using var window = Host.ShowInHostWindow(menu);

		window.Content = null;
		Flush();

		wrapped = true;
		runner.RaiseCommandStateChanged("view.wordWrap");

		Assert.IsFalse(wrap.IsChecked, "An item of a menu that left its window ignores the commands, so the commands do not keep it alive.");

		window.Content = menu;
		Flush();

		var current = (MenuItem)ChildrenOf((MenuItem)menu.Items[1]!).Last()!;

		Assert.IsTrue(current.IsChecked, "A menu that is shown again writes the state of the commands.");
	}

	[TestMethod]
	public void CreateToolbar_WritesTheButtonsAndTheSeparatorOfTheNamedToolbar()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));

		Toolbar toolbar = CommandSurfaceEmitter.CreateToolbar(surface, "Main", createIcon: key => $"icon:{key}");
		IReadOnlyList<object> controls = ControlsOf(toolbar);

		Assert.HasCount(4, controls);
		Assert.AreEqual("icon:new", ((Button)controls[0]).Content);
		Assert.AreEqual("Save", ((Button)controls[1]).Content);
		Assert.IsNotInstanceOfType<Button>(controls[2]);
		Assert.AreEqual("Undo", ((Button)controls[3]).Content);
		Assert.AreSame(((SurfaceCommand)surface.Toolbars[0].Entries[0]).Command, ((Button)controls[0]).Command);
	}

	[TestMethod]
	public void CreateToolbar_AButtonCarriesTheNameTheAcceleratorAndTheReasonForAutomation_AndFollowsTheCommand()
	{
		string? reason = null;
		string shortcut = "Ctrl+S";

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));

		using var surface = new CommandSurface(
			runner,
			new CommandSurfaceHooks { GetShortcutText = descriptor => descriptor.Id == "file.save" ? shortcut : null }
		);

		// The icon replaces the title as the content, so the automation name is all an icon-only button has.
		IReadOnlyList<object> controls = ControlsOf(CommandSurfaceEmitter.CreateToolbar(surface, "Main", createIcon: key => $"icon:{key}"));

		var icon = (Button)controls[0];
		var save = (Button)controls[1];

		Assert.AreEqual("icon:new", icon.Content);
		Assert.AreEqual("New", AutomationProperties.GetName(icon));
		Assert.AreEqual("Save", AutomationProperties.GetName(save));
		Assert.AreEqual("Ctrl+S", AutomationProperties.GetAcceleratorKey(save));
		Assert.IsTrue(string.IsNullOrEmpty(AutomationProperties.GetAcceleratorKey(icon)));
		Assert.IsTrue(string.IsNullOrEmpty(AutomationProperties.GetHelpText(save)));

		reason = "Nothing to save.";
		shortcut = "Ctrl+Alt+S";
		runner.RaiseCommandStateChanged("file.save");
		surface.Refresh();

		Assert.AreEqual("Nothing to save.", AutomationProperties.GetHelpText(save));
		Assert.AreEqual("Ctrl+Alt+S", AutomationProperties.GetAcceleratorKey(save));

		reason = null;
		runner.RaiseCommandStateChanged("file.save");

		Assert.IsTrue(string.IsNullOrEmpty(AutomationProperties.GetHelpText(save)));
	}

	[TestMethod]
	public void CreateToolbar_AToggleButtonCarriesTheNameAndTheAcceleratorForAutomation()
	{
		var catalog = new CommandCatalog([
			TestSurfaceCatalogs.Action("view.wordWrap", "Word wrap").WithChecked(() => false).WithToolbarPlacement("Main"),
		]);

		using var surface = new CommandSurface(
			new CommandRunner(catalog),
			new CommandSurfaceHooks { GetShortcutText = _ => "Alt+Z" }
		);

		var toggle = (ToggleButton)ControlsOf(CommandSurfaceEmitter.CreateToolbar(surface, "Main"))[0];

		Assert.AreEqual("Word wrap", AutomationProperties.GetName(toggle));
		Assert.AreEqual("Alt+Z", AutomationProperties.GetAcceleratorKey(toggle));
	}

	[TestMethod]
	public void CreateMenu_AnItemCarriesTheNameTheAcceleratorAndTheReasonForAutomation()
	{
		string? reason = null;

		var runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability: () => reason));

		using var surface = new CommandSurface(
			runner,
			new CommandSurfaceHooks { GetShortcutText = descriptor => descriptor.Id == "file.save" ? "Ctrl+S" : null }
		);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var save = (MenuItem)ChildrenOf((MenuItem)menu.Items[0]!).Last()!;

		Assert.AreEqual("Save", AutomationProperties.GetName(save));
		Assert.AreEqual("Ctrl+S", AutomationProperties.GetAcceleratorKey(save));
		Assert.IsTrue(string.IsNullOrEmpty(AutomationProperties.GetHelpText(save)));

		reason = "Nothing to save.";
		runner.RaiseCommandStateChanged("file.save");

		Assert.AreEqual("Nothing to save.", AutomationProperties.GetHelpText(save));
	}

	[TestMethod]
	public void CreateToolbar_HandsTheFactoryOfTheContentTheCommandAndItsPlacement_ToKeyALabelByTheCommand()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("file.save", "Save").WithToolbarPlacement("Main").WithIcon("disk"),
			TestSurfaceCatalogs.Action("edit.undo", "Undo").WithToolbarPlacement("Main", order: 2).WithIcon("disk"),
			TestSurfaceCatalogs.Action("edit.redo", "Redo").WithToolbarPlacement("Other"),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));
		List<string> seen = [];

		Toolbar toolbar = CommandSurfaceEmitter.CreateToolbar(
			surface,
			"Main",
			createIcon: key => $"icon:{key}",
			createContent: command =>
			{
				seen.Add($"{command.CommandId}@{command.Placement?.Container}#{command.Placement?.Order}");

				return command.CommandId == "edit.undo" ? "Undo label" : null;
			}
		);

		IReadOnlyList<object> controls = ControlsOf(toolbar);

		// Two commands share the icon key, so the icon alone cannot tell their labels apart, and the command can.
		Assert.AreSequenceEqual(["file.save@Main#0", "edit.undo@Main#2"], seen);
		Assert.AreEqual("icon:disk", ((Button)controls[0]).Content, "A command the factory leaves alone keeps its icon.");
		Assert.AreEqual("Undo label", ((Button)controls[1]).Content);
	}

	[TestMethod]
	public void CreateToolbar_ACommandWithNeitherContentNorIcon_ShowsItsTitle_AlsoWhenTheFactoryReturnsNull()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));

		IReadOnlyList<object> controls = ControlsOf(CommandSurfaceEmitter.CreateToolbar(surface, "Main", createContent: _ => null));

		Assert.AreEqual("New", ((Button)controls[0]).Content);
		Assert.AreEqual("Save", ((Button)controls[1]).Content);
	}

	[TestMethod]
	public void CreateToolbar_PutsTheButtonsInThePlacementOrder_WhileTheMenuKeepsTheCatalogOrder()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("file.save", "Save").WithMenuPlacement("File").WithToolbarPlacement("Main"),
			TestSurfaceCatalogs.Action("nav.back", "Back").WithMenuPlacement("File").WithToolbarPlacement("Main", order: -1),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));

		IReadOnlyList<object> buttons = ControlsOf(CommandSurfaceEmitter.CreateToolbar(surface, "Main"));

		Assert.AreEqual("Back", ((Button)buttons[0]).Content);
		Assert.AreEqual("Save", ((Button)buttons[1]).Content);

		// The menu keeps the catalog order.
		Assert.AreEqual("Save", ((SurfaceCommand)surface.Menus.Single().Entries[0]).Title);
	}

	[TestMethod]
	public void CreateToolbar_ANameThatNoCommandUses_IsEmpty()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));
		Assert.IsEmpty(ControlsOf(CommandSurfaceEmitter.CreateToolbar(surface, "Missing")));
	}

	[TestMethod]
	public void TheEmitter_RejectsNullArguments()
	{
		using var surface = new CommandSurface(new CommandRunner(TestSurfaceCatalogs.Create([])));

		Assert.ThrowsExactly<ArgumentNullException>(() => CommandSurfaceEmitter.CreateMenu(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandSurfaceEmitter.CreateToolbar(null!, "Main"));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandSurfaceEmitter.CreateToolbar(surface, null!));
	}
}
