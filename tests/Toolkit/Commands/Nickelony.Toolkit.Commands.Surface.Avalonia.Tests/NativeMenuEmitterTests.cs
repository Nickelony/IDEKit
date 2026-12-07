using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;

namespace Nickelony.Toolkit.Commands.Surface.Avalonia.Tests;

/// <summary>
/// Verifies the native menu the emitter writes, which the macOS menu bar shows: the model and the emitter are driven
/// with no platform, because a <see cref="NativeMenu"/> is a plain object until the platform exports it.
/// </summary>
[AvaloniaTestClass]
public sealed class NativeMenuEmitterTests
{
	// The platform raises the event through an interface that Avalonia keeps to itself, so the test calls it the way the exporter does.
	private static void RaiseNeedsUpdate(NativeMenu menu)
	{
		MethodInfo raise = typeof(INativeMenuExporterEventsImplBridge).GetMethod(
			"RaiseNeedsUpdate",
			BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
		)!;

		raise.Invoke(menu, null);
	}

	private static IReadOnlyList<NativeMenuItemBase> ItemsOf(NativeMenu menu) => [.. menu.Items];

	private static NativeMenuItem Item(NativeMenu menu, int index) => (NativeMenuItem)menu.Items[index];

	private static CommandSurface CreateSurface(
		out CommandRunner runner,
		List<string>? runs = null,
		Func<string?>? saveAvailability = null,
		Func<bool>? wordWrap = null
	)
	{
		runner = new CommandRunner(TestSurfaceCatalogs.Create(runs ?? [], saveAvailability, wordWrap));
		return new CommandSurface(runner);
	}

	[TestMethod]
	public void Attach_WritesTheMenusTheSubmenusTheSeparatorsAndThePlainTitles()
	{
		using CommandSurface surface = CreateSurface(out _);
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		Assert.AreSequenceEqual(["File", "Edit"], ItemsOf(menu).Cast<NativeMenuItem>().Select(item => item.Header));

		NativeMenu file = Item(menu, 0).Menu!;
		IReadOnlyList<NativeMenuItemBase> fileItems = ItemsOf(file);

		Assert.HasCount(4, fileItems);
		Assert.AreEqual("New", ((NativeMenuItem)fileItems[0]).Header, "A native item has no access key, so the title is plain.");
		Assert.AreEqual("Recent", ((NativeMenuItem)fileItems[1]).Header);
		Assert.HasCount(1, ((NativeMenuItem)fileItems[1]).Menu!.Items);
		Assert.IsInstanceOfType<NativeMenuItemSeparator>(fileItems[2]);
		Assert.AreEqual("Save", ((NativeMenuItem)fileItems[3]).Header);
	}

	[TestMethod]
	public void Attach_PutsTheItemsInThePlacementOrder_WithASeparatorBeforeASubmenuThatBeginsAGroup()
	{
		CommandCatalog catalog = new([
			TestSurfaceCatalogs.Action("edit.undo", "Undo").WithMenuPlacement("Edit"),
			TestSurfaceCatalogs.Action("file.save", "Save").WithMenuPlacement("File", order: 1),
			TestSurfaceCatalogs.Action("file.openRecent", "Reopen last").WithMenuPlacement("File/Recent", beginsGroup: true),
			TestSurfaceCatalogs.Action("file.new", "New").WithMenuPlacement("File", order: -1),
		]);

		using var surface = new CommandSurface(new CommandRunner(catalog));
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		Assert.AreSequenceEqual(["File", "Edit"], ItemsOf(menu).Cast<NativeMenuItem>().Select(item => item.Header));

		IReadOnlyList<NativeMenuItemBase> fileItems = ItemsOf(Item(menu, 0).Menu!);

		Assert.HasCount(4, fileItems);
		Assert.AreEqual("New", ((NativeMenuItem)fileItems[0]).Header);
		Assert.IsInstanceOfType<NativeMenuItemSeparator>(fileItems[1]);
		Assert.AreEqual("Recent", ((NativeMenuItem)fileItems[2]).Header);
		Assert.AreEqual("Save", ((NativeMenuItem)fileItems[3]).Header);
		Assert.HasCount(1, ((NativeMenuItem)fileItems[2]).Menu!.Items, "The separator stays out of the submenu.");
	}

