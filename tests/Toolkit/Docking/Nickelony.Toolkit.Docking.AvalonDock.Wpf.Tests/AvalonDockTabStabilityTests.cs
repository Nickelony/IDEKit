using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Themes;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

/// <summary>
/// Covers the tabs of a document pane that stay as they are: the title is at the same pixel and the tab is as wide in every state of every theme, the keys
/// of the padding, the margin and the close glyph, the slot at the end of the header that shows the close button, the pin or the dot of unsaved text, and
/// the header item that covers the whole tab.
/// </summary>
/// <remarks>
/// A test that forces the pointer state of a tab needs the real pointer to be away from the shown window, because a turn of the dispatcher puts the real
/// pointer state back. The host window opens off the screen, so no real pointer can be over it.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockTabStabilityTests
{
	private static readonly FieldInfo s_isMouseOverKey = FindKey(typeof(UIElement), "IsMouseOverPropertyKey");

	private static readonly FieldInfo s_isKeyboardFocusedKey = FindKey(typeof(UIElement), "IsKeyboardFocusedPropertyKey");

	private static readonly FieldInfo s_isPressedKey = FindKey(typeof(ButtonBase), "IsPressedPropertyKey");

	// The least contrast of the dot against the background of its tab: 3:1, which WCAG 2.2 asks of graphical objects (1.4.11). The bundled dictionaries give
	// more than 9:1 in the library theme; the Classic dictionary follows the system colors, so the hover pair is the one that the accent color of the
	// machine decides.
	private const double MinimumDotContrast = 3.0;

	// The part of the slot that shows.
	public enum SlotContent
	{
		None,
		Dot,
		Pin,
		Close,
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

		double after = TitleOf(scene, "b").TranslatePoint(new Point(0, 0), TabOf(scene, "b")).X;

		Assert.AreEqual(expected: before + 8.0, actual: after, delta: 0.01, message: "The title moves in by the new padding.");
	}

	[TestMethod]
	public async Task TheCloseGeometryKey_OfAHost_ReachesTheOpenTabs()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		var geometry = Geometry.Parse("M2,2 L14,14");

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabCloseGeometry] = geometry;

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.AreSame(geometry, Find<Path>(CloseOf(scene, "a")).Single().Data);
	}

	[TestMethod]
	[DataRow("Generic", "selected")]
	[DataRow("Generic", "selected and active")]
	[DataRow("Generic", "unsaved")]
	[DataRow("Generic", "pinned")]
	[DataRow("Generic", "pinned and unsaved")]
	[DataRow("Generic", "pinned and selected")]
	[DataRow("Generic", "hover")]
	[DataRow("Generic", "unsaved and hover")]
	[DataRow("Vs2013Light", "selected")]
	[DataRow("Vs2013Light", "selected and active")]
	[DataRow("Vs2013Light", "unsaved")]
	[DataRow("Vs2013Light", "pinned and selected")]
	[DataRow("Vs2013Light", "unsaved and hover")]
	[DataRow("Vs2013Dark", "selected")]
	[DataRow("Vs2013Dark", "selected and active")]
	[DataRow("Vs2013Dark", "unsaved")]
	[DataRow("Vs2013Dark", "pinned")]
	[DataRow("Vs2013Dark", "pinned and unsaved")]
	[DataRow("Vs2013Dark", "pinned and selected")]
	[DataRow("Vs2013Dark", "hover")]
	[DataRow("Vs2013Dark", "unsaved and hover")]
	[DataRow("Vs2013Blue", "selected")]
	[DataRow("Vs2013Blue", "selected and active")]
	[DataRow("Vs2013Blue", "unsaved")]
	[DataRow("Vs2013Blue", "pinned and selected")]
	[DataRow("Vs2013Blue", "unsaved and hover")]
	public async Task AStateOfATab_LeavesItsTitleAtTheSamePixelAndItsSizeAsItWas_InEveryTheme(string theme, string state)
	{
		await using AvalonDockTestHost scene = OpenTabs(theme);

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

		Assert.AreEqual(expected: titleBefore.X, actual: titleAfter.X, delta: 0.01, message: "The title stays at the same horizontal pixel of the tab in the state: " + state);
		Assert.AreEqual(expected: titleBefore.Y, actual: titleAfter.Y, delta: 0.01, message: "The title stays at the same vertical pixel of the tab in the state: " + state);
		Assert.AreEqual(expected: tabBefore.Width, actual: tab.ActualWidth, delta: 0.01, message: "The tab keeps its width in the state: " + state);
		Assert.AreEqual(expected: tabBefore.Height, actual: tab.ActualHeight, delta: 0.01, message: "The tab keeps its height in the state: " + state);
	}

	[TestMethod]
	[DataRow("Generic")]
	[DataRow("Vs2013Dark")]
	public async Task TheTabs_HaveTheSameTitleAndWidthWhetherTheyAreClosableOrPinned(string theme)
	{
		await using AvalonDockTestHost scene = OpenTabs(theme);

		scene.Layout.Pin(TabOfLayout(scene, "b"));
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		double extraOfA = TabOf(scene, "a").ActualWidth - TitleOf(scene, "a").ActualWidth;
		double extraOfB = TabOf(scene, "b").ActualWidth - TitleOf(scene, "b").ActualWidth;
		double titleYOfA = TitleOf(scene, "a").TranslatePoint(new Point(0, 0), TabOf(scene, "a")).Y;
		double titleYOfB = TitleOf(scene, "b").TranslatePoint(new Point(0, 0), TabOf(scene, "b")).Y;

		// The pin and the close button take the same slot, so what a tab adds to its title is the same.
		Assert.AreEqual(extraOfA, extraOfB, delta: 0.01);
		Assert.AreEqual(titleYOfA, titleYOfB, delta: 0.01);
	}

	[TestMethod]
	[DataRow(false, false, true, "away", SlotContent.Close)]
	[DataRow(false, false, true, "tab", SlotContent.Close)]
	[DataRow(false, false, true, "slot", SlotContent.Close)]
	[DataRow(false, false, false, "away", SlotContent.None)]
	[DataRow(false, false, false, "tab", SlotContent.Close)]
	[DataRow(false, false, false, "slot", SlotContent.Close)]
	[DataRow(false, true, true, "away", SlotContent.Dot)]
	[DataRow(false, true, true, "tab", SlotContent.Dot)]
	[DataRow(false, true, true, "slot", SlotContent.Close)]
	[DataRow(false, true, false, "away", SlotContent.Dot)]
	[DataRow(false, true, false, "tab", SlotContent.Dot)]
	[DataRow(false, true, false, "slot", SlotContent.Close)]
	[DataRow(true, true, true, "away", SlotContent.Dot)]
	[DataRow(true, true, true, "tab", SlotContent.Dot)]
	[DataRow(true, true, true, "slot", SlotContent.Pin)]
	[DataRow(true, true, false, "away", SlotContent.Dot)]
	[DataRow(true, true, false, "tab", SlotContent.Dot)]
	[DataRow(true, true, false, "slot", SlotContent.Pin)]
	[DataRow(true, false, true, "away", SlotContent.Pin)]
	[DataRow(true, false, true, "tab", SlotContent.Pin)]
	[DataRow(true, false, true, "slot", SlotContent.Pin)]
	[DataRow(true, false, false, "away", SlotContent.Pin)]
	[DataRow(true, false, false, "tab", SlotContent.Pin)]
	[DataRow(true, false, false, "slot", SlotContent.Pin)]
	public async Task TheSlotOfATab_ShowsWhatTheStateOfTheTabAndThePointerSay(
		bool isPinned,
		bool isDirty,
		bool isSelected,
		string pointer,
		SlotContent expected
	)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		if (isPinned)
			ApplyState(scene, "b", "pinned");

		if (isDirty)
			ApplyState(scene, "b", "unsaved");

		if (isSelected)
			ApplyState(scene, "b", "selected");

		// The pointer is the last step of a state: away from the tab, on the tab but not on the slot, or on the slot, which is on the tab.
		if (pointer != "away")
			ApplyState(scene, "b", pointer == "slot" ? "slot hover" : "hover");

		scene.Window.UpdateLayout();

		Assert.AreEqual(isSelected, TabOf(scene, "b").IsSelected);
		Assert.AreEqual(expected, ShownIn(scene, "b"));
		Assert.AreEqual(expected is SlotContent.None ? 0 : 1, ShownCount(scene, "b"), "One part of the slot shows at a time.");

		AssertPartsTakeNoPointerUnlessShown(scene, "b");
	}

	[TestMethod]
	public async Task ThePartsOfTheSlot_AreDirectChildrenOfTheSlot_WhichIsTheNearestGridThatTheirStylesBindTo()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		FrameworkElement slot = PartOf<FrameworkElement>(scene, "a", DocumentTabHeader.SlotName);

		foreach (string id in new[] { DocumentTabHeader.DotName, DocumentTabHeader.CloseName, DocumentTabHeader.PinName })
		{
			FrameworkElement part = PartOf<FrameworkElement>(scene, "a", id);

			Assert.AreSame(slot, VisualTreeHelper.GetParent(part), id + " is a direct child of the slot.");

			// The styles of the parts bind to the nearest Grid above them, which must be the slot.
			DependencyObject? grid = part;

			do
			{
				grid = VisualTreeHelper.GetParent(grid);
			}
			while (grid is not null and not Grid);

			Assert.AreSame(slot, grid, "The nearest Grid above " + id + " is the slot.");
		}
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ThePointerOverTheSlotAlone_TurnsTheDotOfAnUnsavedTabIntoTheCloseButtonOrThePin(bool isPinned)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		if (isPinned)
			ApplyState(scene, "b", "pinned");

		ApplyState(scene, "b", "unsaved");
		SetHover(PartOf<FrameworkElement>(scene, "b", DocumentTabHeader.SlotName), isHovered: true);

		scene.Window.UpdateLayout();

		Assert.AreEqual(isPinned ? SlotContent.Pin : SlotContent.Close, ShownIn(scene, "b"));
	}

	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	public async Task KeyboardFocusOnTheTab_NeverChangesTheSlot(bool isPinned, bool isSelected)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		if (isPinned)
			ApplyState(scene, "b", "pinned");

		ApplyState(scene, "b", "unsaved");

		if (isSelected)
			ApplyState(scene, "b", "selected");

		TabItem tab = TabOf(scene, "b");

		SetKeyboardFocus(tab);

		scene.Window.UpdateLayout();

		Assert.IsTrue((bool)tab.GetValue(UIElement.IsKeyboardFocusedProperty), "Triggers read the property, which holds the focus.");
		Assert.IsFalse(tab.IsMouseOver);
		Assert.AreEqual(SlotContent.Dot, ShownIn(scene, "b"), "Focus is not hover: the dot stays.");
		Assert.AreEqual(1, ShownCount(scene, "b"));
	}

	[TestMethod]
	public async Task TheButtonsOfTheSlot_TakeNoKeyboardFocus_SoTheFocusNeverShowsThemInPlaceOfTheDot()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		ApplyState(scene, "b", "pinned and unsaved");

		scene.Window.UpdateLayout();

		foreach (Button button in new[] { CloseOf(scene, "b"), PartOf<Button>(scene, "b", DocumentTabHeader.PinName) })
		{
			Assert.IsFalse(button.Focusable, AutomationProperties.GetAutomationId(button) + " takes no focus from the editor.");
			Assert.IsFalse(button.Focus());
			Assert.IsFalse(button.IsKeyboardFocused);
		}

		Assert.AreEqual(SlotContent.Dot, ShownIn(scene, "b"));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task WhileTheDotShows_TheCloseButtonOfTheTabStaysInTheTreeAndAutomationCanInvokeIt(bool isSelected)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		EditorTab b = TabOfLayout(scene, "b");

		ApplyState(scene, "b", "unsaved");

		if (isSelected)
			ApplyState(scene, "b", "selected");

		scene.Window.UpdateLayout();

		Button close = CloseOf(scene, "b");

		Assert.AreEqual(SlotContent.Dot, ShownIn(scene, "b"));
		Assert.IsTrue(close.IsVisible, "The close button is hidden by its opacity and keeps its place in the tree.");
		Assert.AreEqual(0.0, close.Opacity);
		Assert.IsFalse(close.IsHitTestVisible, "The pointer reaches the slot and not the hidden button.");

		var peer = new ButtonAutomationPeer(close);

		Assert.IsTrue(peer.IsEnabled());
		Assert.IsNotNull(peer.GetPattern(PatternInterface.Invoke));

		((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(b.IsOpen, "Invoke closes the unsaved tab through the closer, which the host asks about the unsaved text.");
	}

	[TestMethod]
	[DataRow("light")]
	[DataRow("dark")]
	[DataRow("classic")]
	public async Task TheDot_FollowsTheForegroundOfTheStateOfTheTab_AndKeepsTheContrastOfTextAgainstItsBackground(string dictionary)
	{
		await using AvalonDockTestHost scene = OpenTabs();

		string? source = dictionary switch
		{
			"dark" => EditorAvalonDockResourceKeys.DarkThemeUri.ToString(),
			"classic" => "pack://application:,,,/Nickelony.Toolkit.Docking.AvalonDock.Wpf;component/Themes/Classic.xaml",
			_ => null,
		};

		if (source is not null)
			scene.Window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source) });

		ApplyState(scene, "a", "unsaved");
		ApplyState(scene, "b", "unsaved");

		scene.Window.UpdateLayout();

		// The selected tab, the tab at rest and the tab under the pointer, with and without the active document.
		foreach ((string name, string state) in new[] { ("a", "selected"), ("a", "selected and active"), ("b", "normal"), ("b", "hover") })
		{
			if (state != "normal")
				ApplyState(scene, name, state);

			scene.Window.UpdateLayout();

			TabItem tab = TabOf(scene, name);
			var dot = PartOf<Ellipse>(scene, name, DocumentTabHeader.DotName);

			var background = (Border)tab.Template.FindName("Bd", tab);

			Assert.IsTrue(IsShown(dot), "The dot shows in the state " + state + " of " + name + ".");
			Assert.AreSame(tab.Foreground, dot.Fill, "The dot is drawn in the foreground of the state: " + state);

			double contrast = ContrastRatio(((SolidColorBrush)dot.Fill).Color, ((SolidColorBrush)background.Background).Color);

			Assert.IsGreaterThanOrEqualTo(MinimumDotContrast, contrast, dictionary + ", " + state + ": " + contrast.ToString("0.00", CultureInfo.InvariantCulture));
		}
	}

	[TestMethod]
	public async Task TheSlot_IsSixteenBySixteenAndTheDotIsAnEightPixelEllipseOfTheTitleColor()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		ApplyState(scene, "b", "unsaved");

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
	[DataRow("Generic")]
	[DataRow("Vs2013Light")]
	[DataRow("Vs2013Dark")]
	[DataRow("Vs2013Blue")]
	public async Task TheCloseButton_IsTheAdaptersOwnAndFillsTheSlotInEveryTheme(string theme)
	{
		await using AvalonDockTestHost scene = OpenTabs(theme);

		Button close = CloseOf(scene, "a");
		FrameworkElement slot = PartOf<FrameworkElement>(scene, "a", DocumentTabHeader.SlotName);

		Assert.IsTrue(close.IsVisible, "The selected tab shows the close button.");
		Assert.AreSame(slot, VisualTreeHelper.GetParent(close), "The close button is a child of the slot.");
		Assert.AreEqual(16.0, close.ActualWidth);
		Assert.AreEqual(16.0, close.ActualHeight);
		Assert.AreEqual(new Point(0, 0), close.TranslatePoint(new Point(0, 0), slot));
		Assert.IsEmpty(Find<Button>(HeaderOf(scene, "a")).Where(static button => button.Name == "DocumentCloseButton"), "The theme's own close button is not drawn.");
	}

	[TestMethod]
	public async Task TheCloseButton_ByDefault_TakesTheCloseThatAvalonDockLocalizes()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		Button close = CloseOf(scene, "a");

		Assert.AreEqual(global::AvalonDock.Properties.Resources.Document_Close, EditorAvalonDockPresenterOptions.Default.CloseLabel);
		Assert.AreEqual(global::AvalonDock.Properties.Resources.Document_Close, close.ToolTip);
		Assert.AreEqual(global::AvalonDock.Properties.Resources.Document_Close, AutomationProperties.GetName(close));
	}

	[TestMethod]
	public async Task TheCloseButton_TakesItsTooltipAndItsNameFromTheOptionsOfTheHost()
	{
		await using var scene = new AvalonDockTestHost(options: new EditorAvalonDockPresenterOptions { CloseLabel = "Schliessen" });

		_ = scene.Open("b");
		_ = scene.Open("a");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Button close = CloseOf(scene, "a");

		Assert.AreEqual("Schliessen", close.ToolTip);
		Assert.AreEqual("Schliessen", AutomationProperties.GetName(close));
	}

	[TestMethod]
	public async Task ANullCloseLabel_GivesTheCloseButtonNeitherATooltipNorAName()
	{
		await using var scene = new AvalonDockTestHost(options: new EditorAvalonDockPresenterOptions { CloseLabel = null });

		_ = scene.Open("b");
		_ = scene.Open("a");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Button close = CloseOf(scene, "a");

		Assert.IsNull(close.ToolTip);
		Assert.AreEqual(string.Empty, AutomationProperties.GetName(close));
	}

	[TestMethod]
	public async Task AClickOnTheCloseButton_ClosesTheTabThroughTheCloser_AndAPinnedTabHasNoSuchButtonToClick()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		EditorTab a = TabOfLayout(scene, "a");
		EditorTab b = TabOfLayout(scene, "b");

		scene.Layout.Pin(b);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.IsNotNull(CloseOf(scene, "b").Command, "The button runs the close command of the library.");
		Assert.IsFalse(CloseOf(scene, "b").Command.CanExecute(null), "The close command of a pinned tab cannot run.");

		((IInvokeProvider)new ButtonAutomationPeer(CloseOf(scene, "a")).GetPattern(PatternInterface.Invoke)!).Invoke();

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(a.IsOpen, "The click closes the tab.");
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	[DataRow("Generic")]
	[DataRow("Vs2013Light")]
	[DataRow("Vs2013Dark")]
	[DataRow("Vs2013Blue")]
	public async Task EveryPointOfATab_IsTheAreaOfTheHeaderItemOfTheLibrary(string theme)
	{
		await using AvalonDockTestHost scene = OpenTabs(theme);

		TabItem tab = TabOf(scene, "b");

		Point[] points =
		[
			new(2, tab.ActualHeight / 2),
			new(4, tab.ActualHeight / 2),
			new(tab.ActualWidth - 2, tab.ActualHeight / 2),
			new(tab.ActualWidth / 2, 1),
			new(tab.ActualWidth / 2, tab.ActualHeight - 1),
		];

		foreach (Point point in points)
		{
			DependencyObject? hit = VisualTreeHelper.HitTest(tab, point)?.VisualHit;

			Assert.IsNotNull(hit, "Nothing at " + point);
			Assert.IsNotNull(HeaderItemAbove(hit), "The point " + point + " of the tab is outside the header item of the library.");
		}
	}

	[TestMethod]
	[DataRow("Generic")]
	[DataRow("Vs2013Dark")]
	public async Task AMiddleClickAndARightClickInThePaddingOfATab_DoWhatTheyDoOnTheTitle(string theme)
	{
		await using AvalonDockTestHost scene = OpenTabs(theme);

		TabItem tab = TabOf(scene, "b");
		DependencyObject band = VisualTreeHelper.HitTest(tab, new Point(4, tab.ActualHeight / 2))!.VisualHit;

		RightPress((UIElement)band);

		Assert.IsTrue(scene.MenuTabs.Contains(TabOfLayout(scene, "b")), "The host is asked for the menu of the tab.");

		MiddleClick((UIElement)band);

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(scene.Layout.Groups.SelectMany(static group => group.Tabs).Any(tab => (string)tab.Tag! == "b"), "The middle click closes the tab.");
	}

	[TestMethod]
	public async Task TheCloseBackgroundKeys_ByDefault_AreTheTranslucentTintsOfTheLightDictionary()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		Button close = CloseOf(scene, "a");

		Assert.AreEqual(Colors.Transparent, ChromeOf(close).Background.GetValueOrDefault(Colors.Transparent));

		SetHover(close, isHovered: true);

		Assert.AreEqual(Color.FromArgb(0x1F, 0, 0, 0), ChromeOf(close).Background.GetValueOrDefault(Colors.Transparent));
		Assert.AreEqual(new CornerRadius(3), ChromeOf(close).Border.CornerRadius);

		SetPressed(close, isPressed: true);

		Assert.AreEqual(Color.FromArgb(0x33, 0, 0, 0), ChromeOf(close).Background.GetValueOrDefault(Colors.Transparent));
	}

	[TestMethod]
	public async Task TheCloseBackgroundKeys_OfAHost_ReachTheCloseButtonAndThePin()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		var hover = new SolidColorBrush(Color.FromRgb(0x10, 0x20, 0x30));
		var pressed = new SolidColorBrush(Color.FromRgb(0x40, 0x50, 0x60));

		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabCloseBackgroundHover] = hover;
		scene.Window.Resources[EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabCloseBackgroundPressed] = pressed;

		ApplyState(scene, "b", "pinned");
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		foreach (Button button in new[] { CloseOf(scene, "a"), PartOf<Button>(scene, "b", DocumentTabHeader.PinName) })
		{
			SetHover(button, isHovered: true);

			Assert.AreSame(hover, ChromeOf(button).Border.Background, "The hover background of the key reaches " + AutomationProperties.GetAutomationId(button));

			SetPressed(button, isPressed: true);

			Assert.AreSame(pressed, ChromeOf(button).Border.Background, "The pressed background of the key reaches " + AutomationProperties.GetAutomationId(button));
		}
	}

	[TestMethod]
	public async Task AFloatingPane_UsesTheAdaptersTabItem_AndAToolPanelKeepsTheItemOfTheTheme()
	{
		await using AvalonDockTestHost scene = OpenTabs("Vs2013Dark");

		scene.Presenter.AddPanel(new DockedPanel { Id = "explorer", Title = "explorer", Content = new TextBlock { Text = "explorer" }, Side = DockedPanelSide.Left });

		scene.Presenter.AddPanel(
			new DockedPanel
			{
				Id = "outline",
				Title = "outline",
				Content = new TextBlock { Text = "outline" },
				Side = DockedPanelSide.Left,
				AnchorId = "explorer",
				Relation = DockedPanelRelationKind.TabbedWith,
			}
		);

		_ = scene.Layout.Float(TabOfLayout(scene, "b"), new WindowBounds(X: 140, Y: 160, Width: 640, Height: 480));

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		LayoutFloatingWindowControl floating = Assert.ContainsSingle(scene.Manager.FloatingWindows);
		HwndHost contentHost = Find<HwndHost>(floating).Single();
		var floatingRoot = (FrameworkElement)HwndSource.FromHwnd(contentHost.Handle).RootVisual;
		List<LayoutDocumentTabItem> floatingItems = Find<LayoutDocumentTabItem>(floatingRoot);

		Assert.IsNotEmpty(floatingItems);

		// The theme draws its tab item with a border named Header and a button named DocumentCloseButton, which the adapter's item has neither of.
		foreach (LayoutDocumentTabItem item in floatingItems)
		{
			Assert.IsFalse(Find<Border>(item).Any(static border => border.Name == "Header"), "A floating item has no border of the theme.");
			Assert.IsFalse(Find<Button>(item).Any(static button => button.Name == "DocumentCloseButton"), "A floating item has no close button of the theme.");
			Assert.AreSame(HeaderOf(scene, "a").TryFindResource(typeof(LayoutDocumentTabItem)), item.TryFindResource(typeof(LayoutDocumentTabItem)), "The floating pane has the item style of the main pane.");
		}

		List<LayoutAnchorableTabItem> toolItems = Find<LayoutAnchorableTabItem>(scene.Manager);

		Assert.IsNotEmpty(toolItems, "The two tool panels show tabs.");

		foreach (LayoutAnchorableTabItem item in toolItems)
		{
			Assert.AreNotSame(HeaderOf(scene, "a").TryFindResource(typeof(LayoutDocumentTabItem)), item.TryFindResource(typeof(LayoutDocumentTabItem)), "A tool panel does not see the item style of the adapter.");
			Assert.IsFalse(Find<FrameworkElement>(item).Any(static part => AutomationProperties.GetAutomationId(part) == DocumentTabHeader.SlotName));
		}
	}

	[TestMethod]
	public async Task AChangeOfTheTheme_KeepsTheTitleAndTheSizeOfTheTabs()
	{
		await using AvalonDockTestHost scene = OpenTabs();

		Point title = TitleOf(scene, "b").TranslatePoint(new Point(0, 0), TabOf(scene, "b"));
		double width = TabOf(scene, "b").ActualWidth;

		foreach (Theme theme in new Theme[] { new Vs2013DarkTheme(), new GenericTheme() })
		{
			scene.Manager.Theme = theme;

			AvalonDockTestHost.Settle();
			scene.Window.UpdateLayout();

			Assert.AreEqual(title, TitleOf(scene, "b").TranslatePoint(new Point(0, 0), TabOf(scene, "b")));
			Assert.AreEqual(width, TabOf(scene, "b").ActualWidth, delta: 0.01);
			Assert.AreEqual(16.0, CloseOf(scene, "a").ActualWidth);
		}
	}

	private static FieldInfo FindKey(Type owner, string name)
	{
		return owner.GetField(name, BindingFlags.NonPublic | BindingFlags.Static) ?? throw new InvalidOperationException(owner.Name + " has no " + name + ".");
	}

	private static AvalonDockTestHost OpenTabs(string theme = "Generic")
	{
		var scene = new AvalonDockTestHost();

		// The last tab opened is the selected one, so "b" is a tab at rest and "a" is the selected tab.
		_ = scene.Open("b");
		_ = scene.Open("a");

		scene.Manager.Theme = theme switch
		{
			"Vs2013Light" => new Vs2013LightTheme(),
			"Vs2013Dark" => new Vs2013DarkTheme(),
			"Vs2013Blue" => new Vs2013BlueTheme(),
			_ => new GenericTheme(),
		};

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
					// The tab is hovered and the slot is not, as while the pointer is in the padding or on the title.
					SetHover(TabOf(scene, name), isHovered: true);
					continue;

				case "slot hover":
					// The pointer over the slot is over the tab as well.
					SetHover(TabOf(scene, name), isHovered: true);

					SetHover(PartOf<FrameworkElement>(scene, name, DocumentTabHeader.SlotName), isHovered: true);
					continue;

				default:
					throw new ArgumentException("Unknown state " + part, nameof(state));
			}

			AvalonDockTestHost.Settle();
		}
	}

	// The pointer cannot be moved over a tab of a test, so the state that the pointer sets is set directly on the tab.
	private static void SetHover(UIElement element, bool isHovered)
		=> element.SetValue((DependencyPropertyKey)s_isMouseOverKey.GetValue(null)!, isHovered);

	// The window of a test is not active, so the property of the focus of the tab is set directly, as the pointer state is. The property is what a trigger
	// reads; the CLR getter of the element keeps its own cached flag.
	private static void SetKeyboardFocus(UIElement element) => element.SetValue((DependencyPropertyKey)s_isKeyboardFocusedKey.GetValue(null)!, true);

	private static void SetPressed(Button button, bool isPressed) => button.SetValue((DependencyPropertyKey)s_isPressedKey.GetValue(null)!, isPressed);

	private static (Border Border, Color? Background) ChromeOf(Button button)
	{
		var border = (Border)button.Template.FindName("Chrome", button);

		return (border, (border.Background as SolidColorBrush)?.Color);
	}

	private static SlotContent ShownIn(AvalonDockTestHost scene, string name)
	{
		if (IsShown(PartOf<FrameworkElement>(scene, name, DocumentTabHeader.PinName)))
			return SlotContent.Pin;

		if (IsShown(PartOf<FrameworkElement>(scene, name, DocumentTabHeader.DotName)))
			return SlotContent.Dot;

		return IsShown(CloseOf(scene, name)) ? SlotContent.Close : SlotContent.None;
	}

	// A button that does not show takes no pointer, so it cannot swallow the click that belongs to the slot; a button that shows is fully opaque.
	private static void AssertPartsTakeNoPointerUnlessShown(AvalonDockTestHost scene, string name)
	{
		foreach (string id in new[] { DocumentTabHeader.CloseName, DocumentTabHeader.PinName })
		{
			var button = PartOf<Button>(scene, name, id);

			if (IsShown(button))
				Assert.AreEqual(1.0, button.Opacity, id + " is opaque while it shows.");
			else
				Assert.IsTrue(!button.IsHitTestVisible || button.Visibility != Visibility.Visible, id + " takes no pointer while it does not show.");
		}
	}

	private static int ShownCount(AvalonDockTestHost scene, string name)
	{
		string[] ids = [DocumentTabHeader.PinName, DocumentTabHeader.DotName, DocumentTabHeader.CloseName];
		return ids.Count(id => IsShown(PartOf<FrameworkElement>(scene, name, id)));
	}

	// A button of the slot that does not show keeps its visibility and loses its opacity and its hit area; the dot has no hit area at all.
	private static bool IsShown(FrameworkElement part) => part.IsVisible && part.ActualWidth > 0 && (part is not Button || TakesPointer(part));

	private static bool TakesPointer(UIElement element) => element.Opacity > 0 && element.IsHitTestVisible;

	// The contrast ratio of WCAG 2.2 between two opaque colors.
	private static double ContrastRatio(Color first, Color second)
	{
		double a = RelativeLuminance(first);
		double b = RelativeLuminance(second);

		return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
	}

	private static double RelativeLuminance(Color color)
	{
		static double Channel(byte value)
		{
			double c = value / 255.0;
			return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
		}

		return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
	}

	private static LayoutDocumentTabItem? HeaderItemAbove(DependencyObject start)
	{
		for (DependencyObject? current = start; current is not null; current = VisualTreeHelper.GetParent(current))
		{
			if (current is LayoutDocumentTabItem item)
				return item;
		}

		return null;
	}

	private static EditorTab TabOfLayout(AvalonDockTestHost scene, string name)
		=> scene.Layout.Groups.SelectMany(static group => group.Tabs).Single(tab => (string)tab.Tag! == name);

	private static TabItem TabOf(AvalonDockTestHost scene, string name)
		=> Find<TabItem>(scene.Manager).First(tab => tab.DataContext is LayoutDocument document && document.Title == name);

	private static LayoutDocumentTabItem HeaderOf(AvalonDockTestHost scene, string name)
		=> Find<LayoutDocumentTabItem>(scene.Manager).First(candidate => candidate.Model == scene.DocumentOf(name));

	private static TextBlock TitleOf(AvalonDockTestHost scene, string name) => Find<TextBlock>(HeaderOf(scene, name)).First(text => text.Text == name);

	private static Button CloseOf(AvalonDockTestHost scene, string name) => PartOf<Button>(scene, name, DocumentTabHeader.CloseName);

	private static T PartOf<T>(AvalonDockTestHost scene, string name, string automationId)
		where T : FrameworkElement
	{
		return Find<T>(HeaderOf(scene, name)).First(element => AutomationProperties.GetAutomationId(element) == automationId);
	}

	private static void MiddleClick(UIElement target)
	{
		Raise(target, Mouse.PreviewMouseDownEvent, MouseButton.Middle);
		Raise(target, Mouse.MouseDownEvent, MouseButton.Middle);
		Raise(target, Mouse.PreviewMouseUpEvent, MouseButton.Middle);
		Raise(target, Mouse.MouseUpEvent, MouseButton.Middle);
	}

	private static void RightPress(UIElement target)
	{
		Raise(target, Mouse.PreviewMouseDownEvent, MouseButton.Right);
		Raise(target, UIElement.PreviewMouseRightButtonDownEvent, MouseButton.Right);
	}

	private static void Raise(UIElement target, RoutedEvent routedEvent, MouseButton button)
	{
		var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = routedEvent, Source = target };
		target.RaiseEvent(args);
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
