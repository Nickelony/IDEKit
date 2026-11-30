namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>Covers the detection, the size read and the reader contract of the PNG codec.</summary>
[TestClass]
public sealed class PngCodecContractTests
{
	private static byte[] OnePixelPng() => PngCodec.Encode(new RasterImage(1, 1, new byte[] { 9, 8, 7, 255 }));

	[TestMethod]
	public void CanRead_APngFile_ReturnsTrue() => Assert.IsTrue(PngCodec.CanRead(OnePixelPng()));

	[TestMethod]
	public void CanRead_JustTheSignature_ReturnsTrue() => Assert.IsTrue(PngCodec.CanRead(OnePixelPng().AsSpan(0, PngCodec.MinHeaderLength)));

	[TestMethod]
	public void CanRead_OneByteLessThanTheSignature_ReturnsFalse() =>
		Assert.IsFalse(PngCodec.CanRead(OnePixelPng().AsSpan(0, PngCodec.MinHeaderLength - 1)));

	[TestMethod]
	public void CanRead_AnEmptyData_ReturnsFalse() => Assert.IsFalse(PngCodec.CanRead([]));

	[TestMethod]
	public void CanRead_AnotherFormat_ReturnsFalse() => Assert.IsFalse(PngCodec.CanRead([(byte)'B', (byte)'M', 0, 0, 0, 0, 0, 0, 0, 0]));

	[TestMethod]
	public void CanRead_ASignatureWithOneWrongByte_ReturnsFalse()
	{
		byte[] png = OnePixelPng();
		png[5] ^= 0x01;

		Assert.IsFalse(PngCodec.CanRead(png));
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
	public void ReadSize_AHeaderOfAnImageAboveTheBound_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.ReadSize(PngTestHelpers.HeaderOnly((uint)RasterImage.MaxSize + 1, 1)));

	[TestMethod]
	public void ReadSize_AHeaderOfTheLargestImage_ReturnsItsSize() =>
		Assert.AreEqual((RasterImage.MaxSize, RasterImage.MaxSize), PngCodec.ReadSize(PngTestHelpers.HeaderOnly((uint)RasterImage.MaxSize, (uint)RasterImage.MaxSize)));

	[TestMethod]
	public void Instance_IsTheCodecThroughTheContract()
	{
		IImageCodec codec = PngCodec.Instance;
		byte[] png = codec.Encode(new RasterImage(2, 1, new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }));

		Assert.AreEqual(PngCodec.MinHeaderLength, codec.MinHeaderLength);
		Assert.IsTrue(codec.CanRead(png));
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }, codec.Decode(png, maxPixels: 2).Pixels.ToArray());
	}

	[TestMethod]
	public void Instance_APixelBoundBelowTheImage_ThrowsInvalidData()
	{
		byte[] png = PngCodec.Encode(new RasterImage(2, 2, new byte[16]));

		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Instance.Decode(png, maxPixels: 3));
	}

	[TestMethod]
	public void Encode_ANullImage_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => PngCodec.Encode(null!));

	[TestMethod]
	public void Decode_ASideAboveTheMaximum_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(PngTestHelpers.HeaderOnly((uint)RasterImage.MaxSize + 1, 1), maxPixels: int.MaxValue));

	[TestMethod]
	public void Decode_ATextureWiderThanTheFormerBound_IsReadWhenTheCallAllowsItsPixels()
	{
		byte[] png = PngTestHelpers.ZeroImage(width: 9000, height: 2, depth: 8, colorType: 6);

		RasterImage image = PngCodec.Decode(png, maxPixels: 9000 * 2);

		Assert.AreEqual(9000, image.Width);
		Assert.AreEqual(2, image.Height);
	}
}