	[TestMethod]
	public void Attach_AnItemRunsTheCommandOfTheSurface()
	{
		List<string> runs = [];

		using CommandSurface surface = CreateSurface(out _, runs);
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		NativeMenuItem save = Item(Item(menu, 0).Menu!, 3);

		Assert.AreSame(((SurfaceCommand)surface.Menus[0].Entries[3]).Command, save.Command);

		save.Command!.Execute(null);

		Assert.AreSequenceEqual(["file.save"], runs);
	}

	[TestMethod]
	public void Attach_AnItemFollowsTheAvailabilityAndTheUnavailableReasonOfItsCommand()
	{
		string? reason = null;

		using CommandSurface surface = CreateSurface(out CommandRunner runner, saveAvailability: () => reason);
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		NativeMenuItem save = Item(Item(menu, 0).Menu!, 3);

		Assert.IsTrue(save.IsEnabled);
		Assert.IsNull(save.ToolTip);

		reason = "Nothing to save.";
		runner.RaiseCommandStateChanged("file.save");

		Assert.IsFalse(save.IsEnabled);
		Assert.AreEqual("Nothing to save.", save.ToolTip);
	}

	[TestMethod]
	public void Attach_ACheckableCommand_IsACheckBoxItemThatFollowsTheState()
	{
		bool wrapped = false;

		using CommandSurface surface = CreateSurface(out CommandRunner runner, wordWrap: () => wrapped);
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		NativeMenuItem wrap = Item(Item(menu, 1).Menu!, 1);

		Assert.AreEqual(MenuItemToggleType.CheckBox, wrap.ToggleType);
		Assert.IsFalse(wrap.IsChecked);

		wrapped = true;
		runner.RaiseCommandStateChanged("view.wordWrap");

		Assert.IsTrue(wrap.IsChecked);
		Assert.AreEqual(MenuItemToggleType.None, Item(Item(menu, 1).Menu!, 0).ToggleType);
	}

	[TestMethod]
	public void Attach_ATitleWithAnUnderscore_DoublesItSoThePlatformShowsIt()
	{
		CommandCatalog catalog = new([TestSurfaceCatalogs.Action("view.snake", "snake_case view").WithMenuPlacement("View")]);

		using var surface = new CommandSurface(new CommandRunner(catalog));
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		Assert.AreEqual("snake__case view", Item(Item(menu, 0).Menu!, 0).Header);
	}

	[TestMethod]
	public void Attach_TheGestureHook_ShowsTheGestureOfACommand()
	{
		using CommandSurface surface = CreateSurface(out _);

		var menu = new NativeMenu();
		var gesture = new KeyGesture(Key.S, KeyModifiers.Control);

		var hooks = new NativeMenuHooks { GetGesture = id => id == "file.save" ? gesture : null };

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface, hooks);

		NativeMenu file = Item(menu, 0).Menu!;

