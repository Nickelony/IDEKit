namespace Nickelony.Toolkit.ExecutableIcons.Tests;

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
	public void Decode_ACursorFile_ThrowsInvalidData()
	{
		byte[] bytes = IconFileCodec.Encode(new IconImageSet([PeImageTestHelpers.Square(16, 1)]));
		bytes[2] = 2;

		Assert.ThrowsExactly<InvalidDataException>(() => IconFileCodec.Decode(bytes));
	}

	[TestMethod]
	public void Decode_ABufferShorterThanTheHeader_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => IconFileCodec.Decode(new byte[3]));
}
