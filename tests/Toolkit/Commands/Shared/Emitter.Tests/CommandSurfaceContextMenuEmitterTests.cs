#if AVALONIACOMMANDS
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Host = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.Commands.Surface.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Threading;
using Host = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.Commands.Surface.Wpf.Tests;

#endif // AVALONIACOMMANDS

/// <summary>Verifies the context menus the emitter writes: they fill as they open, follow the commands while open, and open from the menu key.</summary>
[STATestClass]
public sealed class CommandSurfaceContextMenuEmitterTests
{
	private static string HeaderOf(MenuItem item)
	{
#if AVALONIACOMMANDS
		return item.Header is DockPanel header ? header.Children.OfType<AccessText>().Single().Text! : (string)item.Header!;
#else
		return (string)item.Header;
#endif
	}

	private static string ShortcutOf(MenuItem item)
	{
#if AVALONIACOMMANDS
		var header = (DockPanel)item.Header!;
		return header.Children.OfType<TextBlock>().Single(child => child is not AccessText).Text ?? string.Empty;
#else
		return item.InputGestureText;
#endif // AVALONIACOMMANDS
	}

	private static void Flush()
	{
#if AVALONIACOMMANDS
		Dispatcher.UIThread.RunJobs();
#else
		Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ContextIdle);
#endif // AVALONIACOMMANDS
	}

	// The control that owns the menu takes the keys, as the editor of a window does.
	private static Button CreateOwner(ContextMenu menu)
	{
		var owner = new Button { Content = "Owner", ContextMenu = menu, Focusable = true };
		return owner;
	}

	private static void Open(ContextMenu menu, Button owner)
	{
#if AVALONIACOMMANDS
		owner.RaiseEvent(new ContextRequestedEventArgs());
#else
		menu.PlacementTarget = owner;
		menu.IsOpen = true;
#endif // AVALONIACOMMANDS
		Flush();
	}

	private static void Close(ContextMenu menu)
	{
#if AVALONIACOMMANDS
		menu.Close();
#else
		menu.IsOpen = false;
#endif // AVALONIACOMMANDS
		Flush();
	}

	private static IReadOnlyList<object?> ItemsOf(ContextMenu menu) => [.. menu.Items.Cast<object?>()];

	private static CommandSurface CreateSurface(out CommandRunner runner, Func<string?>? saveAvailability = null)
	{
		runner = new CommandRunner(TestSurfaceCatalogs.Create([], saveAvailability));
		return new CommandSurface(runner);
	}

	[TestMethod]
	public void CreateContextMenu_IsEmptyUntilItOpens_AndThenListsTheEntriesWithShortcutsAndSeparators()
	{
		using var surface = new CommandSurface(
			new CommandRunner(TestSurfaceCatalogs.Create([])),
			new CommandSurfaceHooks { GetShortcutText = descriptor => descriptor.Id == "file.save" ? "Ctrl+S" : null }
		);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["file.new", ContextMenuEntry.Separator, "file.save"]);
		Button owner = CreateOwner(menu);

		Assert.IsEmpty(ItemsOf(menu), "The menu is written when it is about to open.");

		using var window = Host.ShowInHostWindow(owner);
		Open(menu, owner);

		IReadOnlyList<object?> items = ItemsOf(menu);

		Assert.HasCount(3, items);
		Assert.AreEqual("_New", HeaderOf((MenuItem)items[0]!));
		Assert.IsInstanceOfType<Separator>(items[1]);
		Assert.AreEqual("_Save", HeaderOf((MenuItem)items[2]!));
		Assert.AreEqual("Ctrl+S", ShortcutOf((MenuItem)items[2]!));

		Close(menu);
	}

	[TestMethod]
	public void CreateContextMenu_AsksTheHostForTheEntriesEachTimeItOpens()
	{
		using CommandSurface surface = CreateSurface(out _);

		bool withSave = false;
		int asked = 0;

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(
			surface,

			() =>
			{
				asked++;
				return withSave ? ["file.new", "file.save"] : ["file.new"];
			}
		);

		Button owner = CreateOwner(menu);

		using var window = Host.ShowInHostWindow(owner);

		Open(menu, owner);
		Assert.HasCount(1, ItemsOf(menu));
		Close(menu);

		withSave = true;

		Open(menu, owner);
		Assert.HasCount(2, ItemsOf(menu));
		Close(menu);

		Assert.AreEqual(2, asked);
	}

	[TestMethod]
	public void CreateContextMenu_AnItemFollowsTheAvailabilityOfItsCommandWhileTheMenuIsOpen()
	{
		string? reason = null;

		using CommandSurface surface = CreateSurface(out CommandRunner runner, saveAvailability: () => reason);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["file.save"]);
		Button owner = CreateOwner(menu);

		using var window = Host.ShowInHostWindow(owner);
		Open(menu, owner);

		var save = (MenuItem)ItemsOf(menu)[0]!;

		Flush();
		Assert.IsTrue(IsEnabled(save));

		reason = "Nothing to save.";
		runner.NotifyStateChanged("file.save");
		Flush();

		Assert.IsFalse(IsEnabled(save));

		Close(menu);
	}

	[TestMethod]
	public void CreateContextMenu_OnceItIsClosed_TheSurfaceNoLongerFollowsItsItems()
	{
		string? reason = null;

		using CommandSurface surface = CreateSurface(out CommandRunner runner, saveAvailability: () => reason);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["file.save"]);
		Button owner = CreateOwner(menu);

		using var window = Host.ShowInHostWindow(owner);
		Open(menu, owner);

		var save = (MenuItem)ItemsOf(menu)[0]!;

		Close(menu);

		Assert.IsFalse(menu.IsOpen);

		reason = "Nothing to save.";
		runner.NotifyStateChanged("file.save");
		Flush();

		Assert.IsTrue(IsEnabled(save), "A closed menu is written again when it opens, and not before.");
	}

	[TestMethod]
	public void CreateContextMenu_AnEmptyListDoesNotOpen()
	{
		using CommandSurface surface = CreateSurface(out _);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(surface, () => []);
		Button owner = CreateOwner(menu);

		using var window = Host.ShowInHostWindow(owner);
		Open(menu, owner);
		Flush();

		Assert.IsFalse(menu.IsOpen);
	}

	[TestMethod]
	public void CreateContextMenu_ASubmenuEntry_WritesASubmenuItem()
	{
		using CommandSurface surface = CreateSurface(out _);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(
			surface,
			() => ["file.new", ContextMenuEntry.ForSubmenu("More", ["file.save"], accessKey: 'M')]
		);

		Button owner = CreateOwner(menu);

		using var window = Host.ShowInHostWindow(owner);
		Open(menu, owner);

		var more = (MenuItem)ItemsOf(menu)[1]!;

		Assert.AreEqual("_More", HeaderOf(more));
		Assert.HasCount(1, more.Items);

		Close(menu);
	}

	[TestMethod]
	public void CreateContextMenu_AnIconKey_GoesThroughTheIconFactory()
	{
		using CommandSurface surface = CreateSurface(out _);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["file.new"], createIcon: key => $"icon:{key}");
		Button owner = CreateOwner(menu);

		using var window = Host.ShowInHostWindow(owner);
		Open(menu, owner);

		Assert.AreEqual("icon:new", ((MenuItem)ItemsOf(menu)[0]!).Icon);

		Close(menu);
	}

	[TestMethod]
	public void CreateContextMenu_RejectsNullArguments()
	{
		using CommandSurface surface = CreateSurface(out _);

		Assert.ThrowsExactly<ArgumentNullException>(() => CommandSurfaceEmitter.CreateContextMenu(null!, () => []));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandSurfaceEmitter.CreateContextMenu(surface, null!));
	}

	private static bool IsEnabled(MenuItem item)
	{
#if AVALONIACOMMANDS
		return item.IsEffectivelyEnabled;
#else
		return item.IsEnabled;
#endif // AVALONIACOMMANDS
	}

#if AVALONIACOMMANDS
	[TestMethod]
	public void CreateContextMenu_TheMenuKey_OpensTheMenuOfTheFocusedControl()
	{
		const Key key = Key.Apps;
		const RawInputModifiers modifiers = RawInputModifiers.None;
		const PhysicalKey physicalKey = PhysicalKey.ContextMenu;

		using CommandSurface surface = CreateSurface(out _);

		ContextMenu menu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["file.new", "file.save"]);
		Button owner = CreateOwner(menu);

		using var window = Host.ShowInHostWindow(owner);

		owner.Focus();
		Flush();

		window.KeyPress(key, modifiers, physicalKey, keySymbol: null);
		window.KeyRelease(key, modifiers, physicalKey, keySymbol: null);
		Flush();

		Assert.IsTrue(menu.IsOpen);
		Assert.HasCount(2, ItemsOf(menu));

		Close(menu);
	}
#endif // AVALONIACOMMANDS
}
