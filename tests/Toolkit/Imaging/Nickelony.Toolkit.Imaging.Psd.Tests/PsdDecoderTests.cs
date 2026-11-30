using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Psd.Tests;

/// <summary>Covers the decoder of the flattened image of PSD and PSB files, its outcomes, its bounds and its detection.</summary>
[TestClass]
public sealed class PsdDecoderTests
{
	private const int Width = 5;
	private const int Height = 3;

	// Every combination of storage and file size: raw and PackBits, PSD and PSB.
	public static IEnumerable<object[]> Storages =>
		new[] { (0, false), (1, false), (0, true), (1, true) }.Select(storage => new object[] { storage.Item1, storage.Item2 });

	private static double Rgb(int channel, int x, int y) =>
		channel switch
		{
			0 => x * 40,
			1 => y * 60,
			2 => 255 - (x * 10),
			3 => 200 - (y * 20),
			_ => 77,
		};

	private static byte[] Rgba(RasterImage image, int x, int y) => image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray();

	private static byte SrgbOfLinear(double linear) =>
		(byte)Math.Round(255 * (linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055));

	[TestMethod]
	[DynamicData(nameof(Storages))]
	public void Decode_AnRgbFileAt8Bits_ReturnsThePixelsWhateverTheStorage(int compression, bool large)
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb, compression, large);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreEqual((Width, Height), (image.Width, image.Height));

		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x < Width; x++)
				Assert.AreSequenceEqual(new[] { (byte)(x * 40), (byte)(y * 60), (byte)(255 - (x * 10)), (byte)255 }, Rgba(image, x, y));
		}
	}

	[TestMethod]
	[DynamicData(nameof(Storages))]
	public void Decode_AnRgbFileAt16Bits_ScalesEachSampleToEightBits(int compression, bool large)
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 16, 3, (c, x, y) => Rgb(c, x, y) * 257, compression, large);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreSequenceEqual(new[] { (byte)120, (byte)60, (byte)225, (byte)255 }, Rgba(image, 3, 1));
	}

	[TestMethod]
	[DynamicData(nameof(Storages))]
	public void Decode_AnRgbFileAt32Bits_EncodesTheLinearLightToSrgb(int compression, bool large)
	{
		double[] levels = [0, 0.5, 1, 0.25];

		byte[] file = PsdTestHelpers.Build(4, 2, 3, 32, 3, (c, x, y) => levels[(x + c + y) % levels.Length], compression, large);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreSequenceEqual(new[] { SrgbOfLinear(0.5), SrgbOfLinear(1), SrgbOfLinear(0.25), (byte)255 }, Rgba(image, 1, 0));
		Assert.AreEqual(188, SrgbOfLinear(0.5));
	}

	[TestMethod]
	[DataRow(8)]
	[DataRow(16)]
	public void Decode_AGrayscaleFile_ReturnsTheGrayInEveryChannel(int depth)
	{
		int factor = depth == 16 ? 257 : 1;
		byte[] file = PsdTestHelpers.Build(Width, Height, 1, depth, 1, (_, x, y) => ((x * 40) + y) * factor);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreSequenceEqual(new[] { (byte)162, (byte)162, (byte)162, (byte)255 }, Rgba(image, 4, 2));
	}

	[TestMethod]
	public void Decode_AGrayscaleFileWithAnAlphaChannel_ReadsTheChannelAfterTheGrayAsAlpha()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 2, 8, 1, (c, x, y) => c == 0 ? x * 40 : 100 + y);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreSequenceEqual(new[] { (byte)80, (byte)80, (byte)80, (byte)102 }, Rgba(image, 2, 2));
	}

	[TestMethod]
	public void Decode_AnRgbFileWithAnAlphaChannelAndASpotChannel_ReadsOnlyTheFirstExtraChannelAsAlpha()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 5, 8, 3, Rgb);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreEqual(200 - 20, Rgba(image, 1, 1)[3]);
		Assert.AreEqual(40, Rgba(image, 1, 1)[0]);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	public void Decode_ACmykFile_ConvertsTheStoredInverseInksWithoutAProfile(int compression)
	{
		// Each pixel stores cyan, magenta, yellow and black as 255 for no ink.
		byte[] file = PsdTestHelpers.Build(
			3,
			1,
			4,
			8,
			4,
			(c, x, _) =>
				x switch
				{
					0 => 255,
					1 => c == 0 ? 0 : 255,
					_ => c == 3 ? 128 : 255,
				},
			compression
		);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreSequenceEqual(new byte[] { 255, 255, 255, 255 }, Rgba(image, 0, 0));
		Assert.AreSequenceEqual(new byte[] { 0, 255, 255, 255 }, Rgba(image, 1, 0));
		Assert.AreSequenceEqual(new byte[] { 128, 128, 128, 255 }, Rgba(image, 2, 0));
	}

	[TestMethod]
	public void Decode_ACmykFileAt16Bits_IsRead()
	{
		byte[] file = PsdTestHelpers.Build(2, 1, 4, 16, 4, (_, x, _) => x == 0 ? 65535 : 0);

		RasterImage image = PsdDecoder.Decode(file).GetImage();

		Assert.AreSequenceEqual(new byte[] { 255, 255, 255, 255 }, Rgba(image, 0, 0));
		Assert.AreSequenceEqual(new byte[] { 0, 0, 0, 255 }, Rgba(image, 1, 0));
	}

	[TestMethod]
	public void Decode_AFileWhoseVersionInfoSaysTheFlattenedCopyIsReal_ReturnsTheImage()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb, resources: PsdTestHelpers.VersionInfo(hasRealMergedData: true));

		Assert.AreEqual(Width, PsdDecoder.Decode(file).GetImage().Width);
	}

	[TestMethod]
	public void Decode_AFileWhoseVersionInfoSaysTheFlattenedCopyIsNotReal_ReturnsNoFlattenedImageWithTheSizeAndTheAdvice()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb, resources: PsdTestHelpers.VersionInfo(hasRealMergedData: false));

		ImageDecodeResult result = PsdDecoder.Decode(file);

		Assert.AreEqual(ImageDecodeOutcome.NoFlattenedImage, result.Outcome);
		Assert.IsNull(result.Image);
		Assert.AreEqual((Width, Height), (result.Width, result.Height));
		Assert.Contains("Maximize Compatibility", result.Detail);
	}

	[TestMethod]
	public void Decode_AFileWithNoVersionInfo_IsTakenToHoldARealCopy()
	{
		byte[] others = [.. PsdTestHelpers.Resource(1005, "Res", [1, 2, 3]), .. PsdTestHelpers.Resource(1036, string.Empty, [4, 5])];

		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb, resources: others);

		Assert.AreEqual(Width, PsdDecoder.Decode(file).GetImage().Width);
	}

	[TestMethod]
	public void Decode_AVersionInfoAfterOtherResourcesOfOddSizesAndNames_IsFound()
	{
		byte[] resources =
		[
			.. PsdTestHelpers.Resource(1005, "odd", [1, 2, 3]),
			.. PsdTestHelpers.Resource(1010, "even", [1, 2, 3, 4]),
			.. PsdTestHelpers.Resource(1011, string.Empty, [9]),
			.. PsdTestHelpers.VersionInfo(hasRealMergedData: false),
		];

		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb, resources: resources);

		Assert.AreEqual(ImageDecodeOutcome.NoFlattenedImage, PsdDecoder.Decode(file).Outcome);
	}

	[TestMethod]
	public void Decode_ColorModeDataAndLayersBeforeTheImageData_AreSkipped()
	{
		byte[] file = PsdTestHelpers.Build(
			Width,
			Height,
			3,
			8,
			3,
			Rgb,
			resources: PsdTestHelpers.VersionInfo(hasRealMergedData: true),
			colorModeData: new byte[768],
			layerSection: new byte[300]
		);

		Assert.AreEqual(Width, PsdDecoder.Decode(file).GetImage().Width);
	}

	[TestMethod]
	[DataRow(0, 1, DisplayName = "the bitmap mode")]
	[DataRow(2, 8, DisplayName = "the indexed mode")]
	[DataRow(7, 8, DisplayName = "the multichannel mode")]
	[DataRow(8, 8, DisplayName = "the duotone mode")]
	[DataRow(9, 8, DisplayName = "the Lab mode")]
	public void Decode_AColorModeThatThisDecoderDoesNotRead_ReturnsUnsupportedWithTheSize(int mode, int depth)
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, depth, mode, (_, _, _) => 0);

		ImageDecodeResult result = PsdDecoder.Decode(file);

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, result.Outcome);
		Assert.AreEqual((Width, Height), (result.Width, result.Height));
	}

	[TestMethod]
	public void Decode_ACmykFileAt32Bits_ReturnsUnsupported() =>
		Assert.AreEqual(ImageDecodeOutcome.Unsupported, PsdDecoder.Decode(PsdTestHelpers.Build(2, 2, 4, 32, 4, (_, _, _) => 0)).Outcome);

	[TestMethod]
	[DataRow(2)]
	[DataRow(3)]
	public void Decode_AZipCompressedImageData_ReturnsUnsupported(int compression)
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb);

		file[PsdTestHelpers.ImageDataOffset(large: false) + 1] = (byte)compression;

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, PsdDecoder.Decode(file).Outcome);
	}

	[TestMethod]
	public void Decode_AnImageWithMorePixelsThanTheBound_ReturnsTooLargeWithTheSize()
	{
		byte[] file = PsdTestHelpers.Build(4, 4, 3, 8, 3, Rgb);

		ImageDecodeResult result = PsdDecoder.Decode(file, new ImageDecodeOptions { MaxPixels = 15 });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual((4, 4), (result.Width, result.Height));
		Assert.AreEqual(4, PsdDecoder.Decode(file, new ImageDecodeOptions { MaxPixels = 16 }).GetImage().Width);
	}

	[TestMethod]
	public void Decode_ASideAboveTheMaximumOfAPsb_ReturnsTooLargeWhateverTheBound()
	{
		byte[] file = PsdTestHelpers.Build(4, 4, 3, 8, 3, Rgb, large: true);

		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(18), 200000);

		ImageDecodeResult result = PsdDecoder.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual(200000, result.Width);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void Decode_AHeaderThatClaimsAHugeImageWithLittleData_IsRefusedBeforeAnythingIsAllocated(bool packBits)
	{
		byte[] file = PsdTestHelpers.Build(2, 2, 3, 8, 3, Rgb, compression: packBits ? 1 : 0);

		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(14), (uint)RasterImage.MaxSize);
		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(18), (uint)RasterImage.MaxSize);

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue }));

		Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	public void Decode_AFileWithFewerChannelsThanItsModeNeeds_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(PsdTestHelpers.Build(2, 2, 2, 8, 3, Rgb)));

	[TestMethod]
	[DataRow(0, 2, 2, 8, 3, DisplayName = "no channel")]
	[DataRow(57, 2, 2, 8, 3, DisplayName = "more channels than the format allows")]
	[DataRow(3, 0, 2, 8, 3, DisplayName = "a width of no pixel")]
	[DataRow(3, 2, 0, 8, 3, DisplayName = "a height of no pixel")]
	[DataRow(3, 2, 2, 12, 3, DisplayName = "a depth that no file has")]
	[DataRow(3, 2, 2, 8, 5, DisplayName = "a color mode that no file has")]
	public void Decode_AHeaderThatTheFormatDoesNotDefine_ThrowsInvalidData(int channels, int width, int height, int depth, int mode)
	{
		byte[] file = PsdTestHelpers.Build(2, 2, 3, 8, 3, Rgb);

		BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(12), (ushort)channels);
		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(14), (uint)height);
		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(18), (uint)width);
		BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(22), (ushort)depth);
		BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(24), (ushort)mode);

		Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(file));
	}

	[TestMethod]
	public void Decode_ASectionLongerThanTheFile_ThrowsInvalidData()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb);

		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(26), 0xFFFFFF);

		Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(file));
	}

	[TestMethod]
	public void Decode_AResourceLongerThanItsSection_ThrowsInvalidData()
	{
		byte[] resources = PsdTestHelpers.Resource(1005, string.Empty, [1, 2, 3, 4]);

		BinaryPrimitives.WriteUInt32BigEndian(resources.AsSpan(8), 100);

		Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb, resources: resources)));
	}

	[TestMethod]
	public void Decode_APackedRowThatEndsBeforeItsPixels_ThrowsInvalidData()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, (_, _, _) => 7, compression: 1);

		// The first row says it packs to two bytes, a run of five, and is made to hold a run of two.
		int table = PsdTestHelpers.ImageDataOffset(large: false) + 2;

		file[table + (3 * 3 * 2)] = 0xFF;

		Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(file));
	}

	[TestMethod]
	public void Decode_AFileWithNoImageDataSection_ThrowsInvalidData()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb);

		Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(file.AsSpan(0, PsdTestHelpers.ImageDataOffset(large: false) + 1)));
	}

	[TestMethod]
	public void Decode_BytesThatAreNoPsd_AreUnrecognized() => Assert.AreEqual(ImageDecodeOutcome.Unrecognized, PsdDecoder.Decode(new byte[100]).Outcome);

	[TestMethod]
	public void MinHeaderLength_IsTheSignatureAndTheVersion() => Assert.AreEqual(6, PsdDecoder.MinHeaderLength);

	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	public void CanDecode_ThePsdAndPsbVersions_ReturnTrueFromSixBytes(int version) =>
		Assert.IsTrue(PsdDecoder.CanDecode([(byte)'8', (byte)'B', (byte)'P', (byte)'S', 0, (byte)version]));

	[TestMethod]
	[DataRow(0)]
	[DataRow(3)]
	[DataRow(0x100)]
	public void CanDecode_AVersionThatNoPsdFileHas_ReturnsFalse(int version) =>
		Assert.IsFalse(PsdDecoder.CanDecode([(byte)'8', (byte)'B', (byte)'P', (byte)'S', (byte)(version >> 8), (byte)version]));

	[TestMethod]
	public void CanDecode_ASignatureOfAnotherFormatOrFiveBytes_ReturnsFalse()
	{
		Assert.IsFalse(PsdDecoder.CanDecode([(byte)'8', (byte)'B', (byte)'P', (byte)'X', 0, 1]));
		Assert.IsFalse(PsdDecoder.CanDecode([(byte)'8', (byte)'B', (byte)'P', (byte)'S', 0]));
	}

	[TestMethod]
	public void Instance_IsTheDecoderThroughTheContract()
	{
		IImageDecoder decoder = PsdDecoder.Instance;
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb);

		Assert.AreEqual(PsdDecoder.MinHeaderLength, decoder.MinHeaderLength);
		Assert.IsTrue(decoder.CanDecode(file));
		Assert.AreEqual(Width, decoder.Decode(file, ImageDecodeOptions.Default).GetImage().Width);
	}

	[TestMethod]
	public void Decode_ANullOptions_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => PsdDecoder.Decode(PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb), null!));

	[TestMethod]
	public void Decode_ThroughTheListOfAHost_ReturnsTheOutcomeOfTheFileWithNoFlattenedImage()
	{
		byte[] file = PsdTestHelpers.Build(Width, Height, 3, 8, 3, Rgb, resources: PsdTestHelpers.VersionInfo(hasRealMergedData: false));

		Assert.AreEqual(ImageDecodeOutcome.NoFlattenedImage, ImageDecoderOperations.Decode([PsdDecoder.Instance], file).Outcome);
	}
}
