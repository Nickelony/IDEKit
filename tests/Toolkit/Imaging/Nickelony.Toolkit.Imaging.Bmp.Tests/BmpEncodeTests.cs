using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp.Tests;

/// <summary>Covers the encoder of BMP files and bare bitmaps, and the round trip through the decoder.</summary>
[TestClass]
public sealed class BmpEncodeTests
{
	// The widths 1 to 5 give each padding that a row of 24 bits needs, from none to three bytes.
	public static IEnumerable<object[]> PaddingWidths => Enumerable.Range(1, 5).Select(width => new object[] { width });

	public static IEnumerable<object[]> GdiCases => GdiBmpTestHelpers.Cases();

	private static RasterImage Random(int width, int height, bool opaque, int seed = 7)
	{
		byte[] pixels = new byte[width * height * 4];
		new System.Random(seed).NextBytes(pixels);

		if (opaque)
		{
			for (int i = 3; i < pixels.Length; i += 4)
				pixels[i] = 255;
		}
		else
		{
			pixels[3] = 0;
		}

		return new RasterImage(width, height, pixels);
	}

	[TestMethod]
	[DynamicData(nameof(PaddingWidths))]
	public void Encode_AnOpaqueImage_WritesTwentyFourBitsAndRoundTrips(int width)
	{
		RasterImage image = Random(width, 3, opaque: true);

		byte[] bmp = BmpCodec.Encode(image);

		Assert.AreEqual(24, BinaryPrimitives.ReadUInt16LittleEndian(bmp.AsSpan(14 + 14)));
		Assert.AreSequenceEqual(image.Pixels.ToArray(), BmpCodec.Decode(bmp).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	[DynamicData(nameof(PaddingWidths))]
	public void Encode_AnImageWithTransparency_WritesThirtyTwoBitsAndRoundTrips(int width)
	{
		RasterImage image = Random(width, 3, opaque: false);

		byte[] bmp = BmpCodec.Encode(image);

		Assert.AreEqual(32, BinaryPrimitives.ReadUInt16LittleEndian(bmp.AsSpan(14 + 14)));
		Assert.AreSequenceEqual(image.Pixels.ToArray(), BmpCodec.Decode(bmp).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnImageWithAFullyTransparentPixel_KeepsItsColor()
	{
		RasterImage image = new(2, 1, new byte[] { 10, 20, 30, 0, 40, 50, 60, 255 });

		RasterImage decoded = BmpCodec.Decode(BmpCodec.Encode(image)).GetImage();

		Assert.AreSequenceEqual(image.Pixels.ToArray(), decoded.Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnImageWhoseEveryPixelIsFullyTransparent_RoundTripsAsTransparent()
	{
		// The alpha mask that the writer states makes the zero alpha bytes mean transparent, where a bitmap with no masks would read as opaque.
		RasterImage image = new(2, 1, new byte[] { 10, 20, 30, 0, 40, 50, 60, 0 });

		Assert.AreSequenceEqual(image.Pixels.ToArray(), BmpCodec.Decode(BmpCodec.Encode(image)).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnOpaqueImage_WritesTheFileHeaderAndAnInfoHeader()
	{
		byte[] bmp = BmpCodec.Encode(Random(5, 3, opaque: true));

		Assert.AreEqual((byte)'B', bmp[0]);
		Assert.AreEqual((byte)'M', bmp[1]);
		Assert.AreEqual((uint)bmp.Length, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(2)));
		Assert.AreEqual(14u + 40u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(10)));
		Assert.AreEqual(40u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(14)));
		Assert.AreEqual(5, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(14 + 4)));
		Assert.AreEqual(3, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(14 + 8)));
		Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(14 + 16)));
		Assert.AreEqual(14 + 40 + (((5 * 24) + 31) / 32 * 4 * 3), bmp.Length);
	}

	[TestMethod]
	public void Encode_AnImageWithTransparency_WritesAVersion4HeaderWithTheAlphaMask()
	{
		byte[] bmp = BmpCodec.Encode(Random(5, 3, opaque: false));

		Assert.AreEqual(14u + 108u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(10)));
		Assert.AreEqual(108u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(14)));
		Assert.AreEqual(3u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(14 + 16)));
		Assert.AreEqual(0xFF000000u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(14 + 52)));
		Assert.AreEqual(14 + 108 + (5 * 4 * 3), bmp.Length);
	}

	[TestMethod]
	public void Encode_TheRows_RunBottomUp()
	{
		RasterImage image = new(1, 2, new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 });

		byte[] bmp = BmpCodec.Encode(image);

		// The bottom row of the image comes first in the file, as BGR with one byte of padding.
		Assert.AreSequenceEqual(new byte[] { 6, 5, 4, 0, 3, 2, 1, 0 }, bmp.AsSpan(14 + 40, 8).ToArray());
	}

	[TestMethod]
	public void EncodeDib_AnImage_WritesNoFileHeader()
	{
		RasterImage image = Random(4, 3, opaque: true);

		byte[] dib = BmpCodec.EncodeDib(image);
		byte[] file = BmpCodec.Encode(image);

		Assert.AreEqual(40u, BinaryPrimitives.ReadUInt32LittleEndian(dib));
		Assert.AreSequenceEqual(file.AsSpan(14).ToArray(), dib);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void EncodeDib_ThenDecodeDib_ReturnsTheSamePixelsAndTheBytesConsumed(bool opaque)
	{
		RasterImage image = Random(9, 5, opaque);

		byte[] dib = BmpCodec.EncodeDib(image);

		RasterImage decoded = BmpCodec.DecodeDib(dib, new ImageDecodeOptions { MaxPixels = 45 }, out int bytesConsumed).GetImage();

		Assert.AreEqual(dib.Length, bytesConsumed);
		Assert.AreSequenceEqual(image.Pixels.ToArray(), decoded.Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_ThenDecode_ALargeRandomImage_ReturnsTheSamePixels()
	{
		RasterImage image = Random(251, 129, opaque: false, seed: 99);

		Assert.AreSequenceEqual(image.Pixels.ToArray(), BmpCodec.Decode(BmpCodec.Encode(image)).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AOnePixelImage_RoundTrips()
	{
		RasterImage image = new(1, 1, new byte[] { 200, 100, 50, 25 });

		Assert.AreSequenceEqual(image.Pixels.ToArray(), BmpCodec.Decode(BmpCodec.Encode(image)).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_ANullImage_ThrowsArgumentNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => BmpCodec.Encode(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => BmpCodec.EncodeDib(null!));
	}

	[TestMethod]
	[DynamicData(nameof(GdiCases))]
	public void EncodeThenDecode_AnImageGdiPlusWrote_ReturnsTheSamePixels(string name, byte[] bmp, byte[] expected, int width, int height)
	{
		RasterImage again = BmpCodec.Decode(BmpCodec.Encode(BmpCodec.Decode(bmp).GetImage())).GetImage();

		Assert.AreEqual(width, again.Width, name);
		Assert.AreEqual(height, again.Height, name);
		Assert.AreSequenceEqual(expected, again.Pixels.ToArray(), name);
	}
}
