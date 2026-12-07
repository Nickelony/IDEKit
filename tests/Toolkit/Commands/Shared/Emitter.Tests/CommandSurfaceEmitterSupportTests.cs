#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Host = Nickelony.Testing.AvaloniaToolkitTestHost;
using Toolbar = Avalonia.Controls.StackPanel;

namespace Nickelony.Toolkit.Commands.Surface.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Host = Nickelony.Testing.WpfToolkitTestHost;
using Toolbar = System.Windows.Controls.ToolBar;

namespace Nickelony.Toolkit.Commands.Surface.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the emitter hides a command that its context does not support, with the separators and the menus that it
/// leaves with nothing, shows a dimmed command, and follows a change of support with no rebuild.
/// </summary>
[STATestClass]
public sealed class CommandSurfaceEmitterSupportTests
{
	private static bool IsShown(object? control)
	{
#if AVALONIA
		return control is not Control element || element.IsVisible;
#else
		return control is not UIElement element || element.Visibility == Visibility.Visible;
#endif
	}

	// Every entry gets a control, so what the user sees is the controls that show: a title for an item, a dash for a separator.
	private static string[] Shown(IEnumerable<object?> controls)
	{
		return
		[
			.. controls
				.Where(IsShown)
				.Select(control =>
					control switch
					{
						MenuItem item => TitleOf(item),
						Button button => (string)button.Content!,
						_ => "-",
					}
				),
		];
	}

	private static string TitleOf(MenuItem item)
	{
#if AVALONIA
		string text = item.Header is Panel header ? header.Children.OfType<AccessText>().Single().Text! : (string)item.Header!;
		return text.Replace("_", string.Empty, StringComparison.Ordinal);
#else
		return ((string)item.Header).Replace("_", string.Empty, StringComparison.Ordinal);
#endif
	}

	private static IEnumerable<object?> ItemsOf(MenuItem item) => item.Items.Cast<object?>();

