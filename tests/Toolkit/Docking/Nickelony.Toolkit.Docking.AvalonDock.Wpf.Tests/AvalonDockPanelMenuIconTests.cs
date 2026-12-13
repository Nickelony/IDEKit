using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AvalonDock;
using AvalonDock.Themes;
using Nickelony.Testing;

using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

/// <summary>
/// Covers the icons before the items of the menu that AvalonDock shows for a panel: the icon of the host for each kind of
/// item, the default glyphs that a host opts in to, and a menu that stays as its theme drew it otherwise.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockPanelMenuIconTests
{
	private static readonly DockedPanelMenuItemKind[] s_genericKinds =
	[
		DockedPanelMenuItemKind.Float,
		DockedPanelMenuItemKind.DetachToWindow,
		DockedPanelMenuItemKind.Dock,
		DockedPanelMenuItemKind.DockAsDocument,
		DockedPanelMenuItemKind.AutoHide,
		DockedPanelMenuItemKind.Close,
		DockedPanelMenuItemKind.Hide,
	];

	private static readonly DockedPanelMenuItemKind[] s_vs2013Kinds = [.. s_genericKinds.Where(static kind => kind != DockedPanelMenuItemKind.Close)];

	private static readonly EditorAvalonDockPresenterOptions s_withGlyphs = new() { ShowDefaultPanelMenuIcons = true };

	[TestMethod]
	public async Task EachKindOfItem_GetsTheIconThatTheHostAnswersForIt()
	{
		Dictionary<DockedPanelMenuItemKind, ImageSource> icons = s_genericKinds.ToDictionary(static kind => kind, static _ => NewIcon());

		await using AvalonDockTestHost scene = OpenScene(configure: host => AddAll(host.PanelMenuIcons, icons));

		Dictionary<DockedPanelMenuItemKind, MenuItem> items = ItemsOf(scene);

		Assert.AreSequenceEqual(s_genericKinds, [.. items.Keys.Order()]);

		foreach ((DockedPanelMenuItemKind kind, MenuItem item) in items)
		{
			var image = Assert.IsInstanceOfType<Image>(item.Icon, $"{kind} shows an image.");

			Assert.AreSame(icons[kind], image.Source, $"{kind} shows the icon of its own kind.");
			Assert.AreEqual(16.0, image.Width);
			Assert.AreEqual(16.0, image.Height);
		}

		Assert.AreSequenceEqual(s_genericKinds, [.. scene.PanelMenuIconCalls.Distinct().Order()]);
	}

	[TestMethod]
	public async Task AHostThatAnswersNullForAKind_LeavesThatItemWithoutAnIcon()
	{
		await using AvalonDockTestHost scene = OpenScene(configure: Answer(DockedPanelMenuItemKind.Float));

		Dictionary<DockedPanelMenuItemKind, MenuItem> items = ItemsOf(scene);

		Assert.IsInstanceOfType<Image>(items[DockedPanelMenuItemKind.Float].Icon);

		foreach (MenuItem item in items.Where(static pair => pair.Key != DockedPanelMenuItemKind.Float).Select(static pair => pair.Value))
			Assert.IsNull(item.Icon);

		Assert.AreSequenceEqual(s_genericKinds, [.. scene.PanelMenuIconCalls.Distinct().Order()], "The host was asked for every item.");
	}

	[TestMethod]
	public async Task AHostWithoutTheHook_LeavesTheMenuAsItsThemeDrewIt()
	{
		await using AvalonDockTestHost scene = OpenScene(hasPanelMenuHook: false);

		Assert.IsEmpty(scene.PanelMenuIconCalls);
		Assert.AreEqual(s_genericKinds.Length, ItemsOf(scene).Count);
		Assert.IsTrue(ItemsOf(scene).Values.All(static item => item.Icon is null));
	}

	[TestMethod]
	public async Task TheItemOrderTheHeadersAndTheCommands_StayAsTheMenuHadThem()
	{
		await using AvalonDockTestHost plain = OpenScene(hasPanelMenuHook: false);
		await using AvalonDockTestHost icons = OpenScene(options: s_withGlyphs, configure: Answer(DockedPanelMenuItemKind.Dock));

		Assert.IsTrue(ItemsOf(icons).Values.All(static item => item.Icon is not null), "The menu of the second host shows its icons.");

		ContextMenu before = plain.Manager.AnchorableContextMenu!;
		ContextMenu after = icons.Manager.AnchorableContextMenu!;

		Assert.AreSequenceEqual([.. Describe(before)], [.. Describe(after)]);
		Assert.AreSequenceEqual([.. CommandPathsOf(before)], [.. CommandPathsOf(after)]);
		Assert.AreSequenceEqual([.. ItemTypesOf(before)], [.. ItemTypesOf(after)]);
	}

	[TestMethod]
	public async Task TheDefaultGlyphs_ShowOnlyWhenTheHostOptsIn()
	{
		await using AvalonDockTestHost without = OpenScene();
		await using AvalonDockTestHost with = OpenScene(options: s_withGlyphs);

		Assert.IsTrue(ItemsOf(without).Values.All(static item => item.Icon is null), "Without the option the menu stays bare.");
		Assert.IsFalse(EditorAvalonDockPresenterOptions.Default.ShowDefaultPanelMenuIcons);

		foreach ((DockedPanelMenuItemKind kind, MenuItem item) in ItemsOf(with))
		{
			var glyph = Assert.IsInstanceOfType<Path>(item.Icon, $"{kind} shows a glyph.");

			Assert.AreSame(with.Window.FindResource(KeyOf(kind)), glyph.Data, $"{kind} draws the geometry of its key.");
			Assert.AreEqual(16.0, glyph.Width);
			Assert.AreEqual(16.0, glyph.Height);
		}
	}

	[TestMethod]
	public async Task AnIconOfTheHost_WinsOverTheDefaultGlyphOfItsKind()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs, configure: Answer(DockedPanelMenuItemKind.Float));

		Dictionary<DockedPanelMenuItemKind, MenuItem> items = ItemsOf(scene);

		Assert.IsInstanceOfType<Image>(items[DockedPanelMenuItemKind.Float].Icon);

		foreach (MenuItem item in items.Where(static pair => pair.Key != DockedPanelMenuItemKind.Float).Select(static pair => pair.Value))
			Assert.IsInstanceOfType<Path>(item.Icon);
	}

	[TestMethod]
	public async Task EachDefaultGlyph_IsAKeyedGeometryInsideTheSixteenPixelBox()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs);

		foreach (DockedPanelMenuItemKind kind in s_genericKinds)
		{
			var geometry = Assert.IsInstanceOfType<Geometry>(scene.Window.FindResource(KeyOf(kind)), $"{kind} has a geometry.");

			Assert.IsFalse(geometry.Bounds.IsEmpty, $"{kind} draws something.");
			Assert.IsGreaterThanOrEqualTo(0.0, geometry.Bounds.Left);
			Assert.IsGreaterThanOrEqualTo(0.0, geometry.Bounds.Top);
			Assert.IsLessThanOrEqualTo(16.0, geometry.Bounds.Right);
			Assert.IsLessThanOrEqualTo(16.0, geometry.Bounds.Bottom);
		}

		Assert.AreEqual(s_genericKinds.Length, s_genericKinds.Select(KeyOf).Distinct().Count(), "Each kind has a key of its own.");
	}

	[TestMethod]
	public async Task ADefaultGlyph_FollowsTheKeyOfTheHostAndTheColorOfItsItem()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs);

		var replacement = Geometry.Parse("M2,2 L14,14");

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuFloatGeometry] = replacement;

		AvalonDockTestHost.Settle();

		using var open = new OpenMenu(scene);

		MenuItem item = ItemsOf(scene)[DockedPanelMenuItemKind.Float];
		var glyph = Assert.IsInstanceOfType<Path>(item.Icon);

		Assert.AreSame(replacement, glyph.Data, "A key that the host maps reaches the glyph.");
		Assert.AreSame(item.Foreground, glyph.Stroke, "The glyph takes the color of the text of its item.");

		item.Foreground = Brushes.Crimson;

		Assert.AreSame(Brushes.Crimson, glyph.Stroke, "A change of that color reaches the glyph.");
	}

	[TestMethod]
	public async Task ADisabledItem_DimsTheIconOfTheHostAndLeavesTheGlyphToItsTextColor()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs, configure: Answer(DockedPanelMenuItemKind.Dock));

		using var open = new OpenMenu(scene);

		Dictionary<DockedPanelMenuItemKind, MenuItem> items = ItemsOf(scene);

		MenuItem dock = items[DockedPanelMenuItemKind.Dock];
		MenuItem close = items[DockedPanelMenuItemKind.Close];

		Assert.AreEqual(1.0, ((UIElement)dock.Icon).Opacity);
		Assert.AreEqual(1.0, ((UIElement)close.Icon).Opacity);

		Color enabledStroke = ((SolidColorBrush)((Path)close.Icon).Stroke).Color;

		dock.IsEnabled = false;
		close.IsEnabled = false;

		scene.Manager.AnchorableContextMenu!.UpdateLayout();

		var glyph = Assert.IsInstanceOfType<Path>(close.Icon);

		Assert.IsLessThan(1.0, ((UIElement)dock.Icon).Opacity, "The icon of the host dims with its item.");
		Assert.AreEqual(1.0, glyph.Opacity, "The glyph is not dimmed again: it follows the disabled text color of its item.");
		Assert.AreNotEqual(enabledStroke, ((SolidColorBrush)glyph.Stroke).Color, "The disabled item has another text color, which the glyph took.");

		dock.IsEnabled = true;

		scene.Manager.AnchorableContextMenu!.UpdateLayout();

		Assert.AreEqual(1.0, ((UIElement)dock.Icon).Opacity);
	}

	[TestMethod]
	public async Task TheOpenMenu_ShowsTheIconsAtSixteenPixelsBeforeTheText()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs, configure: Answer(DockedPanelMenuItemKind.Float));

		using var open = new OpenMenu(scene);

		foreach ((DockedPanelMenuItemKind kind, MenuItem item) in ItemsOf(scene))
		{
			var icon = (FrameworkElement)item.Icon;

			Assert.IsTrue(icon.IsVisible, $"{kind} shows its icon.");
			Assert.AreEqual(16.0, icon.ActualWidth, $"{kind} has the width of the icon slot.");
			Assert.AreEqual(16.0, icon.ActualHeight, $"{kind} has the height of the icon slot.");
		}
	}

	[TestMethod]
	public async Task AChangeOfTheThemeOfTheManager_GivesTheNewMenuItsIcons()
	{
		Dictionary<DockedPanelMenuItemKind, ImageSource> icons = s_genericKinds.ToDictionary(static kind => kind, static _ => NewIcon());

		await using AvalonDockTestHost scene = OpenScene(
			options: s_withGlyphs,
			configure: host => AddAll(host.PanelMenuIcons, icons, except: DockedPanelMenuItemKind.Hide)
		);

		ContextMenu generic = scene.Manager.AnchorableContextMenu!;

		scene.Manager.Theme = new Vs2013DarkTheme();

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		ContextMenu dark = scene.Manager.AnchorableContextMenu!;

		Assert.AreNotSame(generic, dark, "The theme gave the manager another menu.");

		Dictionary<DockedPanelMenuItemKind, MenuItem> items = ItemsOf(scene);

		Assert.AreSequenceEqual(s_vs2013Kinds, [.. items.Keys.Order()]);

		Assert.AreSame(icons[DockedPanelMenuItemKind.Dock], Assert.IsInstanceOfType<Image>(items[DockedPanelMenuItemKind.Dock].Icon).Source);
		Assert.IsInstanceOfType<Path>(items[DockedPanelMenuItemKind.Hide].Icon, "The default glyph reaches the menu of the new theme.");
	}

	[TestMethod]
	public async Task Refresh_AsksTheHostAgainAndShowsWhatItAnswersNow()
	{
		await using AvalonDockTestHost scene = OpenScene(configure: Answer(DockedPanelMenuItemKind.Float));

		MenuItem floatItem = ItemsOf(scene)[DockedPanelMenuItemKind.Float];
		MenuItem hide = ItemsOf(scene)[DockedPanelMenuItemKind.Hide];

		ImageSource second = NewIcon();

		scene.PanelMenuIcons[DockedPanelMenuItemKind.Float] = second;
		scene.PanelMenuIcons[DockedPanelMenuItemKind.Hide] = second;

		scene.Presenter.Refresh();

		Assert.AreSame(second, Assert.IsInstanceOfType<Image>(floatItem.Icon).Source, "A new answer replaces the icon.");
		Assert.AreSame(second, Assert.IsInstanceOfType<Image>(hide.Icon).Source, "An answer for an item that had none gives it an icon.");

		_ = scene.PanelMenuIcons.Remove(DockedPanelMenuItemKind.Float);
		scene.Presenter.Refresh();

		Assert.IsNull(floatItem.Icon, "A kind that the host stops answering loses its icon.");
	}

	[TestMethod]
	public async Task AnItemThatAlreadyHasAnIcon_KeepsIt()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs, configure: Answer(DockedPanelMenuItemKind.Float));

		var own = new TextBlock { Text = "own" };

		MenuItem floatItem = ItemsOf(scene)[DockedPanelMenuItemKind.Float];

		floatItem.Icon = own;

		// The host answers another icon, so only the guard for an icon that the presenter did not make keeps the item as it is.
		scene.PanelMenuIcons[DockedPanelMenuItemKind.Float] = NewIcon();

		scene.Presenter.Refresh();

		Assert.AreSame(own, floatItem.Icon, "The icon that the menu already had stays.");
		Assert.IsInstanceOfType<Path>(ItemsOf(scene)[DockedPanelMenuItemKind.Hide].Icon, "Its neighbors still get theirs.");
	}

	[TestMethod]
	public async Task AMenuThatTheHostSetsOnTheManager_GetsTheIconsToo()
	{
		await using AvalonDockTestHost scene = OpenScene(configure: Answer(DockedPanelMenuItemKind.Hide));

		var hide = new MenuItem { Header = "Hide" };
		var other = new MenuItem { Header = "Other" };

		_ = hide.SetBinding(MenuItem.CommandProperty, new Binding("HideCommand"));
		_ = other.SetBinding(MenuItem.CommandProperty, new Binding("Layout.SomethingElse"));

		scene.Manager.AnchorableContextMenu = new ContextMenu { Items = { hide, other } };

		AvalonDockTestHost.Settle();

		Assert.IsInstanceOfType<Image>(hide.Icon, "The item that binds the hide command of the layout item gets the icon of Hide.");
		Assert.IsNull(other.Icon, "An item that no kind names is left alone.");
	}

	[TestMethod]
	public async Task AnItemThatHasAnIconBeforeThePresenterFirstSeesIt_KeepsIt()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs, configure: Answer(DockedPanelMenuItemKind.Hide));

		var own = new TextBlock { Text = "own" };
		var hide = new MenuItem { Header = "Hide", Icon = own };
		var dock = new MenuItem { Header = "Dock" };

		_ = hide.SetBinding(MenuItem.CommandProperty, new Binding("HideCommand"));
		_ = dock.SetBinding(MenuItem.CommandProperty, new Binding("DockCommand"));

		scene.Manager.AnchorableContextMenu = new ContextMenu { Items = { hide, dock } };

		AvalonDockTestHost.Settle();

		Assert.AreSame(own, hide.Icon, "The icon that came with the menu stays, although the host answers one for Hide.");
		Assert.IsInstanceOfType<Path>(dock.Icon, "The neighbor without an icon gets the glyph.");
	}

	[TestMethod]
	public async Task Dispose_TakesTheIconsOffTheMenu()
	{
		await using AvalonDockTestHost scene = OpenScene(options: s_withGlyphs, configure: Answer(DockedPanelMenuItemKind.Float));

		Dictionary<DockedPanelMenuItemKind, MenuItem> items = ItemsOf(scene);

		Assert.IsTrue(items.Values.All(static item => item.Icon is not null));

		scene.Presenter.Dispose();

		Assert.IsTrue(items.Values.All(static item => item.Icon is null), "The menu is as its theme drew it again.");
	}

	[TestMethod]
	public async Task AHookThatThrows_LeavesItsItemWithoutAnIconAndTheOthersWithTheirs()
	{
		using var logger = new RecordingLogger();

		await using AvalonDockTestHost scene = OpenScene(
			logger: logger,

			configure: static host =>
			{
				host.PanelMenuIcons[DockedPanelMenuItemKind.Dock] = NewIcon();
				_ = host.ThrowingPanelMenuKinds.Add(DockedPanelMenuItemKind.Float);
			}
		);

		Dictionary<DockedPanelMenuItemKind, MenuItem> items = ItemsOf(scene);

		Assert.IsNull(items[DockedPanelMenuItemKind.Float].Icon);
		Assert.IsInstanceOfType<Image>(items[DockedPanelMenuItemKind.Dock].Icon);
		Assert.IsTrue(logger.HasEntryAtLeast(Microsoft.Extensions.Logging.LogLevel.Error), "The fault of the host is logged.");
	}

	[TestMethod]
	public async Task AHookThatKeepsThrowing_IsLoggedOnceForEachKindAndMenu()
	{
		using var logger = new RecordingLogger();

		await using AvalonDockTestHost scene = OpenScene(
			options: s_withGlyphs,
			logger: logger,
			configure: static host => _ = host.ThrowingPanelMenuKinds.Add(DockedPanelMenuItemKind.Float)
		);

		for (int i = 0; i < 3; i++)
			scene.Presenter.Refresh();

		Assert.AreEqual(1, ErrorsOf(logger), "The fault of one kind is logged once, however often the host is asked.");
		Assert.IsInstanceOfType<Path>(ItemsOf(scene)[DockedPanelMenuItemKind.Float].Icon, "With the glyphs on, the item still shows its glyph.");

		scene.Manager.Theme = new Vs2013DarkTheme();

		AvalonDockTestHost.Settle();
		scene.Presenter.Refresh();

		Assert.AreEqual(2, ErrorsOf(logger), "The menu of another theme logs the fault again, once.");
	}

	private static AvalonDockTestHost OpenScene(
		EditorAvalonDockPresenterOptions? options = null,
		bool hasPanelMenuHook = true,
		Microsoft.Extensions.Logging.ILogger? logger = null,
		Action<AvalonDockTestHost>? configure = null
	)
	{
		var scene = new AvalonDockTestHost(logger, options: options, hasPanelMenuHook: hasPanelMenuHook, configure: configure);

		scene.Presenter.AddPanel(
			new DockedPanel
			{
				Id = "tools",
				Title = "Tools",
				Content = new TextBlock { Text = "tools" },
				Side = DockedPanelSide.Left,
			}
		);

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		return scene;
	}

	private static void AddAll(
		Dictionary<DockedPanelMenuItemKind, ImageSource> target,
		Dictionary<DockedPanelMenuItemKind, ImageSource> source,
		DockedPanelMenuItemKind? except = null
	)
	{
		foreach ((DockedPanelMenuItemKind kind, ImageSource icon) in source.Where(pair => pair.Key != except))
			target[kind] = icon;
	}

	private static int ErrorsOf(RecordingLogger logger) =>
		logger.Entries.Count(static entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Error);

	private static Action<AvalonDockTestHost> Answer(DockedPanelMenuItemKind kind) => host => host.PanelMenuIcons[kind] = NewIcon();

	private static ImageSource NewIcon()
	{
		BitmapSource bitmap = BitmapSource.Create(
			pixelWidth: 16,
			pixelHeight: 16,
			dpiX: 96,
			dpiY: 96,
			pixelFormat: PixelFormats.Bgra32,
			palette: null,
			pixels: new byte[16 * 16 * 4],
			stride: 16 * 4
		);

		bitmap.Freeze();

		return bitmap;
	}

	// The kind of an item is the command that it binds, as the menus of the themes write it: Command="{Binding Path=FloatCommand}".
	private static DockedPanelMenuItemKind KindOf(MenuItem item)
	{
		string path = CommandPathOf(item);
		return Enum.Parse<DockedPanelMenuItemKind>(path[..^"Command".Length]);
	}

	private static IEnumerable<string> CommandPathsOf(ContextMenu menu) => menu.Items.OfType<MenuItem>().Select(CommandPathOf);
	private static IEnumerable<Type> ItemTypesOf(ContextMenu menu) => menu.Items.Cast<object>().Select(static item => item.GetType());
	private static string CommandPathOf(MenuItem item) => BindingOperations.GetBinding(item, MenuItem.CommandProperty)!.Path.Path;

	private static ResourceKey KeyOf(DockedPanelMenuItemKind kind)
	{
		return kind switch
		{
			DockedPanelMenuItemKind.Float => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuFloatGeometry,
			DockedPanelMenuItemKind.DetachToWindow => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuDetachToWindowGeometry,
			DockedPanelMenuItemKind.Dock => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuDockGeometry,
			DockedPanelMenuItemKind.DockAsDocument => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuDockAsDocumentGeometry,
			DockedPanelMenuItemKind.AutoHide => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuAutoHideGeometry,
			DockedPanelMenuItemKind.Close => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuCloseGeometry,
			_ => EditorAvalonDockResourceKeys.EditorAvalonDockPresenterPanelMenuHideGeometry,
		};
	}

	private static Dictionary<DockedPanelMenuItemKind, MenuItem> ItemsOf(AvalonDockTestHost scene) =>
		scene.Manager.AnchorableContextMenu!.Items.OfType<MenuItem>().ToDictionary(KindOf);

	private static IEnumerable<string> Describe(ContextMenu menu) =>
		menu.Items.OfType<MenuItem>().Select(static item => $"{item.Header}|{item.Visibility}");

	// Opens the menu below the manager, which reads no pointer position, and closes it again when it is disposed.
	private sealed class OpenMenu : IDisposable
	{
		private readonly ContextMenu _menu;

		public OpenMenu(AvalonDockTestHost scene)
		{
			_menu = scene.Manager.AnchorableContextMenu!;
			_menu.PlacementTarget = scene.Manager;
			_menu.Placement = PlacementMode.Bottom;
			_menu.IsOpen = true;

			AvalonDockTestHost.Settle();
			_menu.UpdateLayout();
		}

		public void Dispose() => _menu.IsOpen = false;
	}
}
