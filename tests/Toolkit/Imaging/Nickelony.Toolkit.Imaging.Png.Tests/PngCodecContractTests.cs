namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>Covers the detection, the size read and the reader contract of the PNG codec.</summary>
[TestClass]
public sealed class PngCodecContractTests
{
	private static byte[] OnePixelPng() => PngCodec.Encode(new RasterImage(1, 1, new byte[] { 9, 8, 7, 255 }));

	[TestMethod]
	public void CanDecode_APngFile_ReturnsTrue() => Assert.IsTrue(PngCodec.CanDecode(OnePixelPng()));

	[TestMethod]
	public void CanDecode_JustTheSignature_ReturnsTrue() => Assert.IsTrue(PngCodec.CanDecode(OnePixelPng().AsSpan(0, PngCodec.MinHeaderLength)));

	[TestMethod]
	public void CanDecode_OneByteLessThanTheSignature_ReturnsFalse() =>
		Assert.IsFalse(PngCodec.CanDecode(OnePixelPng().AsSpan(0, PngCodec.MinHeaderLength - 1)));

	[TestMethod]
	public void CanDecode_AnEmptyData_ReturnsFalse() => Assert.IsFalse(PngCodec.CanDecode([]));

	[TestMethod]
	public void CanDecode_AnotherFormat_ReturnsFalse() => Assert.IsFalse(PngCodec.CanDecode([(byte)'B', (byte)'M', 0, 0, 0, 0, 0, 0, 0, 0]));

	[TestMethod]
	public void CanDecode_ASignatureWithOneWrongByte_ReturnsFalse()
	{
		byte[] png = OnePixelPng();
		png[5] ^= 0x01;

		Assert.IsFalse(PngCodec.CanDecode(png));
	}

	[TestMethod]
	public void MinHeaderLength_IsTheLengthOfTheSignature() => Assert.AreEqual(8, PngCodec.MinHeaderLength);

	[TestMethod]
	public void ReadSize_TheFirst33Bytes_ReturnsTheSizeWithoutTheImageData()
	{
		byte[] png = PngCodec.Encode(new RasterImage(12, 7, new byte[12 * 7 * 4]));

		Assert.AreEqual((12, 7), PngCodec.ReadSize(png.AsSpan(0, 33)));
	}

	[TestMethod]
	public void ReadSize_OneByteLessThanTheHeaderChunk_ThrowsInvalidData()
	{
		byte[] png = PngCodec.Encode(new RasterImage(12, 7, new byte[12 * 7 * 4]));

		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.ReadSize(png.AsSpan(0, 32)));
	}

	[TestMethod]
	public void ReadSize_BytesThatAreNoPng_ThrowsInvalidData() => Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.ReadSize(new byte[64]));

	[TestMethod]
	public void ReadSize_AHeaderOfAnImageAboveTheBound_ReturnsItsSizeAndLeavesTheRefusalToTheDecode()
	{
		byte[] header = PngTestHelpers.HeaderOnly((uint)RasterImage.MaxSize + 1, 20000);

		Assert.AreEqual((RasterImage.MaxSize + 1, 20000), PngCodec.ReadSize(header));
		Assert.AreEqual(ImageDecodeOutcome.TooLarge, PngCodec.Decode(header).Outcome);
	}

	[TestMethod]
	public void ReadSize_AHeaderOfTheLargestImage_ReturnsItsSize() =>
		Assert.AreEqual((RasterImage.MaxSize, RasterImage.MaxSize), PngCodec.ReadSize(PngTestHelpers.HeaderOnly((uint)RasterImage.MaxSize, (uint)RasterImage.MaxSize)));

	[TestMethod]
	public void Instance_IsTheCodecThroughTheContract()
	{
		IImageCodec codec = PngCodec.Instance;
		byte[] png = codec.Encode(new RasterImage(2, 1, new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }));

		Assert.AreEqual(PngCodec.MinHeaderLength, codec.MinHeaderLength);
		Assert.IsTrue(codec.CanDecode(png));
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }, codec.Decode(png, new ImageDecodeOptions { MaxPixels = 2 }).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Instance_APixelBoundBelowTheImage_ReturnsTooLargeWithTheSize()
	{
		byte[] png = PngCodec.Encode(new RasterImage(2, 2, new byte[16]));

		ImageDecodeResult result = PngCodec.Instance.Decode(png, new ImageDecodeOptions { MaxPixels = 3 });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual((2, 2), (result.Width, result.Height));
		Assert.IsNull(result.Image);
	}

	[TestMethod]
	public void Decode_ANullOptions_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => PngCodec.Decode(PngCodec.Encode(new RasterImage(1, 1, new byte[4])), null!));

	[TestMethod]
	public void Encode_ANullImage_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => PngCodec.Encode(null!));

	[TestMethod]
	public void Decode_ASideAboveTheMaximum_ReturnsTooLargeWhateverTheBound()
	{
		ImageDecodeResult result = PngCodec.Decode(
			PngTestHelpers.HeaderOnly((uint)RasterImage.MaxSize + 1, 1),
			new ImageDecodeOptions { MaxPixels = int.MaxValue }
		);

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual(RasterImage.MaxSize + 1, result.Width);
	}

	[TestMethod]
	public void Decode_ASideAboveWhatAnIntHolds_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(PngTestHelpers.HeaderOnly(0x80000000u, 1)));

	[TestMethod]
	public void Decode_NoBytesAtAll_ReturnsUnrecognizedWithNoSize()
	{
		ImageDecodeResult result = PngCodec.Decode([]);

		Assert.AreEqual(ImageDecodeOutcome.Unrecognized, result.Outcome);
		Assert.AreEqual(0, result.Width);
		Assert.IsNotNull(result.Detail);
	}

	[TestMethod]
	public void Decode_ATextureWiderThanTheFormerBound_IsReadWhenTheCallAllowsItsPixels()
	{
		byte[] png = PngTestHelpers.ZeroImage(width: 9000, height: 2, depth: 8, colorType: 6);

		RasterImage image = PngCodec.Decode(png, new ImageDecodeOptions { MaxPixels = 9000 * 2 }).GetImage();

		Assert.AreEqual(9000, image.Width);
		Assert.AreEqual(2, image.Height);
	}
}
