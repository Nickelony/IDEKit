namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>
/// Covers the construction rules of an image and the numeric quality of the resize: flat colors, averages,
/// alpha edges and weights.
/// </summary>
[TestClass]
public sealed class RasterImageTests
{
	private static RasterImage Flat(int width, int height, byte red, byte green, byte blue, byte alpha)
	{
		byte[] pixels = new byte[width * height * 4];

		for (int i = 0; i < pixels.Length; i += 4)
		{
			pixels[i] = red;
			pixels[i + 1] = green;
			pixels[i + 2] = blue;
			pixels[i + 3] = alpha;
		}

		return new RasterImage(width, height, pixels);
	}

	private static byte[] Pixel(RasterImage image, int x, int y) => image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray();

	private static byte SrgbOfLinear(double linear) =>
		(byte)Math.Round(255 * (linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055));

	[TestMethod]
	public void Constructor_PixelsOfAnotherLength_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new RasterImage(2, 2, new byte[15]));

	[TestMethod]
	[DataRow(0, 1)]
	[DataRow(1, 0)]
	[DataRow(16385, 1)]
	public void Constructor_ASizeOutsideTheRange_ThrowsArgumentOutOfRange(int width, int height) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RasterImage(width, height, new byte[4]));

	[TestMethod]
	public void Constructor_TheLargestSideInOneRow_IsAccepted()
	{
		var image = new RasterImage(RasterImage.MaxSize, 1, new byte[RasterImage.MaxSize * 4]);

		Assert.AreEqual(RasterImage.MaxSize, image.Width);
	}

	[TestMethod]
	public void MaxSize_IsTheLargestPowerOfTwoWhoseSquareOfFourByteBlocksFitsOneArray()
	{
		Assert.AreEqual(16384, RasterImage.MaxSize);
		Assert.IsLessThanOrEqualTo(int.MaxValue, (long)RasterImage.MaxSize * RasterImage.MaxSize * 4);
		Assert.IsGreaterThan(int.MaxValue, (long)RasterImage.MaxSize * 2 * RasterImage.MaxSize * 2 * 4);
	}

	[TestMethod]
	public void DefaultMaxPixels_IsASquareOf4096Pixels() => Assert.AreEqual(4096 * 4096, RasterImage.DefaultMaxPixels);

	[TestMethod]
	[DataRow(1024, 1024, 16, 16)]
	[DataRow(1024, 1024, 255, 255)]
	[DataRow(64, 64, 100, 100)]
	[DataRow(37, 91, 5, 7)]
	[DataRow(9, 9, 31, 17)]
	public void Resize_AFlatColor_StaysThatColorAtEverySize(int width, int height, int newWidth, int newHeight)
	{
		RasterImage resized = Flat(width, height, red: 200, green: 100, blue: 50, alpha: 255).Resize(newWidth, newHeight);

		for (int i = 0; i < resized.Pixels.Length; i += 4)
			Assert.AreSequenceEqual(new byte[] { 200, 100, 50, 255 }, resized.Pixels.Slice(i, 4).ToArray());
	}

	[TestMethod]
	public void Resize_AFlatHalfTransparentColor_KeepsTheColorAndTheAlpha()
	{
		RasterImage resized = Flat(width: 40, height: 40, red: 10, green: 220, blue: 130, alpha: 128).Resize(7, 7);

		for (int i = 0; i < resized.Pixels.Length; i += 4)
			Assert.AreSequenceEqual(new byte[] { 10, 220, 130, 128 }, resized.Pixels.Slice(i, 4).ToArray());
	}

	[TestMethod]
	public void Resize_ACheckerboardOfBlackAndWhite_AveragesToTheMiddleOfLinearLight()
	{
		byte[] pixels = new byte[8 * 8 * 4];

		for (int y = 0; y < 8; y++)
		{
			for (int x = 0; x < 8; x++)
			{
				byte value = (x + y) % 2 == 0 ? (byte)255 : (byte)0;
				int at = ((y * 8) + x) * 4;

				pixels[at] = value;
				pixels[at + 1] = value;
				pixels[at + 2] = value;
				pixels[at + 3] = 255;
			}
		}

		byte expected = SrgbOfLinear(0.5);

		foreach (int size in new[] { 1, 2, 4 })
		{
			RasterImage resized = new RasterImage(8, 8, pixels).Resize(size, size);

			for (int i = 0; i < resized.Pixels.Length; i += 4)
			{
				Assert.AreEqual(expected, resized.Pixels.Span[i]);
				Assert.AreEqual(expected, resized.Pixels.Span[i + 1]);
				Assert.AreEqual(255, resized.Pixels.Span[i + 3]);
			}
		}

		Assert.AreEqual(188, expected);
	}

	[TestMethod]
	public void Resize_AnOpaqueEdgeNextToTransparentBlack_LeavesNoDarkFringe()
	{
		byte[] pixels = new byte[8 * 4];

		for (int x = 0; x < 4; x++)
		{
			pixels[x * 4] = 255;
			pixels[(x * 4) + 1] = 255;
			pixels[(x * 4) + 2] = 255;
			pixels[(x * 4) + 3] = 255;
		}

		RasterImage resized = new RasterImage(8, 1, pixels).Resize(3, 1);

		// The middle pixel covers half white and half transparent black: partly opaque, but still white.
		byte[] middle = Pixel(resized, 1, 0);

		Assert.AreSequenceEqual(new byte[] { 255, 255, 255 }, middle[..3]);
		Assert.IsGreaterThan(0, middle[3]);
		Assert.IsLessThan(255, middle[3]);
		Assert.AreSequenceEqual(new byte[] { 0, 0, 0, 0 }, Pixel(resized, 2, 0));
	}

	[TestMethod]
	public void Resize_ANonIntegerRatio_WeightsEachSourcePixelByTheAreaItCovers()
	{
		byte[] pixels = [0, 0, 0, 255, 255, 255, 255, 255, 0, 0, 0, 255];

		RasterImage resized = new RasterImage(3, 1, pixels).Resize(2, 1);

		// Each target pixel covers 1.5 source pixels: one of black and half of white, or half of white and one of black.
		byte expected = SrgbOfLinear(1.0 / 3.0);

		Assert.AreEqual(expected, Pixel(resized, 0, 0)[0]);
		Assert.AreEqual(expected, Pixel(resized, 1, 0)[0]);
	}

	[TestMethod]
	public void Resize_AShrinkToAStrip_AveragesEveryRowOfTheSource()
	{
		byte[] pixels = new byte[3 * 6 * 4];

		for (int y = 0; y < 6; y++)
		{
			for (int x = 0; x < 3; x++)
			{
				int at = ((y * 3) + x) * 4;

				pixels[at] = pixels[at + 1] = pixels[at + 2] = (byte)(y * 50);
				pixels[at + 3] = 255;
			}
		}

		RasterImage resized = new RasterImage(3, 6, pixels).Resize(3, 1);

		// The gray levels 0, 50, ... 250 average in linear light, along the sRGB curve.
		double expectedLinear = Enumerable.Range(0, 6).Average(y => y == 0 ? 0 : Math.Pow(((y * 50 / 255.0) + 0.055) / 1.055, 2.4));

		Assert.AreEqual(SrgbOfLinear(expectedLinear), Pixel(resized, 1, 0)[0]);
	}

	[TestMethod]
	public void Resize_AShrinkToAStrip_DoesNotHoldEverySourceRow()
	{
		RasterImage image = Flat(width: 1024, height: 1024, red: 10, green: 20, blue: 30, alpha: 255);

		long before = GC.GetAllocatedBytesForCurrentThread();

		RasterImage resized = image.Resize(1024, 1);

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 255 }, Pixel(resized, 500, 0));

		// Caching every source row would hold 1024 rows of 1024 pixels in floats, which is 64 MiB.
		Assert.IsLessThan(2L << 20, allocated, $"The resize allocated {allocated:N0} bytes.");
	}

	[TestMethod]
	public void Resize_ToTheSameSize_ReturnsTheSameImage()
	{
		RasterImage image = Flat(width: 4, height: 4, red: 1, green: 2, blue: 3, alpha: 255);
		Assert.AreSame(image, image.Resize(4, 4));
	}

	[TestMethod]
	public void Resize_AsymmetricSizes_ScalesEachSideOnItsOwn()
	{
		RasterImage resized = Flat(width: 20, height: 4, red: 9, green: 8, blue: 7, alpha: 255).Resize(5, 12);

		Assert.AreEqual(5, resized.Width);
		Assert.AreEqual(12, resized.Height);
		Assert.AreSequenceEqual(new byte[] { 9, 8, 7, 255 }, Pixel(resized, 4, 11));
	}

	[TestMethod]
	public void Resize_AnEnlargement_InterpolatesBetweenTheTwoNearestPixelsAndKeepsTheEnds()
	{
		byte[] pixels = [0, 0, 0, 255, 255, 255, 255, 255];

		RasterImage resized = new RasterImage(2, 1, pixels).Resize(8, 1);

		Assert.AreEqual(0, Pixel(resized, 0, 0)[0]);
		Assert.AreEqual(255, Pixel(resized, 7, 0)[0]);

		for (int x = 1; x < 8; x++)
			Assert.IsGreaterThanOrEqualTo(Pixel(resized, x - 1, 0)[0], Pixel(resized, x, 0)[0]);
	}

	[TestMethod]
	public void Resize_ASizeOutsideTheRange_ThrowsArgumentOutOfRange() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Flat(width: 2, height: 2, red: 0, green: 0, blue: 0, alpha: 255).Resize(0, 2));
}
