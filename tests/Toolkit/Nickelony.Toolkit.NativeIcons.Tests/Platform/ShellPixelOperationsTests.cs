using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the cut of the corner that the Windows shell draws a small icon into when it fills the jumbo size.
/// </summary>
[TestClass]
public sealed class ShellPixelOperationsTests
{
	private static RasterImage Canvas(int edge, Func<int, int, bool> visible)
	{
		byte[] pixels = new byte[edge * edge * 4];

		for (int y = 0; y < edge; y++)
		{
			for (int x = 0; x < edge; x++)
			{
				if (!visible(x, y))
					continue;

				int at = ((y * edge) + x) * 4;

				pixels[at] = (byte)(x + 1);
				pixels[at + 1] = (byte)(y + 1);
				pixels[at + 2] = 9;
				pixels[at + 3] = 255;
			}
		}

		return new RasterImage(edge, edge, pixels);
	}

	[TestMethod]
	public void CropToTopLeft_AllVisiblePixelsInsideTheCorner_ReturnsTheCornerWithItsPixels()
	{
		RasterImage canvas = Canvas(16, (x, y) => x < 6 && y < 6);

		RasterImage cropped = ShellPixelOperations.CropToTopLeft(canvas, 6, 6);

		Assert.AreEqual(6, cropped.Width);
		Assert.AreEqual(6, cropped.Height);

		for (int y = 0; y < 6; y++)
		{
			for (int x = 0; x < 6; x++)
			{
				Assert.AreSequenceEqual(
					canvas.Pixels.Slice(((y * 16) + x) * 4, 4).ToArray(),
					cropped.Pixels.Slice(((y * 6) + x) * 4, 4).ToArray(),
					$"({x}, {y})"
				);
			}
		}
	}

	[TestMethod]
	public void CropToTopLeft_ContentThatIsSmallerThanTheCorner_StillCutsTheCorner()
	{
		RasterImage canvas = Canvas(16, (x, y) => x is >= 1 and < 4 && y is >= 2 and < 5);

		RasterImage cropped = ShellPixelOperations.CropToTopLeft(canvas, 6, 6);

		Assert.AreEqual(6, cropped.Width);
		Assert.AreEqual(255, cropped.Pixels.Span[(((2 * 6) + 1) * 4) + 3]);
	}

	[TestMethod]
	public void CropToTopLeft_AVisiblePixelBesideTheCorner_ReturnsTheImage()
	{
		RasterImage canvas = Canvas(16, (x, y) => (x < 6 && y < 6) || (x == 6 && y == 0));
		Assert.AreSame(canvas, ShellPixelOperations.CropToTopLeft(canvas, 6, 6));
	}

	[TestMethod]
	public void CropToTopLeft_AVisiblePixelBelowTheCorner_ReturnsTheImage()
	{
		RasterImage canvas = Canvas(16, (x, y) => (x < 6 && y < 6) || (x == 0 && y == 15));
		Assert.AreSame(canvas, ShellPixelOperations.CropToTopLeft(canvas, 6, 6));
	}

	[TestMethod]
	public void CropToTopLeft_AnImageWithoutAVisiblePixel_ReturnsTheImage()
	{
		RasterImage canvas = Canvas(16, (_, _) => false);
		Assert.AreSame(canvas, ShellPixelOperations.CropToTopLeft(canvas, 6, 6));
	}

	[TestMethod]
	public void CropToTopLeft_AFullyOpaqueImage_ReturnsTheImage()
	{
		RasterImage canvas = Canvas(16, (_, _) => true);
		Assert.AreSame(canvas, ShellPixelOperations.CropToTopLeft(canvas, 6, 6));
	}

	[TestMethod]
	[DataRow(16, 16)]
	[DataRow(20, 16)]
	[DataRow(16, 20)]
	public void CropToTopLeft_ACornerThatIsNotSmallerThanTheImage_ReturnsTheImage(int width, int height)
	{
		RasterImage canvas = Canvas(16, (x, y) => x < 6 && y < 6);
		Assert.AreSame(canvas, ShellPixelOperations.CropToTopLeft(canvas, width, height));
	}
}