	private static void Flush()
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#else
		Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
#endif // AVALONIA
	}

	private static bool IsDimmed(MenuItem item)
	{
		Flush();

#if AVALONIA
		return !item.IsEffectivelyEnabled;
#else
		return !item.IsEnabled;
#endif
	}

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
	public void CreateMenu_AnUnsupportedCommandIsHidden_AndADimmedOneStaysShown()
	{
		using CommandSurface surface = CreateSurface(
			out _,
			Item("edit.cut", "Edit"),
			Item("edit.expand", "Edit", () => false),
			TestSurfaceCatalogs.Action("edit.paste", "edit.paste").WithMenuPlacement("Edit").WithAvailability(() => "Nothing to paste.")
		);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var edit = (MenuItem)menu.Items[0]!;

		Assert.AreSequenceEqual(["edit.cut", "edit.paste"], Shown(ItemsOf(edit)));
		Assert.IsTrue(IsDimmed((MenuItem)ItemsOf(edit).Last()!), "The command that is only unavailable for now is shown dimmed.");
	}

	[TestMethod]
	public void CreateMenu_TheSeparatorsOfHiddenCommands_CollapseAndNeverDangleOrDouble()
	{
		using CommandSurface surface = CreateSurface(
			out _,
			Item("a", "Edit", () => false),
			Item("b", "Edit", beginsGroup: true),
			Item("c", "Edit", () => false, beginsGroup: true),
			Item("d", "Edit", () => false),
			Item("e", "Edit", beginsGroup: true),
			Item("f", "Edit", () => false, beginsGroup: true)
		);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);

		Assert.AreSequenceEqual(["b", "-", "e"], Shown(ItemsOf((MenuItem)menu.Items[0]!)));
	}

	[TestMethod]
	public void CreateMenu_AMenuAndASubmenuWithNothingToShow_AreHidden()
	{
		using CommandSurface surface = CreateSurface(
			out _,
			Item("file.new", "File"),
			Item("file.recent", "File/Recent", () => false),
			Item("sel.expand", "Selection", () => false)
		);

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);

		Assert.AreSequenceEqual(["File"], Shown(menu.Items.Cast<object?>()));
		Assert.AreSequenceEqual(["file.new"], Shown(ItemsOf((MenuItem)menu.Items[0]!)));
	}

	[TestMethod]
	public void CreateMenu_AChangeOfSupport_ShowsAndHidesTheItemWithNoRebuild()
	{
		bool supported = false;
		int rebuilt = 0;

		using CommandSurface surface = CreateSurface(
			out CommandRunner runner,
			Item("edit.cut", "Edit"),
			Item("sel.expand", "Selection", () => supported),
			Item("sel.shrink", "Selection", () => supported, beginsGroup: true)
		);

		surface.Rebuilt += (_, _) => rebuilt++;

		Menu menu = CommandSurfaceEmitter.CreateMenu(surface);
		var selection = (MenuItem)menu.Items[1]!;
		object? expand = ItemsOf(selection).First();

		Assert.AreSequenceEqual(["Edit"], Shown(menu.Items.Cast<object?>()));

		supported = true;
		runner.RaiseCommandStateChanged();

		Assert.AreSequenceEqual(["Edit", "Selection"], Shown(menu.Items.Cast<object?>()));
		Assert.AreSequenceEqual(["sel.expand", "-", "sel.shrink"], Shown(ItemsOf(selection)));
		Assert.AreSame(expand, ItemsOf(selection).First(), "The controls are the same ones, so an open menu keeps its items.");

		supported = false;
		runner.RaiseCommandStateChanged();

		Assert.AreSequenceEqual(["Edit"], Shown(menu.Items.Cast<object?>()));
		Assert.AreEqual(0, rebuilt);
	}

	[TestMethod]
	public void CreateToolbar_AnUnsupportedButtonIsHiddenWithItsSeparator_AndShowsAgain()
	{
		bool supported = false;

		var runner = new CommandRunner(
			new CommandCatalog([
				TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main"),
				TestSurfaceCatalogs.Action("b", "B").WithToolbarPlacement("Main", beginsGroup: true).WithSupport(() => supported),
			])
		);

		using var surface = new CommandSurface(runner);

		Toolbar toolbar = CommandSurfaceEmitter.CreateToolbar(surface, "Main");

#if AVALONIA
		object[] controls() => [.. toolbar.Children];
#else
		object[] controls() => [.. toolbar.Items.Cast<object>()];
#endif

		Assert.AreSequenceEqual(["A"], Shown(controls()));

		supported = true;
		runner.RaiseCommandStateChanged("b");

		Assert.AreSequenceEqual(["A", "-", "B"], Shown(controls()));
	}

	[TestMethod]
	public void CreateToolbar_ABandWhoseButtonsAreAllUnsupported_IsHiddenAndShowsAgain()
	{
		bool supported = false;

		var runner = new CommandRunner(
			new CommandCatalog([
				TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main").WithSupport(() => supported),
				TestSurfaceCatalogs.Action("b", "B").WithToolbarPlacement("Main", beginsGroup: true).WithSupport(() => supported),
			])
		);

		using var surface = new CommandSurface(runner);

		Toolbar toolbar = CommandSurfaceEmitter.CreateToolbar(surface, "Main");

		Assert.IsFalse(IsShown(toolbar));

		supported = true;
		runner.RaiseCommandStateChanged();

		Assert.IsTrue(IsShown(toolbar));

		supported = false;
		runner.RaiseCommandStateChanged();

		Assert.IsFalse(IsShown(toolbar));
	}

	[TestMethod]
	public void CreateToolbar_ABandTheHostHid_StaysHiddenThroughARebuild_AndOneTheEmitterHidComesBack()
	{
		bool supported = true;

		var runner = new CommandRunner(
			new CommandCatalog([TestSurfaceCatalogs.Action("a", "A").WithToolbarPlacement("Main").WithSupport(() => supported)])
		);

		using var surface = new CommandSurface(runner);

		Toolbar toolbar = CommandSurfaceEmitter.CreateToolbar(surface, "Main");

		// The host collapses the toolbar itself, and the catalog then changes.
#if AVALONIA
		toolbar.IsVisible = false;
#else
		toolbar.Visibility = Visibility.Collapsed;
#endif

		surface.Rebuild();
		Flush();

		Assert.IsFalse(IsShown(toolbar), "The host hid it, and a rebuild does not show it again.");

		// The band that the emitter hid itself shows again once a command is supported.
#if AVALONIA
		toolbar.IsVisible = true;
#else
		toolbar.Visibility = Visibility.Visible;
#endif

		supported = false;
		runner.RaiseCommandStateChanged();
		Assert.IsFalse(IsShown(toolbar));

		surface.Rebuild();
		Assert.IsFalse(IsShown(toolbar));

		supported = true;
		runner.RaiseCommandStateChanged();
		Assert.IsTrue(IsShown(toolbar), "The emitter undoes the hide that it made.");
	}

	[TestMethod]
	public void CreateContextMenu_AnOpenMenuFollowsAChangeOfSupport()
	{
		bool supported = false;

		using CommandSurface surface = CreateSurface(
			out CommandRunner runner,
			Item("edit.cut", "Edit"),
			Item("sel.expand", "Selection", () => supported)
		);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["edit.cut", ContextMenuEntry.Separator, "sel.expand"]);

		var owner = new Button { Content = "Owner", ContextMenu = menu, Focusable = true };

		using var window = Host.ShowInHostWindow(owner);

