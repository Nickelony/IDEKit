using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Themes;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

/// <summary>
/// Covers the tabs of a document pane that stay as they are: the title is at the same pixel and the tab is as wide in every state, the keys of the padding
/// and the margin, and the slot at the end of the header that shows the close button, the pin or the dot of unsaved text.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockTabStabilityTests
{
	private static readonly FieldInfo s_isMouseOverKey =
		typeof(UIElement).GetField("IsMouseOverPropertyKey", BindingFlags.NonPublic | BindingFlags.Static)
		?? throw new InvalidOperationException("UIElement has no IsMouseOver key.");

	// The part of the slot that shows.
	public enum SlotContent
	{
		None,
		Dot,
		Pin,
		Close,

		// The pointer is over a tab that is not pinned: the slot belongs to the close button of the library, whose own trigger for the pointer
		// the test cannot raise, so the test pins only that no part of the adapter shows in it.
		Library,
	}

	[TestMethod]
	public async Task ATab_ByDefault_HasThePaddingOfTwelveZeroEightZeroAndNoMargin()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		foreach (TabItem tab in Find<TabItem>(scene.Manager))
		{
			Assert.AreEqual(new Thickness(left: 12, top: 0, right: 8, bottom: 0), tab.Padding);
			Assert.AreEqual(new Thickness(0), tab.Margin);
		}
	}

	[TestMethod]
	public async Task ThePaddingKeyAndTheMarginKey_OfAHost_ReachTheOpenTabs()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		double before = TitleOf(scene, "b").TranslatePoint(new Point(0, 0), TabOf(scene, "b")).X;

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabPadding] = new Thickness(left: 20, top: 3, right: 5, bottom: 3);
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabMargin] = new Thickness(left: 1, top: 2, right: 3, bottom: 4);

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		foreach (TabItem tab in Find<TabItem>(scene.Manager))
		{
			Assert.AreEqual(new Thickness(left: 20, top: 3, right: 5, bottom: 3), tab.Padding);
			Assert.AreEqual(new Thickness(left: 1, top: 2, right: 3, bottom: 4), tab.Margin);
		}

		Assert.AreEqual(before + 8.0, TitleOf(scene, "b").TranslatePoint(new Point(0, 0), TabOf(scene, "b")).X, 0.01, "The title moves in by the new padding.");
	}

	[TestMethod]
	[DataRow("selected")]
	[DataRow("selected and active")]
	[DataRow("hover")]
	[DataRow("unsaved")]
	[DataRow("pinned")]
	[DataRow("pinned and unsaved")]
	[DataRow("pinned and selected")]
	[DataRow("unsaved and hover")]
	public async Task AStateOfATab_LeavesItsTitleAtTheSamePixelAndItsSizeAsItWas(string state)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		TabItem tab = TabOf(scene, "b");
		TextBlock title = TitleOf(scene, "b");

		Assert.IsFalse(tab.IsSelected, "The baseline is a tab that is neither selected nor under the pointer.");

		Point titleBefore = title.TranslatePoint(new Point(0, 0), tab);
		Size tabBefore = new(tab.ActualWidth, tab.ActualHeight);

		ApplyState(scene, "b", state);

		scene.Window.UpdateLayout();

		tab = TabOf(scene, "b");
		title = TitleOf(scene, "b");

		Point titleAfter = title.TranslatePoint(new Point(0, 0), tab);

		Assert.AreEqual(titleBefore.X, titleAfter.X, 0.01, "The title stays at the same horizontal pixel of the tab in the state: " + state);
		Assert.AreEqual(titleBefore.Y, titleAfter.Y, 0.01, "The title stays at the same vertical pixel of the tab in the state: " + state);
		Assert.AreEqual(tabBefore.Width, tab.ActualWidth, 0.01, "The tab keeps its width in the state: " + state);
		Assert.AreEqual(tabBefore.Height, tab.ActualHeight, 0.01, "The tab keeps its height in the state: " + state);
	}

	[TestMethod]
	public async Task TheTabs_HaveTheSameTitleAndWidthWhetherTheyAreClosableOrPinned()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		scene.Layout.Pin(TabOfLayout(scene, "b"));
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		// The pin and the close button take the same slot, so what a tab adds to its title is the same.
		Assert.AreEqual(TabOf(scene, "a").ActualWidth - TitleOf(scene, "a").ActualWidth, TabOf(scene, "b").ActualWidth - TitleOf(scene, "b").ActualWidth, 0.01);
		Assert.AreEqual(TitleOf(scene, "a").TranslatePoint(new Point(0, 0), TabOf(scene, "a")).Y, TitleOf(scene, "b").TranslatePoint(new Point(0, 0), TabOf(scene, "b")).Y, 0.01);
	}

	[TestMethod]
	[DataRow(false, false, "normal", SlotContent.None)]
	[DataRow(false, false, "hover", SlotContent.Library)]
	[DataRow(false, false, "selected", SlotContent.Close)]
	[DataRow(false, true, "normal", SlotContent.Dot)]
	[DataRow(false, true, "hover", SlotContent.Library)]
	[DataRow(false, true, "selected", SlotContent.Close)]
	[DataRow(true, false, "normal", SlotContent.Pin)]
	[DataRow(true, false, "hover", SlotContent.Pin)]
	[DataRow(true, false, "selected", SlotContent.Pin)]
	[DataRow(true, true, "normal", SlotContent.Dot)]
	[DataRow(true, true, "hover", SlotContent.Pin)]
	[DataRow(true, true, "selected", SlotContent.Pin)]
	public async Task TheSlotOfATab_ShowsWhatTheStateOfTheTabSays(bool isPinned, bool isDirty, string pointer, SlotContent expected)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		if (isPinned)
			ApplyState(scene, "b", "pinned");

		if (isDirty)
			ApplyState(scene, "b", "unsaved");

		if (pointer != "normal")
			ApplyState(scene, "b", pointer);

		scene.Window.UpdateLayout();

		SlotContent shown = ShownIn(scene, "b");

		if (expected is SlotContent.Library)
			Assert.IsFalse(shown is SlotContent.Dot or SlotContent.Pin, "No part of the adapter shows under the close button.");
		else
			Assert.AreEqual(expected, shown);
	}

	[TestMethod]
	public async Task TheSlot_IsSixteenBySixteenAndTheDotIsAnEightPixelEllipseOfTheTitleColor()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		ApplyState(scene, "b", "unsaved");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		FrameworkElement slot = PartOf<FrameworkElement>(scene, "b", DocumentTabHeader.SlotName);
		var dot = PartOf<Ellipse>(scene, "b", DocumentTabHeader.DotName);

		Assert.AreEqual(16.0, slot.ActualWidth);
		Assert.AreEqual(16.0, slot.ActualHeight);
		Assert.AreEqual(8.0, dot.ActualWidth);
		Assert.AreEqual(8.0, dot.ActualHeight);
		Assert.AreSame(TabOf(scene, "b").Foreground, dot.Fill, "The dot takes the color that the tab gives its title.");
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TheCloseButtonOfTheLibrary_StandsOnTheSlotAndAddsNoWidthToTheTab(bool useVs2013Theme)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		if (useVs2013Theme)
			scene.Manager.Theme = new Vs2013DarkTheme();

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		LayoutDocumentTabItem header = HeaderOf(scene, "a");
		Button close = CloseButtonOf(header);
		FrameworkElement slot = PartOf<FrameworkElement>(scene, "a", DocumentTabHeader.SlotName);

		Assert.IsTrue(close.IsVisible, "The selected tab shows the close button.");
		Assert.AreEqual(16.0, close.ActualWidth);
		Assert.AreEqual(16.0, close.ActualHeight);

		Point closeCenter = close.TranslatePoint(new Point(8, 8), header);
		Point slotCenter = slot.TranslatePoint(new Point(8, 8), header);

		Assert.AreEqual(slotCenter.X, closeCenter.X, 0.5, "The close button covers the slot.");
		Assert.AreEqual(slotCenter.Y, closeCenter.Y, 0.5, "The close button covers the slot.");

		double selectedWidth = TabOf(scene, "a").ActualWidth;

		scene.Layout.Activate(TabOfLayout(scene, "b"));
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.IsFalse(CloseButtonOf(HeaderOf(scene, "a")).IsVisible, "The unselected tab hides the close button again.");

		// The theme of Visual Studio pads the header of its selected tab differently, which is the theme's own change of width.
		if (!useVs2013Theme)
			Assert.AreEqual(selectedWidth, TabOf(scene, "a").ActualWidth, 0.01, "The close button adds no width of its own.");
	}

	[TestMethod]
	public async Task AChangeOfTheTheme_PutsTheCloseButtonOnTheSlotAgain()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		double width = TabOf(scene, "a").ActualWidth;

		scene.Manager.Theme = new Vs2013DarkTheme();

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.AreEqual(16.0, CloseButtonOf(HeaderOf(scene, "a")).ActualWidth);

		scene.Manager.Theme = new GenericTheme();

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.AreEqual(16.0, CloseButtonOf(HeaderOf(scene, "a")).ActualWidth);
		Assert.AreEqual(width, TabOf(scene, "a").ActualWidth, 0.01);
	}

	private static AvalonDockTestHost OpenTabs()
	{
		var scene = new AvalonDockTestHost();

		// The last tab opened is the selected one, so "b" is a tab at rest and "a" is the selected tab.
		_ = scene.Open("b");
		_ = scene.Open("a");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		return scene;
	}

	private static void ApplyState(AvalonDockTestHost scene, string name, string state)
	{
		EditorTab tab = TabOfLayout(scene, name);

		foreach (string part in state.Split(" and "))
		{
			switch (part)
			{
				case "selected":
					scene.Layout.Activate(tab);
					break;

				case "active":
					scene.DocumentOf(name).IsActive = true;
					break;

				case "unsaved":
					_ = scene.Dirty.Add(tab);
					scene.Presenter.Refresh();
					break;

				case "pinned":
					scene.Layout.Pin(tab);
					break;

				case "hover":
					SetHover(HeaderOf(scene, name), isHovered: true);
					SetHover(TabOf(scene, name), isHovered: true);
					continue;

				default:
					throw new ArgumentException("Unknown state " + part, nameof(state));
			}

			AvalonDockTestHost.Settle();
		}
	}

	// The pointer cannot be moved over a tab of a test, so the state that the pointer sets is set directly, on the tab and on the header of the library.
	// A turn of the dispatcher puts the real pointer back, so a test lays out after it and runs nothing else.
	private static void SetHover(UIElement element, bool isHovered) => element.SetValue((DependencyPropertyKey)s_isMouseOverKey.GetValue(null)!, isHovered);

	private static SlotContent ShownIn(AvalonDockTestHost scene, string name)
	{
		if (IsShown(PartOf<FrameworkElement>(scene, name, DocumentTabHeader.PinName)))
			return SlotContent.Pin;

		if (IsShown(PartOf<FrameworkElement>(scene, name, DocumentTabHeader.DotName)))
			return SlotContent.Dot;

		return IsShown(CloseButtonOf(HeaderOf(scene, name))) ? SlotContent.Close : SlotContent.None;
	}

	private static bool IsShown(FrameworkElement element) => element.IsVisible && element.ActualWidth > 0;

	private static EditorTab TabOfLayout(AvalonDockTestHost scene, string name) => scene.Layout.Groups.SelectMany(static group => group.Tabs).Single(tab => (string)tab.Tag! == name);

	private static TabItem TabOf(AvalonDockTestHost scene, string name) =>
		Find<TabItem>(scene.Manager).First(tab => tab.DataContext is LayoutDocument document && document.Title == name);

	private static LayoutDocumentTabItem HeaderOf(AvalonDockTestHost scene, string name) =>
		Find<LayoutDocumentTabItem>(scene.Manager).First(candidate => candidate.Model == scene.DocumentOf(name));

	private static TextBlock TitleOf(AvalonDockTestHost scene, string name) => Find<TextBlock>(HeaderOf(scene, name)).First(text => text.Text == name);

	private static T PartOf<T>(AvalonDockTestHost scene, string name, string automationId)
		where T : FrameworkElement
	{
		return Find<T>(HeaderOf(scene, name)).First(element => AutomationProperties.GetAutomationId(element) == automationId);
	}

	private static Button CloseButtonOf(DependencyObject header) => Find<Button>(header).First(static button => button.Name == DocumentTabHeader.CloseButtonName);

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
