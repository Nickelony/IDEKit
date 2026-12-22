using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Pcx.Tests;

/// <summary>Covers the decoder of PCX files in both forms, its bounds and its detection.</summary>
[TestClass]
public sealed class PcxDecodeTests
{
	// The widths 1 to 6 give a scanline that fills its even length and one that leaves a byte of padding.
	public static IEnumerable<object[]> Widths => Enumerable.Range(1, 6).Select(width => new object[] { width });

	private static byte[] PaletteColor(int index)
	{
		byte[] palette = PcxTestHelpers.Palette();

		return [palette[index * 3], palette[(index * 3) + 1], palette[(index * 3) + 2], 255];
	}

	[TestMethod]
	[DynamicData(nameof(Widths))]
	public void Decode_AnEightBitFile_ReadsThePaletteColorOfEachPixel(int width)
	{
		byte[] file = PcxTestHelpers.BuildIndexed(width, 4, (x, y) => (x * 40) + (y * 3) + 1);

		RasterImage image = PcxCodec.Decode(file).GetImage();

		Assert.AreEqual(width, image.Width);
		Assert.AreEqual(4, image.Height);

		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < width; x++)
				Assert.AreSequenceEqual(PaletteColor((x * 40) + (y * 3) + 1), image.Pixels.Slice(((y * width) + x) * 4, 4).ToArray());
		}
	}

	[TestMethod]
	[DynamicData(nameof(Widths))]
	public void Decode_ATwentyFourBitFile_JoinsTheThreePlanesOfEachScanline(int width)
	{
		byte[] file = PcxTestHelpers.BuildPlanar(width, 4, (x, y) => [(byte)(x * 30), (byte)(y * 60), (byte)(255 - x)]);

		RasterImage image = PcxCodec.Decode(file).GetImage();

		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < width; x++)
				Assert.AreSequenceEqual(new byte[] { (byte)(x * 30), (byte)(y * 60), (byte)(255 - x), 255 }, image.Pixels.Slice(((y * width) + x) * 4, 4).ToArray());
		}
	}

	[TestMethod]
	public void Decode_AFileWhoseScanlinesAreLongerThanTheImageIsWide_IgnoresThePadding()
	{
		byte[] file = PcxTestHelpers.BuildIndexed(3, 2, (x, y) => (x * 2) + y, bytesPerLine: 8);

		RasterImage image = PcxCodec.Decode(file).GetImage();

		Assert.AreEqual(3, image.Width);
		Assert.AreSequenceEqual(PaletteColor(4), image.Pixels.Slice(2 * 4, 4).ToArray());
	}

	[TestMethod]
	public void Decode_AnIndexThatReadsAsARunItself_IsStoredAsARunOfOne()
	{
		byte[] file = PcxTestHelpers.BuildIndexed(2, 1, (x, _) => 0xC5 + x);

		RasterImage image = PcxCodec.Decode(file).GetImage();

		Assert.AreSequenceEqual(PaletteColor(0xC5), image.Pixels.Slice(0, 4).ToArray());
		Assert.AreSequenceEqual(PaletteColor(0xC6), image.Pixels.Slice(4, 4).ToArray());
	}

	[TestMethod]
	public void Decode_ARunThatReachesPastTheLastScanline_IsCutThere()
	{
		byte[] header = PcxTestHelpers.Header(width: 2, height: 1, bitsPerPixel: 8, planes: 1, bytesPerLine: 2);
		byte[] file = [.. header, 0xFF, 7, 0x0C, .. PcxTestHelpers.Palette()];

		RasterImage image = PcxCodec.Decode(file).GetImage();

		Assert.AreSequenceEqual(PaletteColor(7), image.Pixels.Slice(4, 4).ToArray());
	}

	[TestMethod]
	public void Decode_AnEightBitFileWithNoPaletteMarker_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(PcxTestHelpers.BuildIndexed(3, 2, (x, y) => x + y, marker: false)));

	[TestMethod]
	public void Decode_AnEightBitFileWithNoPalette_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(PcxTestHelpers.BuildIndexed(3, 2, (x, y) => x + y, palette: false)));

	[TestMethod]
	[DataRow(1, 1, DisplayName = "1 bit to a pixel")]
	[DataRow(4, 1, DisplayName = "4 bits to a pixel")]
	[DataRow(2, 1, DisplayName = "2 bits to a pixel")]
	[DataRow(8, 4, DisplayName = "four planes")]
	[DataRow(8, 2, DisplayName = "two planes")]
	public void Decode_AFormThatThisDecoderDoesNotRead_ReturnsUnsupportedWithTheSize(int bitsPerPixel, int planes)
	{
		byte[] file = [.. PcxTestHelpers.Header(width: 9, height: 5, bitsPerPixel, planes, bytesPerLine: 10), .. new byte[50]];

		ImageDecodeResult result = PcxCodec.Decode(file);

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, result.Outcome);
		Assert.AreEqual((9, 5), (result.Width, result.Height));
	}

	[TestMethod]
	public void Decode_AnImageWithMorePixelsThanTheBound_ReturnsTooLargeWithTheSize()
	{
		byte[] file = PcxTestHelpers.BuildIndexed(4, 4, (x, y) => x + y);

		ImageDecodeResult result = PcxCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 15 });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual((4, 4), (result.Width, result.Height));
		Assert.AreEqual(4, PcxCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 16 }).GetImage().Width);
	}

	[TestMethod]
	public void Decode_ASideAboveTheMaximum_ReturnsTooLargeWhateverTheBound()
	{
		byte[] file = PcxTestHelpers.BuildIndexed(4, 4, (x, y) => x + y);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(8), (ushort)RasterImage.MaxSize);

		ImageDecodeResult result = PcxCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual(RasterImage.MaxSize + 1, result.Width);
	}

	[TestMethod]
	public void Decode_AHeaderThatClaimsAHugeImageWithLittleData_IsRefusedBeforeAnythingIsAllocated()
	{
		byte[] file = [.. PcxTestHelpers.Header(RasterImage.MaxSize, RasterImage.MaxSize, 8, 3, RasterImage.MaxSize), 0xFF, 1];

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue }));

		Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	[DataRow(3, 5000, 65534)]
	[DataRow(1, 16384, 65535)]
	[DataRow(3, 100, 65535)]
	public void Decode_ALongScanlineOverAFewPixels_IsRefusedBeforeTheScanlinesAreAllocated(int planes, int height, int bytesPerLine)
	{
		byte[] file = [.. PcxTestHelpers.Header(1, height, 8, planes, bytesPerLine), 0xFF, 1];

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(file));

		Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	public void Decode_ALegalFileAboveTheFloorAtTheBestRatioOfTheFormat_StillDecodes()
	{
		// 2100 by 2100 indexes are 4.4 million scanline bytes, above the floor of 4 MiB, and one flat color packs as runs of 63 in two bytes each.
		byte[] file = PcxTestHelpers.BuildIndexed(2100, 2100, (_, _) => 5);

		Assert.IsGreaterThan(1 << 22, 2100 * 2100);
		Assert.IsGreaterThanOrEqualTo(2100 * 2100, file.Length * 32);

		RasterImage image = PcxCodec.Decode(file).GetImage();

		Assert.AreEqual((2100, 2100), (image.Width, image.Height));
		Assert.AreSequenceEqual(new byte[] { 5, 250, 35, 255 }, image.Pixels.Span.Slice((2099 * 2100 * 4) + (2099 * 4), 4).ToArray());
	}

	[TestMethod]
	public void Decode_AWindowOfNoPixel_ThrowsInvalidData()
	{
		byte[] file = PcxTestHelpers.BuildIndexed(4, 4, (x, y) => x + y);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), 9);

		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(file));
	}

	[TestMethod]
	public void Decode_AScanlineShorterThanTheImageIsWide_ThrowsInvalidData()
	{
		byte[] file = PcxTestHelpers.BuildIndexed(4, 4, (x, y) => x + y);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(66), 2);

		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(file));
	}

	[TestMethod]
	public void Decode_AScanlineLengthThatNoImageCouldHold_ThrowsInvalidData()
	{
		byte[] file = PcxTestHelpers.BuildPlanar(4, 4, (x, y) => [1, 2, 3]);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(66), 0xFFFE);
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(10), 16000);

		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue }));
	}

	[TestMethod]
	public void Decode_A24BitFileCutByOneByte_KeepsEveryRowButTheLast()
	{
		byte[] file = PcxTestHelpers.BuildPlanar(5, 4, (x, y) => [(byte)((x * 9) + 1), (byte)((y * 9) + 1), 100]);

		RasterImage image = PcxCodec.Instance.DecodeIncomplete(file[..^1]);

		Assert.AreEqual(3, PcxTestHelpers.CountKeptRows(image, PcxCodec.Decode(file).GetImage(), "cut by one byte"));
		Assert.AreEqual("The PCX file ends before its last scanline.", PcxCodec.Decode(file[..^1]).Message);
	}

	[TestMethod]
	public void Decode_A24BitFileCutByTwoRows_KeepsTheRowsBefore()
	{
		// The rows start with a color that their padding never repeats, so no run crosses a row and the first two rows of the
		// file are the scanlines of a file of two rows.
		static byte[] Color(int x, int y) => [(byte)((x * 9) + 1), (byte)((y * 9) + 1), 100];

		byte[] file = PcxTestHelpers.BuildPlanar(5, 4, Color);
		byte[] twoRows = PcxTestHelpers.BuildPlanar(5, 2, Color);

		RasterImage image = PcxCodec.Instance.DecodeIncomplete(file[..twoRows.Length]);

		Assert.AreEqual(2, PcxTestHelpers.CountKeptRows(image, PcxCodec.Decode(file).GetImage(), "cut by two rows"));
	}

	[TestMethod]
	public void Decode_A24BitFileCutAfterTheCountOfARun_KeepsTheRowsBeforeTheRun()
	{
		byte[] file = PcxTestHelpers.BuildPlanar(5, 4, (x, y) => [(byte)((x * 9) + 1), (byte)((y * 9) + 1), 100]);
		// No color of the picture has the two top bits set, so the last such byte counts a run, the plane of blue in the last row.
		int lastRun = Array.FindLastIndex(file, value => (value & 0xC0) == 0xC0);

		RasterImage image = PcxCodec.Instance.DecodeIncomplete(file[..(lastRun + 1)]);

		Assert.AreEqual(3, PcxTestHelpers.CountKeptRows(image, PcxCodec.Decode(file).GetImage(), "cut inside a run"));
		Assert.AreEqual("A run of the PCX file is truncated.", PcxCodec.Decode(file[..(lastRun + 1)]).Message);
	}

	[TestMethod]
	public void Decode_An8BitFileCutAmongItsScanlines_ThrowsBecauseItsPaletteIsGone()
	{
		byte[] file = PcxTestHelpers.BuildIndexed(5, 4, (x, y) => (x * 3) + y);
		byte[] cut = file[..(PcxTestHelpers.HeaderLength + 4)];

		InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(cut));

		Assert.AreEqual("The PCX file ends before its last scanline.", thrown.Message);
	}

	[TestMethod]
	public void Decode_ATruncatedHeader_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(PcxTestHelpers.BuildIndexed(4, 4, (x, y) => x + y).AsSpan(0, 100)));

	[TestMethod]
	public void Decode_BytesThatAreNoPcx_AreUnrecognized() => Assert.AreEqual(ImageDecodeOutcome.Unrecognized, PcxCodec.Decode(new byte[300]).Outcome);

	[TestMethod]
	public void MinHeaderBytes_IsTheFirstFourBytes() => Assert.AreEqual(4, PcxCodec.MinHeaderBytes);

	[TestMethod]
	[DataRow(0)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(4)]
	[DataRow(5)]
	public void CanDecode_AHeaderOfEachVersion_ReturnsTrueFromFourBytes(int version) =>
		Assert.IsTrue(PcxCodec.CanDecode(PcxTestHelpers.Header(3, 3, 8, 1, 4, version)[..4]));

	[TestMethod]
	[DataRow(0, 0x0B, DisplayName = "another manufacturer")]
	[DataRow(1, 1, DisplayName = "the version 1")]
	[DataRow(1, 6, DisplayName = "a version above 5")]
	[DataRow(2, 0, DisplayName = "no run-length encoding")]
	[DataRow(3, 3, DisplayName = "a bit depth of 3")]
	[DataRow(3, 16, DisplayName = "a bit depth of 16")]
	public void CanDecode_AHeaderThatNoPcxFileHas_ReturnsFalse(int offset, int value)
	{
		byte[] header = PcxTestHelpers.Header(3, 3, 8, 1, 4)[..4];

		header[offset] = (byte)value;

		Assert.IsFalse(PcxCodec.CanDecode(header));
	}

	[TestMethod]
	public void CanDecode_ThreeBytes_ReturnsFalse() => Assert.IsFalse(PcxCodec.CanDecode(PcxTestHelpers.Header(3, 3, 8, 1, 4)[..3]));

	[TestMethod]
	public void Instance_IsTheCodecThroughTheContract()
	{
		IImageCodec codec = PcxCodec.Instance;
		byte[] pcx = codec.Encode(new RasterImage(2, 1, new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }));

		Assert.AreEqual(PcxCodec.MinHeaderBytes, codec.MinHeaderBytes);
		Assert.IsTrue(codec.CanDecode(pcx));
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }, codec.Decode(pcx, new ImageDecodeOptions { MaxPixels = 2 }).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_ANullOptions_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => PcxCodec.Decode(PcxTestHelpers.BuildIndexed(2, 2, (x, y) => x), null!));

	[TestMethod]
	public void Decode_ThroughTheListOfAHost_FindsThePcxDecoder() =>
		Assert.AreEqual(3, ImageDecoderOperations.Decode([PcxCodec.Instance], PcxTestHelpers.BuildIndexed(3, 2, (x, y) => x)).GetImage().Width);
}
