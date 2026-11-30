using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp.Tests;

/// <summary>Covers the detection and the reader contract of the BMP codec.</summary>
[TestClass]
public sealed class BmpCodecContractTests
{
	private static byte[] OnePixelBmp() => BmpCodec.Encode(new RasterImage(1, 1, new byte[] { 9, 8, 7, 255 }));

	[TestMethod]
	public void CanDecode_ABmpFile_ReturnsTrue() => Assert.IsTrue(BmpCodec.CanDecode(OnePixelBmp()));

	[TestMethod]
	public void CanDecode_JustTheFewestBytesItNeeds_ReturnsTrue() =>
		Assert.IsTrue(BmpCodec.CanDecode(OnePixelBmp().AsSpan(0, BmpCodec.MinHeaderLength)));

	[TestMethod]
	public void CanDecode_OneByteLessThanItNeeds_ReturnsFalse() =>
		Assert.IsFalse(BmpCodec.CanDecode(OnePixelBmp().AsSpan(0, BmpCodec.MinHeaderLength - 1)));

	[TestMethod]
	public void MinHeaderLength_IsTheFileHeaderAndTheSizeOfTheBitmapHeader() => Assert.AreEqual(14 + 4, BmpCodec.MinHeaderLength);

	[TestMethod]
	public void CanDecode_AnEmptyData_ReturnsFalse() => Assert.IsFalse(BmpCodec.CanDecode([]));

	[TestMethod]
	[DataRow(12u)]
	[DataRow(40u)]
	[DataRow(52u)]
	[DataRow(56u)]
	[DataRow(108u)]
	[DataRow(124u)]
	public void CanDecode_EachHeaderSizeThatTheCodecReads_ReturnsTrue(uint headerSize)
	{
		byte[] file = OnePixelBmp();

		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14), headerSize);

		Assert.IsTrue(BmpCodec.CanDecode(file));
	}

	[TestMethod]
	[DataRow(0u)]
	[DataRow(16u)]
	[DataRow(41u)]
	[DataRow(64u)]
	[DataRow(0xFFFFFFFFu)]
	public void CanDecode_AHeaderSizeThatTheCodecDoesNotRead_ReturnsFalse(uint headerSize)
	{
		byte[] file = OnePixelBmp();

		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14), headerSize);

		Assert.IsFalse(BmpCodec.CanDecode(file));
	}

	[TestMethod]
	public void CanDecode_AnotherFormat_ReturnsFalse() =>
		Assert.IsFalse(BmpCodec.CanDecode([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0, 40, 0, 0, 0]));

	[TestMethod]
	public void Instance_IsTheCodecThroughTheContract()
	{
		IImageCodec codec = BmpCodec.Instance;
		byte[] bmp = codec.Encode(new RasterImage(2, 1, new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }));

		Assert.AreEqual(BmpCodec.MinHeaderLength, codec.MinHeaderLength);
		Assert.IsTrue(codec.CanDecode(bmp));
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }, codec.Decode(bmp, new ImageDecodeOptions { MaxPixels = 2 }).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Instance_APixelBoundBelowTheImage_ReturnsTooLargeWithTheSize()
	{
		byte[] bmp = BmpCodec.Encode(new RasterImage(2, 2, new byte[16]));

		ImageDecodeResult result = BmpCodec.Instance.Decode(bmp, new ImageDecodeOptions { MaxPixels = 3 });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual((2, 2), (result.Width, result.Height));
		Assert.IsNull(result.Image);
	}

	[TestMethod]
	public void Decode_ThroughTheListOfAHost_FindsTheBmpReader()
	{
		byte[] bmp = BmpCodec.Encode(new RasterImage(1, 1, new byte[] { 9, 8, 7, 255 }));

		Assert.AreSequenceEqual(new byte[] { 9, 8, 7, 255 }, ImageDecoderOperations.Decode([BmpCodec.Instance], bmp).GetImage().Pixels.ToArray());
	}
}
