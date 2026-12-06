using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Themes;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

/// <summary>
/// Covers the look of the tab strip, the tabs and the menu button of a document pane: the keys of each variant,
/// a host override of a key and a change of the theme of the manager.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockThemeTests
{
	[TestMethod]
	public async Task TheTabStripTheTabsAndTheMenuButton_TakeTheLightValuesOfTheKeysByDefault()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(StripBackground(scene)));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(Selected(scene).Background));
		Assert.AreEqual(Color.FromRgb(0xE8, 0xE8, 0xE8), ColorOf(Unselected(scene).Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(TitleBrush(scene, selected: true)));
		Assert.AreEqual(Color.FromRgb(0xC8, 0xC8, 0xC8), ColorOf(Unselected(scene).BorderBrush));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(MenuButton(scene).Background));
	}

	[TestMethod]
	public async Task TheTabStripTheTabsAndTheMenuButton_TakeTheDarkValuesWhenTheDarkDictionaryIsMerged()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		scene.Window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorAvalonDockResourceKeys.DarkThemeUri });

		AvalonDockTestHost.Settle();

		Assert.AreEqual(Color.FromRgb(0x25, 0x25, 0x26), ColorOf(StripBackground(scene)));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(Selected(scene).Background));
		Assert.AreEqual(Color.FromRgb(0x2D, 0x2D, 0x30), ColorOf(Unselected(scene).Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(TitleBrush(scene, selected: true)));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(TitleBrush(scene, selected: false)));
		Assert.AreEqual(Color.FromRgb(0x2D, 0x2D, 0x30), ColorOf(MenuButton(scene).Background));
	}

	[TestMethod]
	public async Task TheClassicDictionary_ReadsEveryKeyFromTheSystemColors()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		scene.Window.Resources.MergedDictionaries.Add(
			new ResourceDictionary
			{
				Source = new Uri("pack://application:,,,/Nickelony.Toolkit.Docking.AvalonDock.Wpf;component/Themes/Classic.xaml"),
			}
		);

		AvalonDockTestHost.Settle();

		Assert.AreEqual(SystemColors.ControlColor, ColorOf(StripBackground(scene)));
		Assert.AreEqual(SystemColors.WindowColor, ColorOf(Selected(scene).Background));
		Assert.AreEqual(SystemColors.WindowTextColor, ColorOf(TitleBrush(scene, selected: true)));
		Assert.AreEqual(SystemColors.ControlColor, ColorOf(Unselected(scene).Background));
		Assert.AreEqual(SystemColors.ControlTextColor, ColorOf(TitleBrush(scene, selected: false)));
	}

	[TestMethod]
	public async Task AKeyOverriddenOnTheHostWindow_ReachesTheStripTheSelectedTabAndTheMenuButton()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		var strip = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		var selected = new SolidColorBrush(Color.FromRgb(0x65, 0x43, 0x21));
		var menu = new SolidColorBrush(Color.FromRgb(0x0A, 0x0B, 0x0C));

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabStripBackground] = strip;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabBackgroundSelected] = selected;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterMenuButtonBackground] = menu;

		AvalonDockTestHost.Settle();

		Assert.AreSame(strip, StripBackground(scene));
		Assert.AreSame(selected, Selected(scene).Background);
		Assert.AreSame(menu, MenuButton(scene).Background);
	}

	[TestMethod]
	public async Task ADisabledTab_TakesTheDisabledForeground()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		scene.DocumentOf("b").IsEnabled = false;

		AvalonDockTestHost.Settle();

		Assert.AreEqual(Color.FromRgb(0x6D, 0x6D, 0x6D), ColorOf(TitleBrushOf(scene, "b")));
	}

	[TestMethod]
	public async Task AChangeOfTheThemeOfTheManager_KeepsTheTemplatesOfTheAdapter()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		scene.Manager.Theme = new Vs2013DarkTheme();

		AvalonDockTestHost.Settle();

		Assert.AreEqual(new Thickness(left: 1, top: 1, right: 1, bottom: 0), Selected(scene).BorderThickness);
		Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(StripBackground(scene)));

		Assert.AreEqual(
			Color.FromRgb(0x1E, 0x1E, 0x1E),
			ColorOf(TitleBrush(scene, selected: true)),
			"The title keeps the color of the key and not the one that the theme gives the item."
		);

		scene.Manager.Theme = new GenericTheme();

		AvalonDockTestHost.Settle();

		Assert.AreEqual(new Thickness(left: 1, top: 1, right: 1, bottom: 0), Selected(scene).BorderThickness);
		Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(StripBackground(scene)));
	}

	[TestMethod]
	public async Task ATab_ByDefault_DrawsNoAccentStripeAndTheFirstTabTouchesTheEdgeOfTheStrip()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		Assert.AreEqual(0.0, AccentOf(SelectedTab(scene)).ActualHeight);
		Assert.AreEqual(new Thickness(0), Find<EditorTabStrip>(scene.Manager).First().Margin);
	}

	[TestMethod]
	public async Task TheAccentKeys_OfAHost_DrawTheStripeOnTheSelectedTabAndLeaveTheOthersAlone()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		var active = new SolidColorBrush(Color.FromRgb(0x00, 0x7F, 0xD4));

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentThickness] = 2.0;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentBrush] = active;

		scene.DocumentOf("b").IsActive = true;

		AvalonDockTestHost.Settle();

		Border accent = AccentOf(SelectedTab(scene));

		Assert.AreEqual(2.0, accent.ActualHeight);
		Assert.AreSame(active, accent.Background);

		foreach (TabItem tab in Find<TabItem>(scene.Manager).Where(tab => !tab.IsSelected))
			Assert.AreEqual(0, ColorOf(AccentOf(tab).Background).A, "A tab that is not selected shows no stripe.");
	}

	[TestMethod]
	public async Task TheSelectedTab_OfAGroupThatDoesNotHoldTheActiveDocument_TakesTheDimmedStripe()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		var active = new SolidColorBrush(Color.FromRgb(0x00, 0x7F, 0xD4));
		var dimmed = new SolidColorBrush(Color.FromRgb(0x5C, 0x5C, 0x5C));

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentThickness] = 2.0;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentBrush] = active;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentBrushInactive] = dimmed;

		scene.DocumentOf("b").IsActive = true;

		AvalonDockTestHost.Settle();

		Assert.AreSame(active, AccentOf(SelectedTab(scene)).Background);

		// The focus leaves the documents, for example for a tool window, so the selected tab is no longer the active one.
		scene.Manager.Layout.ActiveContent = null;

		AvalonDockTestHost.Settle();

		Assert.AreSame(dimmed, AccentOf(SelectedTab(scene)).Background);
	}

	[TestMethod]
	public async Task TheSelectedTabs_OfTwoGroups_TakeTheActiveStripeInTheGroupOfTheActiveDocumentAndTheDimmedOneInTheOther()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

		AvalonDockTestHost.Settle();

		var active = new SolidColorBrush(Color.FromRgb(0x00, 0x7F, 0xD4));
		var dimmed = new SolidColorBrush(Color.FromRgb(0x5C, 0x5C, 0x5C));

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentThickness] = 2.0;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentBrush] = active;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentBrushInactive] = dimmed;

		scene.DocumentOf("a").IsActive = true;

		AvalonDockTestHost.Settle();

		Assert.AreSame(active, AccentOf(TabOf(scene.Manager, "a")).Background, "The group of the active document shows the active stripe.");
		Assert.AreSame(dimmed, AccentOf(TabOf(scene.Manager, "b")).Background, "The selected tab of the other group is dimmed.");

		scene.DocumentOf("b").IsActive = true;

		AvalonDockTestHost.Settle();

		Assert.AreSame(dimmed, AccentOf(TabOf(scene.Manager, "a")).Background);
		Assert.AreSame(active, AccentOf(TabOf(scene.Manager, "b")).Background);
	}

	[TestMethod]
	public async Task TheSelectedTab_OfAFloatingWindow_TakesTheStripeByWhetherItsDocumentIsTheActiveOne()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		var active = new SolidColorBrush(Color.FromRgb(0x00, 0x7F, 0xD4));
		var dimmed = new SolidColorBrush(Color.FromRgb(0x5C, 0x5C, 0x5C));

		_ = scene.Layout.Float(b, new WindowBounds(X: 140, Y: 160, Width: 640, Height: 480));

		AvalonDockTestHost.Settle();

		LayoutFloatingWindowControl floating = Assert.ContainsSingle(scene.Manager.FloatingWindows);

		// The content of a floating window hangs on a host of its own, with the resources of the window around it.
		HwndHost contentHost = Find<HwndHost>(floating).Single();
		var floatingRoot = (FrameworkElement)HwndSource.FromHwnd(contentHost.Handle).RootVisual;
		DependencyObject floatingContent = floatingRoot;

		// A floating window does not read the resources of the window that holds the manager.
		foreach (ResourceDictionary resources in new[] { scene.Window.Resources, floating.Resources, floatingRoot.Resources })
		{
			resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentThickness] = 2.0;
			resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentBrush] = active;
			resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabAccentBrushInactive] = dimmed;
		}

		scene.DocumentOf("b").IsActive = true;

		AvalonDockTestHost.Settle();

		Assert.AreSame(active, AccentOf(TabOf(floatingContent, "b")).Background, "The tab of the active document in the window shows the active stripe.");
		Assert.AreSame(dimmed, AccentOf(TabOf(scene.Manager, "a")).Background, "The tab of the docked group is dimmed.");

		scene.DocumentOf("a").IsActive = true;

		AvalonDockTestHost.Settle();

		Assert.AreSame(dimmed, AccentOf(TabOf(floatingContent, "b")).Background, "The tab in the window dims once another document is active.");
		Assert.AreSame(active, AccentOf(TabOf(scene.Manager, "a")).Background);
	}

	[TestMethod]
	public async Task TheStripPaddingKey_OfAHost_InsetsTheTabsFromTheLeftEdge()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabStripPadding] = new Thickness(left: 6, top: 0, right: 0, bottom: 0);

		AvalonDockTestHost.Settle();

		Assert.AreEqual(new Thickness(left: 6, top: 0, right: 0, bottom: 0), Find<EditorTabStrip>(scene.Manager).First().Margin);
	}

	[TestMethod]
	public async Task TheSelectedTabBackgroundKey_SetToTheBrushOfTheEditorSurface_MakesTheTabTakeTheEditorBackground()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		var editor = new SolidColorBrush(Color.FromRgb(0x1E, 0x24, 0x2B));

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabBackgroundSelected] = editor;

		AvalonDockTestHost.Settle();

		Assert.AreSame(editor, Selected(scene).Background);
	}

	[TestMethod]
	public async Task TheMenuButtonStyleKey_ByDefault_ResolvesToTheStyleOfTheToolBarToggleButton_SoTheButtonLooksAsItDid()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		DropDownButton button = Find<DropDownButton>(scene.Manager).First();
		var style = (Style)scene.Window.FindResource(EditorAvalonDockResourceKeys.EditorAvalonDockPresenterMenuButtonStyle);

		Assert.AreSame(style, button.Style, "The button takes the style of the key.");
		Assert.AreSame(scene.Window.FindResource(ToolBar.ToggleButtonStyleKey), style.BasedOn, "The default is the style the button had before the key existed.");
		Assert.AreEqual(typeof(ToggleButton), style.TargetType);
		Assert.IsEmpty(style.Setters, "The default adds nothing to the style it is based on.");
	}

	[TestMethod]
	public async Task TheMenuButtonStyleKey_OfAHost_ReachesTheButtonsOfTheOpenPanes()
	{
		await using AvalonDockTestHost scene = OpenTwoTabs();

		var hostStyle = new Style(typeof(ToggleButton), (Style)scene.Window.FindResource(ToolBar.ToggleButtonStyleKey));

		hostStyle.Setters.Add(new Setter(FrameworkElement.TagProperty, "host"));

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterMenuButtonStyle] = hostStyle;

		AvalonDockTestHost.Settle();

		DropDownButton button = Find<DropDownButton>(scene.Manager).First();

		Assert.AreSame(hostStyle, button.Style);
		Assert.AreEqual("host", button.Tag);
	}

	private static AvalonDockTestHost OpenTwoTabs()
	{
		var scene = new AvalonDockTestHost();

		_ = scene.Open("a");
		_ = scene.Open("b");

		AvalonDockTestHost.Settle();

		return scene;
	}

	private static Color ColorOf(object? brush) => ((SolidColorBrush)brush!).Color;

	// The header of the pane is the grid that holds the strip of the adapter.
	private static Brush StripBackground(AvalonDockTestHost scene) => ((Panel)Find<EditorTabStrip>(scene.Manager).First().Parent).Background;

	private static Border MenuButton(AvalonDockTestHost scene) =>
		Find<Border>(scene.Manager).First(border => border.Width == 16 && border.Height == 16);

	private static Border Selected(AvalonDockTestHost scene) => Find<TabItem>(scene.Manager).Where(tab => tab.IsSelected).Select(BorderOf).First();

	private static Border Unselected(AvalonDockTestHost scene) => Find<TabItem>(scene.Manager).Where(tab => !tab.IsSelected).Select(BorderOf).First();

	private static Brush TitleBrush(AvalonDockTestHost scene, bool selected) =>
		Find<TabItem>(scene.Manager).Where(tab => tab.IsSelected == selected).Select(TitleOf).First().Foreground;

	private static Brush TitleBrushOf(AvalonDockTestHost scene, string title)
	{
		return Find<TabItem>(scene.Manager)
			.Where(tab => tab.DataContext is LayoutDocument document && document.Title == title)
			.Select(TitleOf)
			.First()
			.Foreground;
	}

	private static TextBlock TitleOf(TabItem tab) => Find<TextBlock>(tab).First(text => text.Text == ((LayoutDocument)tab.DataContext).Title);

	private static TabItem TabOf(DependencyObject root, string title) =>
		Find<TabItem>(root).First(tab => tab.DataContext is LayoutDocument document && document.Title == title);

	private static TabItem SelectedTab(AvalonDockTestHost scene) => Find<TabItem>(scene.Manager).First(tab => tab.IsSelected);

	private static Border AccentOf(TabItem tab) => (Border)tab.Template.FindName("Accent", tab);

	private static Border BorderOf(TabItem tab) => (Border)tab.Template.FindName("Bd", tab);

	private static List<T> Find<T>(DependencyObject root)
		where T : DependencyObject
	{
		List<T> found = [];

		Collect(root, found);

		return found;
	}

	private static void Collect<T>(DependencyObject root, List<T> found)
		where T : DependencyObject
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int i = 0; i < count; i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);

			if (child is T match)
				found.Add(match);

			Collect(child, found);
		}
	}
}
