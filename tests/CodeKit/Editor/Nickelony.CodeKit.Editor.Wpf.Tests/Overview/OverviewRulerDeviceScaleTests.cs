using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Overview;
using Nickelony.CodeKit.Editor.Wpf.Overview;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// Covers how the WPF ruler paints the minimap at the device scale of its element: one bitmap pixel for each device pixel, and a repaint
/// when the scale changes.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class OverviewRulerDeviceScaleTests
{
	private const double RulerHeight = 120.0;

	private static (OverviewRuler Ruler, TextEditor Editor) CreateRuler(MinimapOptions options)
	{
		TextEditor editor = TestHost.CreateEditor(string.Join("\r\n", Enumerable.Range(1, 30).Select(line => new string((char)('a' + (line % 26)), 5 + (line % 11)))));

		// A wide editor leaves the minimap its full width, because the ruler shrinks the minimap in a narrow host.
		editor.Width = 1600.0;
		editor.Height = 400.0;
		editor.Measure(new Size(width: 1600.0, height: 400.0));
		editor.Arrange(new Rect(x: 0.0, y: 0.0, width: 1600.0, height: 400.0));

		var ruler = new OverviewRuler(editor)
		{
			IsMinimapShown = true,
			Background = Brushes.Transparent,
			MinimapOptions = options,
		};

		return (ruler, editor);
	}

	// Renders the ruler into a bitmap of the device pixels that its scale gives, as a window at that scale would show it.
	private static byte[] Render(OverviewRuler ruler, double deviceScale, out int pixelWidth, out int pixelHeight)
	{
		ruler.Measure(new Size(width: 400.0, height: RulerHeight));
		ruler.Arrange(new Rect(x: 0.0, y: 0.0, width: ruler.DesiredSize.Width, height: RulerHeight));
		ruler.UpdateLayout();

		pixelWidth = (int)Math.Round(ruler.ActualWidth * deviceScale);
		pixelHeight = (int)Math.Round(RulerHeight * deviceScale);

		var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96.0 * deviceScale, 96.0 * deviceScale, PixelFormats.Pbgra32);

		bitmap.Render(ruler);

		byte[] pixels = new byte[pixelWidth * pixelHeight * 4];

		bitmap.CopyPixels(pixels, pixelWidth * 4, 0);

		return pixels;
	}

	// Compares the minimap pixels of a render with the pixels of the surface, as the premultiplied form that the render has.
	private static void AssertShowsTheSurface(OverviewRuler ruler, byte[] pixels, int pixelWidth, double paintedWidth, string situation)
	{
		MinimapSurface surface = ruler.Surface;

		uint[] rows = new uint[surface.Width * surface.Height];

		surface.CopyRows(0, surface.Height, rows);

		int differing = 0;
		string first = "";

		for (int y = 0; y < surface.Height; y++)
		{
			// The strip of marks starts at the edge of the minimap in device-independent pixels, which can fall in the last pixel of the surface.
			for (int x = 0; x < Math.Min(surface.Width, (int)Math.Floor(paintedWidth)); x++)
			{
				uint pixel = rows[(y * surface.Width) + x];
				int alpha = (int)(pixel >> 24);
				int index = ((y * pixelWidth) + x) * 4;

				int[] expected =
				[
					(int)((pixel & 0xFF) * alpha / 255u),
					(int)(((pixel >> 8) & 0xFF) * alpha / 255u),
					(int)(((pixel >> 16) & 0xFF) * alpha / 255u),
					alpha,
				];

				for (int channel = 0; channel < 4; channel++)
				{
					if (Math.Abs(pixels[index + channel] - expected[channel]) > 2)
					{
						differing++;
						first = first.Length == 0 ? $"({x}, {y}) channel {channel}: {pixels[index + channel]} against {expected[channel]}" : first;
					}
				}
			}
		}

		Assert.AreEqual(0, differing, $"{situation}: the channels that differ from the surface, which a stretched or blended bitmap would change; the first is {first}.");
	}

	[TestMethod]
	public void Render_AtAFractionalDeviceScale_ShowsOneBitmapPixelForEachDevicePixel()
	{
		foreach (bool characters in new[] { false, true })
		{
			foreach (double deviceScale in new[] { 1.0, 1.25, 1.5 })
			{
				(OverviewRuler ruler, _) = CreateRuler(new MinimapOptions { Scale = 1.25, RenderCharacters = characters, SliderVisibility = MinimapSliderVisibilityMode.MouseOver, MaxColumns = 40 });

				VisualTreeHelper.SetRootDpi(ruler, new DpiScale(deviceScale, deviceScale));

				byte[] pixels = Render(ruler, deviceScale, out int pixelWidth, out _);

				Assert.AreEqual(deviceScale, ruler.Surface.DeviceScale);
				Assert.AreEqual((int)Math.Round(40 * 1.25 * deviceScale, MidpointRounding.AwayFromZero), ruler.Surface.Width);

				AssertShowsTheSurface(ruler, pixels, pixelWidth, paintedWidth: 40 * 1.25 * deviceScale, $"Characters {characters}, device scale {deviceScale}");
			}
		}
	}

	[TestMethod]
	public void BuildFrame_AtADeviceScaleBelowOne_PlansWithTheRowsThatTheSurfacePaints()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(string.Join("\r\n", Enumerable.Range(1, 500).Select(line => $"line {line}")));
		using HostWindow _ = hostWindow;

		var textView = editor.TextArea.TextView;

		editor.UpdateLayout();
		textView.EnsureVisualLines();
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
		editor.ScrollToVerticalOffset(textView.DocumentHeight / 2.0);
		editor.UpdateLayout();
		textView.EnsureVisualLines();
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		// Scale 0.5 is a line of one device-independent pixel, which is three quarters of a device pixel at 0.75, so the surface paints a line as one
		// pixel row and a window line takes 4/3 device-independent pixels.
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true, MinimapOptions = new MinimapOptions { Scale = 0.5, MaxColumns = 40 } };

		VisualTreeHelper.SetRootDpi(ruler, new DpiScale(0.75, 0.75));

		var frame = ruler.BuildFrame(RulerHeight);
		MinimapSurface surface = ruler.Surface;

		Assert.AreEqual(0.75, surface.DeviceScale);
		Assert.AreEqual((int)Math.Round(RulerHeight * 0.75), surface.Height, "The surface is as tall as the ruler, not a third taller.");
		Assert.AreEqual((int)Math.Round(RulerHeight * 0.75), surface.WindowLineCount, "A line is one device pixel row.");
		Assert.IsGreaterThan(0, surface.FirstLineIndex, "The window has scrolled with the editor.");

		// The slider sits on the painted rows of the first visible line.
		int firstIndex = textView.GetDocumentLineByVisualTop(textView.ScrollOffset.Y)!.LineNumber - 1;

		// A line is one pixel row, so the row of a window line is its index.
		Assert.AreEqual(firstIndex - surface.FirstLineIndex, frame.MinimapSlider.Top * 0.75, 0.01, "The slider follows the painted rows.");

		// A press on the painted row of a line above the slider reveals that line.
		int pressedLine = surface.FirstLineIndex + 2;
		double y = 2.5 / 0.75;

		Assert.AreEqual(pressedLine, surface.GetLineIndexAt(y));
		Assert.IsLessThan(frame.MinimapSlider.Top, y, "The press is outside the slider.");

		double viewport = textView.ActualHeight;
		double expected = Math.Clamp(textView.GetVisualTopByDocumentLine(pressedLine + 1) - (viewport / 2.0), 0.0, textView.DocumentHeight - viewport);

		ruler.ScrollToPoint(x: 10.0, y, height: RulerHeight, isStart: true);
		ruler.EndDrag();
		editor.UpdateLayout();
		textView.EnsureVisualLines();
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(expected, textView.ScrollOffset.Y, 1.0);
	}

	[TestMethod]
	public void Render_AfterTheDpiOfTheWindowChanges_PaintsTheMinimapAgainAtTheNewScale()
	{
		(OverviewRuler ruler, TextEditor editor) = CreateRuler(new MinimapOptions { Scale = 1.25, MaxColumns = 40 });
		var layout = new Grid { Width = 900.0, Height = RulerHeight };

		ruler.HorizontalAlignment = HorizontalAlignment.Right;
		layout.Children.Add(editor);
		layout.Children.Add(ruler);

		using HostWindow window = TestHost.ShowInHostWindow(layout);

		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);

		double initial = VisualTreeHelper.GetDpi(ruler).DpiScaleX;
		double changed = initial == 1.5 ? 1.75 : 1.5;

		Assert.AreEqual(initial, ruler.Surface.DeviceScale);

		// A window that moves to a screen with another scale sets the DPI of its root visual, and the visuals below it repaint.
		Visual root = PresentationSource.FromVisual(ruler)?.RootVisual ?? throw new InvalidOperationException("The ruler is not in a window.");

		VisualTreeHelper.SetRootDpi(root, new DpiScale(changed, changed));
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Render);

		Assert.AreEqual(changed, ruler.Surface.DeviceScale, "The ruler paints again when its DPI changes, so the minimap follows the new scale.");
		Assert.AreEqual((int)Math.Round(40 * 1.25 * changed, MidpointRounding.AwayFromZero), ruler.Surface.Width);
	}
}