		Assert.AreEqual(gesture, Item(file, 3).Gesture);
		Assert.IsNull(Item(file, 0).Gesture);
	}

	[TestMethod]
	public void Attach_TheIconHook_SetsNoIconForACommandWithoutAnIconKey()
	{
		using CommandSurface surface = CreateSurface(out _);

		var menu = new NativeMenu();
		var requested = new List<string>();

		var hooks = new NativeMenuHooks
		{
			CreateIcon = key =>
			{
				requested.Add(key);
				return null;
			},
		};

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface, hooks);

		Assert.AreSequenceEqual(["new"], requested);
	}

	[TestMethod]
	public void Attach_ARebuiltSurface_WritesTheSameNativeMenuAgain()
	{
		var catalog = new FakeNotifyingCatalog([TestSurfaceCatalogs.Action("a", "A").WithMenuPlacement("One")]);

		using var surface = new CommandSurface(new CommandRunner(catalog));
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		Assert.HasCount(1, menu.Items);

		catalog.Replace([
			TestSurfaceCatalogs.Action("b", "B").WithMenuPlacement("Two"),
			TestSurfaceCatalogs.Action("c", "C").WithMenuPlacement("Three"),
		]);

		Assert.HasCount(2, menu.Items, "The platform keeps the one native menu it was given, so the emitter refills it.");
		Assert.AreEqual("Two", Item(menu, 0).Header);
	}

	[TestMethod]
	public void Attach_ThePlatformAboutToShowTheMenu_RefreshesTheSurface()
	{
		string? reason = "Nothing to save.";

		using CommandSurface surface = CreateSurface(out _, saveAvailability: () => reason);
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		NativeMenuItem save = Item(Item(menu, 0).Menu!, 3);

		Assert.IsFalse(save.IsEnabled);

		reason = null;
		RaiseNeedsUpdate(menu);

		Assert.IsTrue(save.IsEnabled, "A state the host changed without a notice is read when the platform asks.");
	}

	[TestMethod]
	public void Dispose_StopsFollowingTheSurfaceAndTheCommands()
	{
		bool wrapped = false;

		using CommandSurface surface = CreateSurface(out CommandRunner runner, wordWrap: () => wrapped);
		var menu = new NativeMenu();

		IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		subscription.Dispose();
		subscription.Dispose();

		wrapped = true;
		runner.RaiseCommandStateChanged("view.wordWrap");

		Assert.IsFalse(Item(Item(menu, 1).Menu!, 1).IsChecked);

		surface.Rebuild();

		Assert.HasCount(2, menu.Items);
	}

	[TestMethod]
	public void Attach_HidesAnUnsupportedCommandAndItsSeparators_AndAMenuWithNothingToShow_AndFollowsAChangeOfSupport()
	{
		bool supported = false;

		var runner = new CommandRunner(
			new CommandCatalog([
				TestSurfaceCatalogs.Action("edit.cut", "Cut").WithMenuPlacement("Edit"),
				TestSurfaceCatalogs.Action("edit.expand", "Expand").WithMenuPlacement("Edit", beginsGroup: true).WithSupport(() => supported),
				TestSurfaceCatalogs.Action("sel.all", "All").WithMenuPlacement("Selection").WithSupport(() => supported),
			])
		);

		using var surface = new CommandSurface(runner);
		var menu = new NativeMenu();

		using IDisposable subscription = NativeMenuEmitter.Attach(menu, surface);

		NativeMenu edit = Item(menu, 0).Menu!;

		Assert.IsTrue(Item(menu, 0).IsVisible);
		Assert.IsFalse(Item(menu, 1).IsVisible, "A menu with nothing to show is hidden.");
		Assert.IsFalse(Item(edit, 1).IsVisible);
		Assert.HasCount(2, ItemsOf(edit), "A hidden separator is taken out of its menu, because a native separator has no visibility.");
		Assert.IsInstanceOfType<NativeMenuItem>(ItemsOf(edit)[0]);

		supported = true;
		runner.RaiseCommandStateChanged();

		Assert.IsTrue(Item(menu, 1).IsVisible);
		Assert.IsTrue(Item(edit, 2).IsVisible);
		Assert.HasCount(3, ItemsOf(edit));
		Assert.IsInstanceOfType<NativeMenuItemSeparator>(ItemsOf(edit)[1]);

		supported = false;
		runner.RaiseCommandStateChanged();

		Assert.HasCount(2, ItemsOf(edit));
		Assert.IsFalse(Item(menu, 1).IsVisible);
	}

	[TestMethod]
	public void Attach_RejectsNullArguments()
	{
		using CommandSurface surface = CreateSurface(out _);

		Assert.ThrowsExactly<ArgumentNullException>(() => NativeMenuEmitter.Attach(null!, surface));
		Assert.ThrowsExactly<ArgumentNullException>(() => NativeMenuEmitter.Attach([], null!));
	}
}
