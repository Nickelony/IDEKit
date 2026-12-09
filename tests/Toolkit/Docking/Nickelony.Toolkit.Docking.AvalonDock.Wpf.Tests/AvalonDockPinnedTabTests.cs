using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Themes;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockPinnedTabTests
{
	[TestMethod]
	public async Task ThePinOfATab_DecidesWhetherItsDocumentCanClose()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();

		Assert.IsTrue(scene.DocumentOf("a").CanClose);

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();

		Assert.IsFalse(scene.DocumentOf("a").CanClose, "A pinned tab does not close by a gesture of the library.");
		Assert.IsTrue(scene.DocumentOf("b").CanClose);

		scene.Layout.Unpin(a);
		AvalonDockTestHost.Settle();

		Assert.IsTrue(scene.DocumentOf("a").CanClose);
	}

	[TestMethod]
	public async Task ATabThatIsPinnedWhenItsDocumentIsMade_StartsWithADocumentThatCannotClose()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();

		Assert.IsFalse(scene.DocumentOf("a").CanClose);
	}

	[TestMethod]
	public async Task AMiddleClickOnTheHeaderOfAPinnedTab_DoesNotCloseIt()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		MiddleClick(HeaderOf(scene, "a"));
		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsTrue(a.IsOpen, "The middle click does not close a pinned tab.");
		Assert.IsTrue(b.IsOpen);

		MiddleClick(HeaderOf(scene, "b"));
		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(b.IsOpen, "The middle click still closes a tab that is not pinned.");
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task TheHeaderOfAPinnedTab_ShowsAPinInPlaceOfTheCloseButton()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		LayoutDocumentTabItem pinned = HeaderOf(scene, "a");
		LayoutDocumentTabItem other = HeaderOf(scene, "b");

		Assert.IsTrue(IsShown(PinOf(pinned)));
		Assert.IsFalse(IsShown(PinOf(other)));
		Assert.IsFalse(CloseButtonsShown(pinned), "A pinned tab shows no close button.");
		Assert.IsTrue(CloseButtonsShown(other), "A tab that is not pinned keeps its close button.");
	}

	[TestMethod]
	[DataRow(null, "Unpin", DisplayName = "default label")]
	[DataRow("Desepinglar", "Desepinglar", DisplayName = "host label")]
	public async Task ThePin_TakesItsTooltipAndItsNameFromTheOptions(string? label, string expected)
	{
		var options = label is null ? null : new EditorAvalonDockPresenterOptions { UnpinLabel = label };

		await using var scene = new AvalonDockTestHost(options: options);

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		FrameworkElement pin = PinOf(HeaderOf(scene, "a"));

		Assert.AreEqual(expected, pin.ToolTip);
		Assert.AreEqual(expected, AutomationProperties.GetName(pin));
	}

	[TestMethod]
	public async Task ANullUnpinLabel_GivesThePinNeitherATooltipNorAName()
	{
		await using var scene = new AvalonDockTestHost(options: new EditorAvalonDockPresenterOptions { UnpinLabel = null });

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		FrameworkElement pin = PinOf(HeaderOf(scene, "a"));

		Assert.IsNull(pin.ToolTip);
		Assert.AreEqual(string.Empty, AutomationProperties.GetName(pin));
	}

	[TestMethod]
	public async Task AClickOnThePinOfATab_UnpinsTheTabAndGivesBackTheCloseButton()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Layout.Activate(a);
		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.IsFalse(CloseButtonsShown(HeaderOf(scene, "a")), "The selected tab shows a close button unless it is pinned.");

		Click(PinOf(HeaderOf(scene, "a")));
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Assert.IsFalse(a.IsPinned);
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(scene.DocumentOf("a").CanClose);
		Assert.IsFalse(IsShown(PinOf(HeaderOf(scene, "a"))));
		Assert.IsTrue(CloseButtonsShown(HeaderOf(scene, "a")));
	}

	[TestMethod]
	public async Task AClickOnThePinOfATab_UnpinsOnlyThatTab()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Layout.Pin(a);
		scene.Layout.Pin(b);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		Click(PinOf(HeaderOf(scene, "b")));
		AvalonDockTestHost.Settle();

		Assert.IsTrue(a.IsPinned);
		Assert.IsFalse(b.IsPinned);
	}

	[TestMethod]
	public async Task TheCloseCommandOfTheLibrary_CannotRunForAPinnedTab()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();

		var command = scene.Manager.GetLayoutItemFromModel(scene.DocumentOf("a")).CloseCommand;

		Assert.IsFalse(command.CanExecute(null));

		command.Execute(null);
		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsTrue(a.IsOpen);
		Assert.AreEqual("[a b]", scene.ShowGroups());
	}

	[TestMethod]
	public async Task TheCloserOfTheHost_StillClosesAPinnedTab()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();

		AvalonDockTestHost.Await(scene.Closer.CloseAsync(a));

		Assert.IsFalse(a.IsOpen);
		Assert.AreEqual("[b]", scene.ShowGroups());
		Assert.HasCount(1, scene.Documents);
	}

	[TestMethod]
	public async Task CloseOthers_KeepsThePinnedTabsOfTheStrip()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		EditorTab c = scene.Open("c");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();

		AvalonDockTestHost.Await(scene.Closer.CloseOthersAsync(c));

		Assert.AreEqual("[a c]", scene.ShowGroups());
		Assert.AreSequenceEqual(["a", "c"], [.. scene.PaneOf("a").Children.Select(static content => content.Title)]);
		Assert.IsFalse(scene.DocumentOf("a").CanClose);
	}

	[TestMethod]
	public async Task TheCloseOfAFloatingWindow_ClosesItsPinnedTabToo()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

		scene.Layout.Pin(b);
		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b.Group!);
		AvalonDockTestHost.Settle();

		LayoutDocumentFloatingWindowControl control = Assert.IsInstanceOfType<LayoutDocumentFloatingWindowControl>(
			Assert.ContainsSingle(scene.Manager.FloatingWindows)
		);

		control.Close();
		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(b.IsOpen);
		Assert.AreEqual("[a]", scene.ShowGroups());
		Assert.IsEmpty(scene.Windows);
	}

	[TestMethod]
	public async Task TheCloseButtonOfTheFrameOfAFloatingWindow_ClosesItsPinnedTabToo()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));
		EditorTab c = scene.Open("c", b.Group);

		scene.Layout.Pin(b);
		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b.Group!);
		AvalonDockTestHost.Settle();

		LayoutDocumentFloatingWindowControl control = Assert.IsInstanceOfType<LayoutDocumentFloatingWindowControl>(
			Assert.ContainsSingle(scene.Manager.FloatingWindows)
		);

		control.UpdateLayout();
		AvalonDockTestHost.Settle();
		control.UpdateLayout();

		ButtonBase close = FrameCloseButtonOf(control);

		Assert.IsTrue(close.IsVisible, "The frame of a window that holds a pinned tab keeps its close button.");
		Assert.IsTrue(close.IsEnabled);

		close.Command.Execute(close.CommandParameter);
		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(b.IsOpen);
		Assert.IsFalse(c.IsOpen);
		Assert.AreEqual("[a]", scene.ShowGroups());
		Assert.IsEmpty(scene.Windows);
	}

	[TestMethod]
	public async Task TheCloseButtonOfTheFrame_StillClosesTheAreaAfterTheThemeSwitchesWhileTheWindowIsOpen()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));
		EditorTab c = scene.Open("c", b.Group);

		scene.Layout.Pin(b);
		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b.Group!);
		AvalonDockTestHost.Settle();

		LayoutDocumentFloatingWindowControl control = Assert.IsInstanceOfType<LayoutDocumentFloatingWindowControl>(
			Assert.ContainsSingle(scene.Manager.FloatingWindows)
		);

		scene.Manager.Theme = new Vs2013DarkTheme();
		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();
		control.UpdateLayout();

		Assert.AreSame(control, Assert.ContainsSingle(scene.Manager.FloatingWindows), "The theme switch keeps the window and builds its frame again.");

		ButtonBase close = FrameCloseButtonOf(control);

		Assert.IsTrue(close.IsVisible, "The frame that the new theme builds keeps its close button.");
		Assert.IsTrue(close.IsEnabled);

		close.Command.Execute(close.CommandParameter);
		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(b.IsOpen);
		Assert.IsFalse(c.IsOpen);
		Assert.IsEmpty(scene.Windows);
	}

	[TestMethod]
	public async Task AnImplicitButtonStyleOfTheHost_DoesNotRestyleThePin()
	{
		await using var scene = new AvalonDockTestHost();

		var hostStyle = new Style(typeof(Button));

		hostStyle.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 75.0));
		hostStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 30.0));
		hostStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty, 30.0));

		scene.Window.Resources[typeof(Button)] = hostStyle;

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		FrameworkElement pin = PinOf(HeaderOf(scene, "a"));

		Assert.IsLessThan(24.0, pin.ActualHeight, "The pin keeps the height of its glyph.");
		Assert.IsLessThan(40.0, pin.ActualWidth, "The pin keeps the width of its glyph.");
	}

	[TestMethod]
	public async Task APressOnThePin_IsHandledByThePinAndDoesNotSelectTheTab()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Layout.Pin(a);
		scene.Layout.Activate(b);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		FrameworkElement pin = PinOf(HeaderOf(scene, "a"));

		MouseButtonEventArgs press = Raise(pin, Mouse.MouseDownEvent, MouseButton.Left);

		Assert.IsTrue(press.Handled, "The pin handles the press, so the tab item never arms its drag.");
		Assert.IsFalse(scene.DocumentOf("a").IsSelected);
		Assert.IsTrue(a.IsPinned, "The press alone does not unpin.");

		AvalonDockTestHost.Settle();

		Assert.AreSame(b, scene.Layout.ActiveTab, "The press on the pin does not activate the tab.");
	}

	[TestMethod]
	public async Task TheInvokeOfThePin_UnpinsTheTabWithoutActivatingIt()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Layout.Pin(a);
		scene.Layout.Activate(b);
		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		var pin = Assert.IsInstanceOfType<Button>(PinOf(HeaderOf(scene, "a")));

		((IInvokeProvider)new ButtonAutomationPeer(pin).GetPattern(PatternInterface.Invoke)!).Invoke();
		AvalonDockTestHost.Settle();

		Assert.IsFalse(a.IsPinned);
		Assert.AreSame(b, scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task APinAndAnUnpinOfTheLayout_ReachTheDocumentBeforeTheReconcileRuns()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();

		scene.Layout.Pin(a);

		Assert.IsFalse(scene.DocumentOf("a").CanClose);
		Assert.IsTrue((bool)scene.DocumentOf("a").GetValue(DocumentTabHeader.IsPinnedProperty));

		scene.Layout.Unpin(a);

		Assert.IsTrue(scene.DocumentOf("a").CanClose);
		Assert.IsFalse((bool)scene.DocumentOf("a").GetValue(DocumentTabHeader.IsPinnedProperty));
	}

	private static LayoutDocumentTabItem HeaderOf(AvalonDockTestHost scene, string name) =>
		FindVisual<LayoutDocumentTabItem>(scene.Manager).First(candidate => candidate.Model == scene.DocumentOf(name));

	// The close button of the frame is the one that the theme binds to the CloseWindowCommand of the window, which a command set over the binding keeps.
	private static ButtonBase FrameCloseButtonOf(DependencyObject window) =>
		FindVisual<ButtonBase>(window)
			.Single(static button => BindingOperations.GetBinding(button, ButtonBase.CommandProperty)?.Path.Path == "CloseWindowCommand");

	private static FrameworkElement PinOf(DependencyObject header) =>
		FindVisual<FrameworkElement>(header).First(static element => AutomationProperties.GetAutomationId(element) == "Pin");

	// A part of the slot that does not show keeps its visibility and loses its opacity and its hit area.
	private static bool IsShown(FrameworkElement element) => element.IsVisible && element.ActualWidth > 0 && element.Opacity > 0 && element.IsHitTestVisible;

	private static bool CloseButtonsShown(DependencyObject header) =>
		FindVisual<Button>(header).Any(static button => AutomationProperties.GetAutomationId(button) != "Pin" && IsShown(button));

	private static void MiddleClick(UIElement target)
	{
		Raise(target, Mouse.PreviewMouseDownEvent, MouseButton.Middle);
		Raise(target, Mouse.MouseDownEvent, MouseButton.Middle);
		Raise(target, Mouse.PreviewMouseUpEvent, MouseButton.Middle);
		Raise(target, Mouse.MouseUpEvent, MouseButton.Middle);
	}

	private static MouseButtonEventArgs Raise(UIElement target, RoutedEvent routedEvent, MouseButton button)
	{
		var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = routedEvent, Source = target };

		target.RaiseEvent(args);

		return args;
	}

	private static void Click(FrameworkElement pin)
	{
		if (pin is ButtonBase button)
		{
			button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
			return;
		}

		Raise(pin, Mouse.PreviewMouseDownEvent, MouseButton.Left);
		Raise(pin, Mouse.MouseDownEvent, MouseButton.Left);
		Raise(pin, Mouse.PreviewMouseUpEvent, MouseButton.Left);
		Raise(pin, Mouse.MouseUpEvent, MouseButton.Left);
	}

	private static IEnumerable<T> FindVisual<T>(DependencyObject root)
		where T : DependencyObject
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int i = 0; i < count; i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);

			if (child is T match)
				yield return match;

			foreach (T nested in FindVisual<T>(child))
				yield return nested;
		}
	}
}