#if AVALONIA
		owner.RaiseEvent(new ContextRequestedEventArgs());
#else
		menu.PlacementTarget = owner;
		menu.IsOpen = true;
#endif // AVALONIA
		Flush();

		Assert.AreSequenceEqual(["edit.cut"], Shown(menu.Items.Cast<object?>()));

		supported = true;
		runner.RaiseCommandStateChanged("sel.expand");

		Assert.AreSequenceEqual(["edit.cut", "-", "sel.expand"], Shown(menu.Items.Cast<object?>()));

		supported = false;
		runner.RaiseCommandStateChanged("sel.expand");

		Assert.AreSequenceEqual(["edit.cut"], Shown(menu.Items.Cast<object?>()));

#if AVALONIA
		menu.Close();
#else
		menu.IsOpen = false;
#endif // AVALONIA
		Flush();
	}

	[TestMethod]
	public void CreateContextMenu_AnUnsupportedCommandIsHidden_AndAListOfOnlyThoseDoesNotOpen()
	{
		using CommandSurface surface = CreateSurface(out _, Item("edit.cut", "Edit"), Item("sel.expand", "Selection", () => false));

		ContextMenu mixed = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["edit.cut", ContextMenuEntry.Separator, "sel.expand"]);
		ContextMenu onlyUnsupported = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["sel.expand"]);

		var owner = new Button { Content = "Owner", ContextMenu = mixed, Focusable = true };
		var other = new Button { Content = "Other", ContextMenu = onlyUnsupported, Focusable = true };

		using var window = Host.ShowInHostWindow(owner);

#if AVALONIA
		owner.RaiseEvent(new ContextRequestedEventArgs());
#else
		mixed.PlacementTarget = owner;
		mixed.IsOpen = true;
#endif // AVALONIA
		Flush();

		Assert.AreSequenceEqual(["edit.cut"], Shown(mixed.Items.Cast<object?>()));

#if AVALONIA
		mixed.Close();
#else
		mixed.IsOpen = false;
#endif // AVALONIA
		Flush();

		using var otherWindow = Host.ShowInHostWindow(other);

#if AVALONIA
		other.RaiseEvent(new ContextRequestedEventArgs());
#else
		onlyUnsupported.PlacementTarget = other;
		onlyUnsupported.IsOpen = true;
#endif // AVALONIA
		Flush();

		Assert.IsFalse(onlyUnsupported.IsOpen);
	}
}
