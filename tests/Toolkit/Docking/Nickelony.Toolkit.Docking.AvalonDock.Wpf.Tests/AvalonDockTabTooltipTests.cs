using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Themes;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

/// <summary>
/// Covers the tooltip of the tab of a document: the hook reaches the document and the tab item, a refresh updates it, a missing hook leaves none,
/// and the pin and the close button keep their own.
/// </summary>
/// <remarks>
/// No test moves the pointer. The tooltip that a pointer over a part shows is the ToolTip property of the nearest element at or above the part that has
/// one, which the tests read from the tree.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockTabTooltipTests
{
	[TestMethod]
	[DataRow("Generic")]
	[DataRow("Vs2013Dark")]
	public async Task TheTooltipThatTheHostAnswers_ReachesTheDocumentAndTheTabItem(string theme)
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Tooltips[a] = @"C:\project\one\a.txt";
		scene.Icons[a] = NewIcon();

		SetTheme(scene, theme);
		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Assert.AreEqual(@"C:\project\one\a.txt", scene.DocumentOf("a").ToolTip);
		Assert.AreEqual(@"C:\project\one\a.txt", TabOf(scene, "a").ToolTip);
		Assert.AreEqual(@"C:\project\one\a.txt", ShownTooltip(TitleOf(scene, "a")), "The pointer over the title shows the tooltip of the tab.");
		Assert.AreEqual(@"C:\project\one\a.txt", ShownTooltip(PartOf<Image>(scene, "a", DocumentTabHeader.IconName)), "The pointer over the icon shows it too.");
		Assert.IsNull(TabOf(scene, "b").ToolTip, "A tab that the host answers no tooltip for shows none.");
		Assert.IsNull(ShownTooltip(TitleOf(scene, "b")));
	}

	// A theme whose tab container style has no tooltip binding, as the theme of an application may be: the tab shows the tooltip of the host all the same.
	[TestMethod]
	public async Task AThemeWithoutATooltipBindingOnItsTabs_StillShowsTheTooltipOfTheHost()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Tooltips[a] = "path a";

		UseBareTabStyle(scene);

		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Assert.AreEqual("path a", scene.DocumentOf("a").ToolTip);
		Assert.AreEqual("path a", TabOf(scene, "a").ToolTip);
		Assert.AreEqual("path a", ShownTooltip(TitleOf(scene, "a")));
		Assert.IsNull(TabOf(scene, "b").ToolTip);
	}

	// With no hook the presenter adds no binding of its own, so a theme that leaves the tooltip of its tabs unbound keeps them without one.
	[TestMethod]
	public async Task WithNoHook_ThePresenterAddsNoTooltipBindingToTheTabs()
	{
		await using var scene = new AvalonDockTestHost(hasTooltipHook: false);

		_ = scene.Open("a");
		_ = scene.Open("b");

		scene.DocumentOf("a").ToolTip = "host tooltip";

		UseBareTabStyle(scene);

		Assert.AreEqual("host tooltip", scene.DocumentOf("a").ToolTip);
		Assert.IsNull(TabOf(scene, "a").ToolTip);
	}

	[TestMethod]
	public async Task ATooltipOfRichContent_ReachesTheTabItemAsGiven()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		var rich = new ToolTip { Content = new TextBlock { Text = @"C:\project\one\a.txt" } };

		scene.Tooltips[a] = rich;
		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Assert.AreSame(rich, scene.DocumentOf("a").ToolTip);
		Assert.AreSame(rich, TabOf(scene, "a").ToolTip);
	}

	[TestMethod]
	public async Task ARefresh_UpdatesTheTooltip_AndAnEmptyAnswerRemovesIt()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.IsNull(TabOf(scene, "a").ToolTip);

		scene.Tooltips[a] = "first";
		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Assert.AreEqual("first", TabOf(scene, "a").ToolTip);

		scene.Tooltips[a] = "second";
		scene.Presenter.Refresh();

		Assert.AreEqual("second", TabOf(scene, "a").ToolTip);

		_ = scene.Tooltips.Remove(a);
		scene.Presenter.Refresh();

		Assert.IsNull(scene.DocumentOf("a").ToolTip);
		Assert.IsNull(TabOf(scene, "a").ToolTip);
	}

	[TestMethod]
	public async Task ANullHook_LeavesTheDocumentAndTheTabWithoutATooltip()
	{
		await using var scene = new AvalonDockTestHost(hasTooltipHook: false);

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Tooltips[a] = "ignored";
		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Assert.IsNull(scene.DocumentOf("a").ToolTip);
		Assert.IsNull(TabOf(scene, "a").ToolTip);
		Assert.IsNull(ShownTooltip(TitleOf(scene, "a")));
	}

	[TestMethod]
	public async Task ATooltipThatTheHostSetsItself_SurvivesARefreshAndALayoutApply_WhenNoHookIsGiven()
	{
		await using var scene = new AvalonDockTestHost(hasTooltipHook: false);

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.DocumentOf("a").ToolTip = "host tooltip";

		scene.Presenter.Refresh();

		Assert.AreEqual("host tooltip", scene.DocumentOf("a").ToolTip, "A refresh leaves it.");

		// A new tab and a float each apply the layout to every tab.
		_ = scene.Open("c");
		_ = scene.Layout.Float(a, new WindowBounds(X: 140, Y: 160, Width: 640, Height: 480));

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.AreEqual("host tooltip", scene.DocumentOf("a").ToolTip, "A layout apply leaves it.");
		Assert.IsNull(scene.DocumentOf("b").ToolTip);
	}

	[TestMethod]
	[DataRow("Generic")]
	[DataRow("Vs2013Dark")]
	public async Task ThePinAndTheCloseButton_KeepTheirOwnTooltips_UnderATabTooltip(string theme)
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Tooltips[a] = "path a";
		scene.Tooltips[b] = "path b";

		SetTheme(scene, theme);
		scene.Layout.Pin(a);
		scene.Presenter.Refresh();
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Button pin = PartOf<Button>(scene, "a", DocumentTabHeader.PinName);
		Button close = PartOf<Button>(scene, "b", DocumentTabHeader.CloseName);

		Assert.AreEqual("path a", TabOf(scene, "a").ToolTip);
		Assert.AreEqual("path b", TabOf(scene, "b").ToolTip);

		Assert.AreEqual(EditorAvalonDockPresenterOptions.Default.UnpinLabel, pin.ToolTip);
		Assert.AreEqual(EditorAvalonDockPresenterOptions.Default.UnpinLabel, ShownTooltip(pin), "The pointer over the pin shows the tooltip of the pin, not the tab's.");

		Assert.AreEqual(global::AvalonDock.Properties.Resources.Document_Close, close.ToolTip);
		Assert.AreEqual(global::AvalonDock.Properties.Resources.Document_Close, ShownTooltip(close), "The pointer over the close button shows its tooltip, not the tab's.");
	}

	[TestMethod]
	public async Task ANullCloseLabel_LetsTheTabTooltipShowOverTheCloseButton()
	{
		await using var scene = new AvalonDockTestHost(options: new EditorAvalonDockPresenterOptions { CloseLabel = null });

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Tooltips[a] = "path a";
		scene.Presenter.Refresh();
		scene.Window.UpdateLayout();

		Button close = PartOf<Button>(scene, "a", DocumentTabHeader.CloseName);

		Assert.IsNull(close.ToolTip);
		Assert.AreEqual("path a", ShownTooltip(close));
	}

	[TestMethod]
	public async Task TheTooltip_FollowsTheTabIntoAFloatingWindow()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Tooltips[a] = "path a";
		scene.Presenter.Refresh();

		_ = scene.Layout.Float(a, new WindowBounds(X: 140, Y: 160, Width: 640, Height: 480));

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		scene.Presenter.Refresh();

		TabItem floatingTab = FloatingTabOf(scene, "a");

		Assert.AreEqual("path a", floatingTab.ToolTip);

		scene.Tooltips[a] = "path a, renamed";
		scene.Presenter.Refresh();

		Assert.AreEqual("path a, renamed", floatingTab.ToolTip);
	}

	// The tab item of a document that sits in the floating window of the library, which has a root of its own.
	private static TabItem FloatingTabOf(AvalonDockTestHost scene, string name)
	{
		LayoutFloatingWindowControl floating = Assert.ContainsSingle(scene.Manager.FloatingWindows);
		HwndHost contentHost = Find<HwndHost>(floating).Single();

		var floatingRoot = (FrameworkElement)HwndSource.FromHwnd(contentHost.Handle).RootVisual;

		return Find<TabItem>(floatingRoot).Single(tab => tab.DataContext is LayoutDocument document && document.Title == name);
	}

	private static BitmapSource NewIcon()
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

	// Gives the manager the pane style of a theme that sets the container of a tab with a selection binding and nothing else, and lets the presenter
	// patch it as it does after a theme change.
	private static void UseBareTabStyle(AvalonDockTestHost scene)
	{
		var container = new Style(typeof(TabItem));

		container.Setters.Add(new Setter(Selector.IsSelectedProperty, new Binding(nameof(LayoutContent.IsSelected)) { Mode = BindingMode.TwoWay }));

		var item = new FrameworkElementFactory(typeof(LayoutDocumentTabItem));

		item.SetBinding(LayoutDocumentTabItem.ModelProperty, new Binding());

		var bare = new Style(typeof(LayoutDocumentPaneControl));

		bare.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, container));
		bare.Setters.Add(new Setter(ItemsControl.ItemTemplateProperty, new DataTemplate { VisualTree = item }));

		scene.Manager.DocumentPaneControlStyle = bare;

		scene.Presenter.ApplyPaneStyle();

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();
	}

	// What a pointer over the part shows: the tooltip of the nearest element at or above it that has one.
	private static object? ShownTooltip(DependencyObject part)
	{
		for (DependencyObject? current = part; current is not null; current = VisualTreeHelper.GetParent(current))
		{
			if (current is FrameworkElement { ToolTip: { } tooltip })
				return tooltip;
		}

		return null;
	}

	private static void SetTheme(AvalonDockTestHost scene, string theme)
	{
		scene.Manager.Theme = theme == "Vs2013Dark" ? new Vs2013DarkTheme() : new GenericTheme();

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();
	}

	private static TabItem TabOf(AvalonDockTestHost scene, string name) => Find<TabItem>(scene.Manager).First(tab => tab.DataContext is LayoutDocument document && document.Title == name);

	private static LayoutDocumentTabItem HeaderOf(AvalonDockTestHost scene, string name) => Find<LayoutDocumentTabItem>(scene.Manager).First(candidate => candidate.Model == scene.DocumentOf(name));

	private static TextBlock TitleOf(AvalonDockTestHost scene, string name) => Find<TextBlock>(HeaderOf(scene, name)).First(text => text.Text == name);

	private static T PartOf<T>(AvalonDockTestHost scene, string name, string automationId)
		where T : FrameworkElement
	{
		return Find<T>(HeaderOf(scene, name)).First(element => AutomationProperties.GetAutomationId(element) == automationId);
	}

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
