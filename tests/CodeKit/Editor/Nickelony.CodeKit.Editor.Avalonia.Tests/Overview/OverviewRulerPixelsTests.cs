using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Overview;
using Nickelony.CodeKit.Editor.Overview;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// Covers how the Avalonia ruler paints the minimap: the bitmap shows at its size in device-independent pixels with
/// one of its pixels for each device pixel, so fractional cells keep their sharp edges.
/// </summary>
[STATestClass]
public sealed class OverviewRulerPixelsTests
{
	private const double RulerHeight = 120.0;

	private static string Text => string.Join("\r\n", Enumerable.Range(1, 30).Select(line => new string((char)('a' + (line % 26)), 5 + (line % 11))));

	[TestMethod]
	public void Render_WithFractionalCells_ShowsOneBitmapPixelForEachDevicePixel()
	{
		foreach (bool characters in new[] { false, true })
		{
			TextEditor editor = TestHost.CreateEditor(Text);

			var ruler = new OverviewRuler(editor)
			{
				IsMinimapShown = true,
				Background = Brushes.Transparent,
				HorizontalAlignment = HorizontalAlignment.Right,
				MinimapOptions = new MinimapOptions
				{
					Scale = 1.25,
					MaxColumns = 40,
					RenderCharacters = characters,
					SliderVisibility = MinimapSliderVisibilityMode.MouseOver,
				},
			};

			var layout = new Grid { Width = 900.0, Height = RulerHeight };

			layout.Children.Add(editor);
			layout.Children.Add(ruler);

			using HostWindow window = TestHost.ShowInHostWindow(layout);

			Bitmap bitmap = TestBitmapRendering.PumpAndRender(ruler);
			MinimapSurface surface = ruler.Surface;

			byte[] pixels = ReadPixels(bitmap);
			uint[] rows = new uint[surface.Width * surface.Height];

			surface.CopyRows(0, surface.Height, rows);

			Assert.AreEqual(50, surface.Width, "Forty columns of 1.25 pixels.");
			Assert.IsTrue(rows.Any(pixel => pixel != 0u), "The minimap painted its text.");

			// The strip of marks starts at the edge of the minimap, so the minimap pixels are the ones to its left.
			int differing = 0;

			for (int y = 0; y < surface.Height; y++)
			{
				for (int x = 0; x < surface.Width; x++)
				{
					uint pixel = rows[(y * surface.Width) + x];
					uint alpha = pixel >> 24;
					int index = ((y * bitmap.PixelSize.Width) + x) * 4;

					uint[] expected = [(pixel & 0xFF) * alpha / 255u, ((pixel >> 8) & 0xFF) * alpha / 255u, ((pixel >> 16) & 0xFF) * alpha / 255u, alpha];

					for (int channel = 0; channel < 4; channel++)
					{
						if (Math.Abs(pixels[index + channel] - (int)expected[channel]) > 2)
							differing++;
					}
				}
			}

			Assert.AreEqual(0, differing, $"Characters {characters}: the channels that differ from the surface, which a stretched or blended bitmap would change.");
		}
	}

	private static byte[] ReadPixels(Bitmap bitmap)
	{
		int width = bitmap.PixelSize.Width;
		int height = bitmap.PixelSize.Height;
		byte[] data = new byte[width * height * 4];
		var handle = GCHandle.Alloc(data, GCHandleType.Pinned);

		try
		{
			bitmap.CopyPixels(new PixelRect(x: 0, y: 0, width, height), handle.AddrOfPinnedObject(), data.Length, stride: width * 4);
		}
		finally
		{
			handle.Free();
		}

		return data;
	}
}
