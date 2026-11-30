using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Tga.Tests;

/// <summary>Covers the encoder of TGA files and the round trip through the decoder.</summary>
[TestClass]
public sealed class TgaEncodeTests
{
	public static IEnumerable<object[]> Widths => Enumerable.Range(1, 9).Select(width => new object[] { width });

	private static RasterImage Random(int width, int height, bool opaque, int seed = 5)
	{
		byte[] pixels = new byte[width * height * 4];
		new System.Random(seed).NextBytes(pixels);

		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = opaque ? (byte)255 : pixels[i];

		if (!opaque)
			pixels[3] = 0;

		return new RasterImage(width, height, pixels);
	}

	/// <summary>An image whose rows hold long runs, short runs and single pixels, so every packet length meets a row end.</summary>
	private static RasterImage Banded(int width, int height, bool opaque)
	{
		byte[] pixels = new byte[width * height * 4];

		for (int i = 0; i < width * height; i++)
		{
			int band = (i / 7) % 4 == 0 ? i : (i / 7);

			pixels[i * 4] = (byte)(band * 3);
			pixels[(i * 4) + 1] = (byte)(band * 7);
			pixels[(i * 4) + 2] = (byte)band;
			pixels[(i * 4) + 3] = opaque ? (byte)255 : (byte)(band % 2 == 0 ? 255 : 128);
		}

		return new RasterImage(width, height, pixels);
	}

	[TestMethod]
	[DynamicData(nameof(Widths))]
	public void Encode_AnOpaqueImage_WritesTwentyFourBitsAndRoundTrips(int width)
	{
		RasterImage image = Random(width, 4, opaque: true);

		byte[] tga = TgaCodec.Encode(image);

		Assert.AreEqual(2, tga[2]);
		Assert.AreEqual(24, tga[16]);
		Assert.AreEqual(0x20, tga[17]);
		Assert.AreSequenceEqual(image.Pixels.ToArray(), TgaCodec.Decode(tga).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	[DynamicData(nameof(Widths))]
	public void Encode_AnImageWithTransparency_WritesThirtyTwoBitsWithAlphaAndRoundTrips(int width)
	{
		RasterImage image = Random(width, 4, opaque: false);

		byte[] tga = TgaCodec.Encode(image);

		Assert.AreEqual(32, tga[16]);
		Assert.AreEqual(0x28, tga[17]);
		Assert.AreSequenceEqual(image.Pixels.ToArray(), TgaCodec.Decode(tga).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Encode_WithRunLengthCoding_RoundTripsBandedAndRandomImages(bool opaque)
	{
		var options = new TgaEncodeOptions { UseRunLengthCoding = true };

		foreach (RasterImage image in new[] { Banded(61, 9, opaque), Banded(300, 3, opaque), Random(17, 11, opaque) })
		{
			byte[] tga = TgaCodec.Encode(image, options);

			Assert.AreEqual(10, tga[2]);
			Assert.AreSequenceEqual(image.Pixels.ToArray(), TgaCodec.Decode(tga).GetImage().Pixels.ToArray());
		}
	}

	[TestMethod]
	public void Encode_WithRunLengthCoding_ShrinksAFlatImageAndNeverLetsAPacketCrossARow()
	{
		byte[] pixels = new byte[200 * 4 * 4];
		Array.Fill(pixels, (byte)90);

		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = 255;

		var image = new RasterImage(200, 4, pixels);

		byte[] plain = TgaCodec.Encode(image);
		byte[] packed = TgaCodec.Encode(image, new TgaEncodeOptions { UseRunLengthCoding = true });

		// A row of 200 equal pixels is a run of 128 and a run of 72, each of a header byte and a pixel.
		Assert.AreEqual(18 + (4 * 2 * 4) + 26, packed.Length);
		Assert.IsLessThan(plain.Length, packed.Length);
	}

	[TestMethod]
	public void Encode_AnImage_EndsWithTheFooterOfTheSecondVersion()
	{
		byte[] tga = TgaCodec.Encode(Random(3, 3, opaque: true));

		Assert.AreSequenceEqual(TgaTestHelpers.FooterSignature, tga[^18..]);
		Assert.AreSequenceEqual(new byte[8], tga[^26..^18]);
	}

	[TestMethod]
	public void Encode_TheDefaultOptions_WriteNoRunLengthCoding()
	{
		Assert.IsFalse(TgaEncodeOptions.Default.UseRunLengthCoding);
		Assert.AreEqual(2, TgaCodec.Encode(Random(2, 2, opaque: true), TgaEncodeOptions.Default)[2]);
	}

	[TestMethod]
	public void Encode_TheWidestRowsOfATexture_RoundTrip()
	{
		RasterImage image = Banded(4096, 2, opaque: true);

		Assert.AreSequenceEqual(image.Pixels.ToArray(), TgaCodec.Decode(TgaCodec.Encode(image, new TgaEncodeOptions { UseRunLengthCoding = true })).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_ANullArgument_ThrowsArgumentNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => TgaCodec.Encode(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => TgaCodec.Encode(null!, TgaEncodeOptions.Default));
		Assert.ThrowsExactly<ArgumentNullException>(() => TgaCodec.Encode(Random(1, 1, true), null!));
	}

	[TestMethod]
	public void Encode_AnImage_IsRecognizedAndItsSizeIsInTheHeader()
	{
		byte[] tga = TgaCodec.Encode(Random(7, 3, opaque: true));

		Assert.IsTrue(TgaCodec.CanDecode(tga));
		Assert.AreEqual(7, BinaryPrimitives.ReadUInt16LittleEndian(tga.AsSpan(12)));
		Assert.AreEqual(3, BinaryPrimitives.ReadUInt16LittleEndian(tga.AsSpan(14)));
	}
}
