using Nickelony.CodeKit.Editor.Overview;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Overview;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Overview;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers what the ruler reads from the pointer of its engine: the events that tell it where the pointer is, so a
/// slider that shows on mouse over follows it, and the scaling of the minimap bitmap.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif // !AVALONIA
public sealed class OverviewRulerPointerTests
{
	private const double RulerHeight = 400.0;

#if !AVALONIA
	private readonly ScriptedPointer _pointer = new();
#endif // !AVALONIA

	private (OverviewRuler Ruler, HostWindow Window) Show()
	{
		TextEditor editor = TestHost.CreateEditor(string.Join("\r\n", Enumerable.Range(1, 500).Select(line => $"line {line}")));
		OverviewRuler ruler = CreateRuler(editor);

		ruler.IsMinimapShown = true;
		ruler.MinimapOptions = new MinimapOptions { SliderVisibility = MinimapSliderVisibilityMode.MouseOver };
		ruler.HorizontalAlignment = HorizontalAlignment.Right;

		var layout = new Grid { Width = 700.0, Height = RulerHeight };

		layout.Children.Add(editor);
		layout.Children.Add(ruler);

		return (ruler, TestHost.ShowInHostWindow(layout));
	}

	private static bool ShowsSlider(OverviewRuler ruler) => ruler.BuildFrame(RulerHeight).ShowsMinimapSlider;

	[TestMethod]
	public void PointerMoved_OverTheMinimap_ShowsTheSliderOfAMouseOverMinimap()
	{
		(OverviewRuler ruler, HostWindow window) = Show();
		using HostWindow _ = window;

		Assert.IsFalse(ShowsSlider(ruler));

		MovePointerOver(ruler, new Point(10.0, 100.0));

		Assert.IsTrue(ShowsSlider(ruler), "The ruler subscribes to the movement of the pointer of its engine.");
	}

	[TestMethod]
	public void PointerLeft_AfterThePointerWasOverTheMinimap_HidesTheSlider()
	{
		(OverviewRuler ruler, HostWindow window) = Show();
		using HostWindow _ = window;

		ruler.UpdateMinimapHover(x: 10.0, y: 100.0, height: RulerHeight);

		Assert.IsTrue(ShowsSlider(ruler));

		LeavePointer(ruler);

		Assert.IsFalse(ShowsSlider(ruler), "The ruler subscribes to the pointer leaving it.");
	}

	[TestMethod]
	public void Minimap_DrawsItsBitmapWithoutBlendingTheCellsWhenItIsScaled()
	{
		(OverviewRuler ruler, HostWindow window) = Show();
		using HostWindow _ = window;

#if AVALONIA
		Assert.AreEqual(BitmapInterpolationMode.None, RenderOptions.GetBitmapInterpolationMode(ruler));
#else
		Assert.AreEqual(BitmapScalingMode.NearestNeighbor, RenderOptions.GetBitmapScalingMode(ruler));
#endif
	}

	[TestMethod]
	public void Minimap_PaintsAtTheDeviceScaleOfItsElement()
	{
		(OverviewRuler ruler, HostWindow window) = Show();
		using HostWindow _ = window;

		ruler.BuildFrame(RulerHeight);

		Assert.AreEqual(DeviceScaleOf(ruler), ruler.Surface.DeviceScale, "The binding reads the scale of the element that shows the minimap.");
		Assert.AreEqual((int)Math.Round(MinimapOptions.Default.Width * DeviceScaleOf(ruler), MidpointRounding.AwayFromZero), ruler.Surface.Width);
	}

#if AVALONIA
	private static OverviewRuler CreateRuler(TextEditor editor) => new(editor);

	private static double DeviceScaleOf(OverviewRuler ruler) => TopLevel.GetTopLevel(ruler)?.RenderScaling ?? 1.0;

	private static void MovePointerOver(OverviewRuler ruler, Point point) =>
		ruler.RaiseEvent(CreatePointerEvent(InputElement.PointerMovedEvent, ruler, point));

	private static void LeavePointer(OverviewRuler ruler) =>
		ruler.RaiseEvent(CreatePointerEvent(InputElement.PointerExitedEvent, ruler, new Point(-1.0, -1.0)));

	private static PointerEventArgs CreatePointerEvent(RoutedEvent routedEvent, OverviewRuler ruler, Point point)
	{
		TopLevel root = TopLevel.GetTopLevel(ruler) ?? throw new InvalidOperationException("The ruler is not in a window.");
		Point rootPosition = ruler.TranslatePoint(point, root) ?? throw new InvalidOperationException("The ruler is not in the coordinate space of its window.");

		return new PointerEventArgs(
			routedEvent,
			source: ruler,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: root,
			rootVisualPosition: rootPosition,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other),
			modifiers: KeyModifiers.None
		);
	}
#else
	// The ruler reads the position of the pointer through the primitives it is given, so the test scripts the position.
	private OverviewRuler CreateRuler(TextEditor editor) => new(editor, _pointer.Primitives);

	private static double DeviceScaleOf(OverviewRuler ruler) => VisualTreeHelper.GetDpi(ruler).DpiScaleX;

	private void MovePointerOver(OverviewRuler ruler, Point point)
	{
		_pointer.PlaceOver(ruler, point);
		ruler.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseMoveEvent });
	}

	private static void LeavePointer(OverviewRuler ruler) =>
		ruler.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
#endif
}
