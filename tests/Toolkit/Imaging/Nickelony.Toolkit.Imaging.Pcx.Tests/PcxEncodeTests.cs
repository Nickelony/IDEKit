using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Pcx.Tests;

/// <summary>Covers the encoder of PCX files, which picks the 8-bit or the 24-bit form, and the round trip through the decoder.</summary>
[TestClass]
public sealed class PcxEncodeTests
{
	public static IEnumerable<object[]> Widths => Enumerable.Range(1, 7).Select(width => new object[] { width });

	/// <summary>An image of at most <paramref name="colors"/> distinct colors, whose alpha is 255.</summary>
	private static RasterImage Colored(int width, int height, int colors)
	{
		byte[] pixels = new byte[width * height * 4];

		for (int i = 0; i < width * height; i++)
		{
			int color = (i * 7) % colors;

			pixels[i * 4] = (byte)color;
			pixels[(i * 4) + 1] = (byte)(color * 3);
			pixels[(i * 4) + 2] = (byte)(color / 2);
			pixels[(i * 4) + 3] = 255;
		}

		return new RasterImage(width, height, pixels);
	}

	[TestMethod]
	[DynamicData(nameof(Widths))]
	public void Encode_AnImageOfFewColors_WritesTheEightBitFormWithItsPaletteAndRoundTrips(int width)
	{
		RasterImage image = Colored(width, 5, colors: 9);

		byte[] pcx = PcxCodec.Encode(image);

		Assert.AreEqual(8, pcx[3]);
		Assert.AreEqual(1, pcx[65]);
		Assert.AreEqual(0x0C, pcx[^769]);
		Assert.AreSequenceEqual(image.Pixels.ToArray(), PcxCodec.Decode(pcx).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	[DynamicData(nameof(Widths))]
	public void Encode_AnImageOfManyColors_WritesTheTwentyFourBitFormInThreePlanesAndRoundTrips(int width)
	{
		RasterImage image = Colored(width * 70, 6, colors: 255);
		byte[] pixels = image.Pixels.ToArray();

		// Give the image more than 256 colors by changing the blue of every pixel.
		for (int i = 0; i < pixels.Length; i += 4)
			pixels[i + 2] = (byte)(i / 4);

		var many = new RasterImage(image.Width, image.Height, pixels);

		byte[] pcx = PcxCodec.Encode(many);

		Assert.AreEqual(3, pcx[65]);
		Assert.AreSequenceEqual(pixels, PcxCodec.Decode(pcx).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnImageOf256Colors_StillFitsThePalette()
	{
		RasterImage image = Colored(16, 16, colors: 256);

		Assert.AreEqual(1, PcxCodec.Encode(image)[65]);
		Assert.AreSequenceEqual(image.Pixels.ToArray(), PcxCodec.Decode(PcxCodec.Encode(image)).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnImageOf257Colors_NeedsTheTwentyFourBitForm()
	{
		byte[] pixels = new byte[257 * 4];

		for (int i = 0; i < 257; i++)
		{
			pixels[i * 4] = (byte)i;
			pixels[(i * 4) + 1] = (byte)(i >> 8);
			pixels[(i * 4) + 3] = 255;
		}

		var image = new RasterImage(257, 1, pixels);

		byte[] pcx = PcxCodec.Encode(image);

		Assert.AreEqual(3, pcx[65]);
		Assert.AreSequenceEqual(pixels, PcxCodec.Decode(pcx).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_APixelWithAlpha_DropsTheAlphaAndKeepsTheColor()
	{
		var image = new RasterImage(2, 1, new byte[] { 10, 20, 30, 0, 40, 50, 60, 100 });

		RasterImage decoded = PcxCodec.Decode(PcxCodec.Encode(image)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, decoded.Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_ABytesThatReadAsARunThemselves_AreWrittenAsARunOfOne()
	{
		byte[] pixels = [0xC0, 0xC1, 0xFF, 255, 0xC0, 0xC1, 0xFF, 255];

		var image = new RasterImage(2, 1, pixels);

		Assert.AreSequenceEqual(pixels, PcxCodec.Decode(PcxCodec.Encode(image)).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AFlatImage_WritesRunsOfAtMost63AndShrinks()
	{
		byte[] pixels = new byte[300 * 2 * 4];
		Array.Fill(pixels, (byte)9);

		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = 255;

		var image = new RasterImage(300, 2, pixels);

		byte[] pcx = PcxCodec.Encode(image);

		Assert.IsLessThan(128 + 100 + 769, pcx.Length);
		Assert.AreSequenceEqual(pixels, PcxCodec.Decode(pcx).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnImage_WritesAnEvenScanlineAndAWindowOfItsSize()
	{
		byte[] pcx = PcxCodec.Encode(Colored(5, 3, colors: 4));

		Assert.AreEqual(6, BinaryPrimitives.ReadUInt16LittleEndian(pcx.AsSpan(66)));
		Assert.AreEqual(4, BinaryPrimitives.ReadUInt16LittleEndian(pcx.AsSpan(8)));
		Assert.AreEqual(2, BinaryPrimitives.ReadUInt16LittleEndian(pcx.AsSpan(10)));
		Assert.IsTrue(PcxCodec.CanDecode(pcx));
	}

	[TestMethod]
	public void Encode_ANullImage_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => PcxCodec.Encode(null!));
}
