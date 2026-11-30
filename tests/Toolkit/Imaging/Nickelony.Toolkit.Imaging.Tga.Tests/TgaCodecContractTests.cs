namespace Nickelony.Toolkit.Imaging.Tga.Tests;

/// <summary>Covers the detection of a TGA file, which has no signature at its start, and the decoder contract.</summary>
[TestClass]
public sealed class TgaCodecContractTests
{
	private static byte[] OnePixelTga() => TgaCodec.Encode(new RasterImage(1, 1, new byte[] { 9, 8, 7, 255 }));

	[TestMethod]
	public void MinHeaderLength_IsTheHeader() => Assert.AreEqual(18, TgaCodec.MinHeaderLength);

	[TestMethod]
	public void CanDecode_ADataShorterThanTheHeader_ReturnsFalse() => Assert.IsFalse(TgaCodec.CanDecode(OnePixelTga().AsSpan(0, 17)));

	[TestMethod]
	public void CanDecode_JustTheHeaderOfAFileWithAFooter_ReturnsTrueByTheHeader() => Assert.IsTrue(TgaCodec.CanDecode(OnePixelTga().AsSpan(0, 18)));

	[TestMethod]
	public void CanDecode_AWholeFileWhoseHeaderIsNonsenseButWhoseEndIsTheFooter_ReturnsTrue()
	{
		byte[] file = OnePixelTga();

		file[2] = 99;

		Assert.IsTrue(TgaCodec.CanDecode(file));
		Assert.IsFalse(TgaCodec.CanDecode(file.AsSpan(0, 18)), "the start of the same file shows no footer");
	}

	[TestMethod]
	public void CanDecode_AFileWithNoFooterWhoseHeaderMakesSense_ReturnsTrue()
	{
		byte[] file = OnePixelTga();

		Assert.IsTrue(TgaCodec.CanDecode(file.AsSpan(0, file.Length - 26)));
	}

	[TestMethod]
	[DataRow(1, 2, DisplayName = "a color map type of 2")]
	[DataRow(2, 0, DisplayName = "an image type of 0")]
	[DataRow(2, 4, DisplayName = "an image type of 4")]
	[DataRow(2, 12, DisplayName = "an image type of 12")]
	[DataRow(16, 5, DisplayName = "a depth of 5")]
	[DataRow(16, 12, DisplayName = "a depth of 12")]
	[DataRow(16, 64, DisplayName = "a depth of 64")]
	public void CanDecode_AHeaderThatNoTgaFileHas_ReturnsFalse(int offset, int value)
	{
		byte[] header = OnePixelTga()[..18];

		header[offset] = (byte)value;

		Assert.IsFalse(TgaCodec.CanDecode(header));
	}

	[TestMethod]
	public void CanDecode_ASizeOfNoPixel_ReturnsFalse()
	{
		byte[] header = OnePixelTga()[..18];

		header[12] = 0;
		header[13] = 0;

		Assert.IsFalse(TgaCodec.CanDecode(header));
	}

	[TestMethod]
	public void CanDecode_AColorMappedImageWithNoColorMap_ReturnsFalse()
	{
		byte[] header = OnePixelTga()[..18];

		header[2] = 1;

		Assert.IsFalse(TgaCodec.CanDecode(header));
	}

	[TestMethod]
	public void CanDecode_AColorMapWhoseFirstEntryIsNotBelowItsLength_ReturnsFalse()
	{
		byte[] header = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false)[..18];

		header[3] = 6;

		Assert.IsFalse(TgaCodec.CanDecode(header));
	}

	[TestMethod]
	public void CanDecode_AnotherFormat_ReturnsFalse() =>
		Assert.IsFalse(TgaCodec.CanDecode([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0]));

	[TestMethod]
	public void Instance_IsTheCodecThroughTheContract()
	{
		IImageCodec codec = TgaCodec.Instance;
		byte[] tga = codec.Encode(new RasterImage(2, 1, new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }));

		Assert.AreEqual(TgaCodec.MinHeaderLength, codec.MinHeaderLength);
		Assert.IsTrue(codec.CanDecode(tga));
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }, codec.Decode(tga, new ImageDecodeOptions { MaxPixels = 2 }).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Instance_APixelBoundBelowTheImage_ReturnsTooLargeWithTheSize()
	{
		byte[] tga = TgaCodec.Encode(new RasterImage(2, 2, new byte[16]));

		ImageDecodeResult result = TgaCodec.Instance.Decode(tga, new ImageDecodeOptions { MaxPixels = 3 });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual((2, 2), (result.Width, result.Height));
	}

	[TestMethod]
	public void Decode_ANullOptions_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => TgaCodec.Decode(OnePixelTga(), null!));

	[TestMethod]
	public void Decode_ThroughTheListOfAHost_FindsTheTgaDecoderLast()
	{
		byte[] tga = OnePixelTga();

		Assert.AreSame(TgaCodec.Instance, ImageDecoderOperations.Find([TgaCodec.Instance], tga));
		Assert.AreSequenceEqual(new byte[] { 9, 8, 7, 255 }, ImageDecoderOperations.Decode([TgaCodec.Instance], tga).GetImage().Pixels.ToArray());
	}
}
