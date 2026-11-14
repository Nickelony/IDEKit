using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Covers the ICO bytes the codec reads and writes.</summary>
[TestClass]
public sealed class IconFileCodecTests
{
	[TestMethod]
	public void Encode_ThenDecode_ReturnsTheSameImages()
	{
		var icon = new IconImageSet([PeImageTestHelpers.Square(16, 1, 8), PeImageTestHelpers.Square(256, 2)]);

		IconImageSet decoded = IconFileCodec.Decode(IconFileCodec.Encode(icon));

		Assert.HasCount(2, decoded);
		Assert.AreEqual(16, decoded[0].Width);
		Assert.AreEqual(8, decoded[0].BitsPerPixel);
		Assert.AreEqual(256, decoded[1].Height);
		Assert.AreSequenceEqual(icon[1].Data.ToArray(), decoded[1].Data.ToArray());
	}

	[TestMethod]
	public void Encode_A256PixelImage_StoresZeroInTheDirectoryByte()
	{
		byte[] bytes = IconFileCodec.Encode(new IconImageSet([PeImageTestHelpers.Square(256, 1)]));

		Assert.AreEqual(0, bytes[6]);
		Assert.AreEqual(0, bytes[7]);
	}

	[TestMethod]
	public void Decode_ADibImageWithNoDepthInTheDirectory_ReadsTheDepthFromTheBitmapHeader()
	{
		byte[] data = new byte[60];
		data[14] = 24;

		byte[] ico = new byte[22 + data.Length];

		ico[2] = 1;
		ico[4] = 1;
		ico[6] = 16;
		ico[7] = 16;
		ico[14] = (byte)data.Length;
		ico[18] = 22;

		data.CopyTo(ico, 22);

		IconImageSet icon = IconFileCodec.Decode(ico);

		Assert.AreEqual(24, icon[0].BitsPerPixel);
	}

	[TestMethod]
	public void Decode_AnEntryPastTheEndOfTheFile_ThrowsInvalidData()
	{
		byte[] bytes = IconFileCodec.Encode(new IconImageSet([PeImageTestHelpers.Square(16, 1)]));
		Assert.ThrowsExactly<InvalidDataException>(() => IconFileCodec.Decode(bytes.AsSpan(0, bytes.Length - 1)));
	}

	[TestMethod]
	[DataRow(8, 0xFFFFFFFFu, "length")]
	[DataRow(8, 0x80000000u, "length")]
	[DataRow(12, 0xFFFFFFFFu, "offset")]
	[DataRow(12, 0x80000000u, "offset")]
	public void Decode_AnEntryWhoseLengthOrOffsetPassesTheSignedRange_ThrowsInvalidData(int fieldOffset, uint value, string field)
	{
		byte[] bytes = IconFileCodec.Encode(new IconImageSet([PeImageTestHelpers.Square(16, 1)]));
		BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(6 + fieldOffset), value);

		Assert.ThrowsExactly<InvalidDataException>(() => IconFileCodec.Decode(bytes), field);
	}

	[TestMethod]
	public void Decode_ACursorFile_ThrowsInvalidData()
	{
		byte[] bytes = IconFileCodec.Encode(new IconImageSet([PeImageTestHelpers.Square(16, 1)]));
		bytes[2] = 2;

		Assert.ThrowsExactly<InvalidDataException>(() => IconFileCodec.Decode(bytes));
	}

	[TestMethod]
	public void Decode_ABufferShorterThanTheHeader_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => IconFileCodec.Decode(new byte[3]));

	[TestMethod]
	public void Encode_AnImageLargerThanTheDirectoryCanState_ThrowsArgumentException()
	{
		var icon = new IconImageSet([new IconImage(width: 512, height: 512, bitsPerPixel: 32, data: new byte[] { 1 })]);
		Assert.ThrowsExactly<ArgumentException>(() => IconFileCodec.Encode(icon));
	}

	[TestMethod]
	public void Encode_ABitmapAndAPngOfRenderedPixels_DecodeToTheSamePixels()
	{
		byte[] pixels = new byte[48 * 48 * 4];
		new Random(2).NextBytes(pixels);

		var raster = new RasterImage(48, 48, pixels);
		var icon = new IconImageSet([IconImage.FromBitmap(raster), IconImage.FromPng(raster)]);

		IconImageSet decoded = IconFileCodec.Decode(IconFileCodec.Encode(icon));

		Assert.AreSequenceEqual(pixels, decoded[0].Decode().Pixels.ToArray());
		Assert.AreSequenceEqual(pixels, decoded[1].Decode().Pixels.ToArray());
	}
}
