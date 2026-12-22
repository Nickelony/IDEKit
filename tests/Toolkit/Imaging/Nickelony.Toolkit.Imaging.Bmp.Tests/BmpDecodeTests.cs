using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp.Tests;

/// <summary>Covers the decoder of BMP files and bare bitmaps at every depth, header and storage form it reads.</summary>
[TestClass]
public sealed class BmpDecodeTests
{
	private const int Width = 5;
	private const int Height = 4;

	// The widths 1 to 5 give each padding that a row of 24 bits needs, from none to three bytes.
	public static IEnumerable<object[]> PaddingWidths => Enumerable.Range(1, 5).Select(width => new object[] { width });

	private static byte Scale(uint value, int bits) => (byte)(((value * 255) + (((1u << bits) - 1) / 2)) / ((1u << bits) - 1));

	private static void AssertPixels(RasterImage image, Func<int, int, byte[]> expected, string? label = null)
	{
		for (int y = 0; y < image.Height; y++)
		{
			for (int x = 0; x < image.Width; x++)
				Assert.AreSequenceEqual(expected(x, y), BmpTestHelpers.Pixel(image, x, y), $"{label} at {x},{y}");
		}
	}

	[TestMethod]
	[DynamicData(nameof(PaddingWidths))]
	public void Decode_A24BitBitmap_ReadsEveryRowWhateverItsPadding(int width)
	{
		byte[] file = BmpTestHelpers.BuildFile(width, Height, depth: 24);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		Assert.AreEqual(width, image.Width);
		Assert.AreEqual(Height, image.Height);

		AssertPixels(image, (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)));
	}

	[TestMethod]
	public void Decode_ATopDownBitmap_KeepsTheRowOrderOfTheFile()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24, topDown: true);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)));
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(4)]
	[DataRow(8)]
	public void Decode_APaletteBitmap_ReadsThePaletteColors(int depth)
	{
		uint[] palette = depth == 1 ? [0xFF0000, 0x00FF00] : [0xFF0000, 0x00FF00, 0x0000FF, 0x123456];

		byte[] file = BmpTestHelpers.BuildFile(width: 9, height: 3, depth, pixel: (x, y) => (uint)((x + y) % palette.Length), palette);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(palette[(x + y) % palette.Length]));
	}

	[TestMethod]
	public void Decode_AFullPaletteOf256Colors_ReadsEveryIndex()
	{
		uint[] palette = [.. Enumerable.Range(0, 256).Select(i => (uint)((i << 16) | ((255 - i) << 8) | (i / 2)))];

		byte[] file = BmpTestHelpers.BuildFile(width: 16, height: 16, depth: 8, pixel: (x, y) => (uint)((y * 16) + x), palette);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(palette[(y * 16) + x]));
	}

	[TestMethod]
	public void Decode_APaletteWithFewerColorsThanTheDepthAllows_ThrowsInvalidDataForAnIndexBeyondIt()
	{
		uint[] palette = [0xFF0000, 0x00FF00, 0x0000FF];

		byte[] fits = BmpTestHelpers.BuildFile(width: 4, height: 1, depth: 8, pixel: (x, _) => (uint)(x % 3), palette);
		byte[] beyond = BmpTestHelpers.BuildFile(width: 4, height: 1, depth: 8, pixel: (x, _) => (uint)x, palette);

		Assert.AreEqual(4, BmpCodec.Decode(fits).GetImage().Width);
		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(beyond).GetImage());
	}

	[TestMethod]
	public void Decode_A16BitBitmapWithoutMasks_ReadsFiveBitsPerChannel()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 3, height: 1, depth: 16, pixel: (x, _) => new uint[] { 0x7C00, 0x03E0, 0x4210 }[x]);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFF0000), BmpTestHelpers.Pixel(image, 0, 0));
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0x00FF00), BmpTestHelpers.Pixel(image, 1, 0));
		Assert.AreSequenceEqual(new byte[] { Scale(16, 5), Scale(16, 5), Scale(16, 5), 255 }, BmpTestHelpers.Pixel(image, 2, 0));
	}

	[TestMethod]
	public void Decode_A16BitBitmapWithTheMasksOf565_ReadsSixBitsOfGreen()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			width: 2,
			height: 1,
			depth: 16,
			pixel: (x, _) => x == 0 ? 0xF800u : 0x8410u,
			masks: [0xF800, 0x07E0, 0x001F]
		);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFF0000), BmpTestHelpers.Pixel(image, 0, 0));
		Assert.AreSequenceEqual(new byte[] { Scale(16, 5), Scale(32, 6), Scale(16, 5), 255 }, BmpTestHelpers.Pixel(image, 1, 0));
	}

	[TestMethod]
	[DataRow(40, 6u, DisplayName = "an info header with four masks after it")]
	[DataRow(56, 3u, DisplayName = "a header with the alpha mask inside it")]
	[DataRow(108, 3u, DisplayName = "a version 4 header")]
	[DataRow(124, 3u, DisplayName = "a version 5 header")]
	public void Decode_A16BitBitmapWithAnAlphaMask_ReadsTheAlpha(int headerLength, uint compression)
	{
		byte[] file = BmpTestHelpers.BuildFile(
			width: 2,
			height: 1,
			depth: 16,
			pixel: (x, _) => x == 0 ? 0x8000u | 0x7C00u : 0x001Fu,
			masks: [0x7C00, 0x03E0, 0x001F, 0x8000],
			compression: compression,
			headerLength: headerLength
		);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFF0000), BmpTestHelpers.Pixel(image, 0, 0));
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0x0000FF, alpha: 0), BmpTestHelpers.Pixel(image, 1, 0));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWhoseUnusedByteIsZero_IsOpaque()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 32);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWithAlphaBytes_ReadsTheAlpha()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 32, pixel: (x, y) => ((uint)((x * 50) + y) << 24) | BmpTestHelpers.ColorOf(x, y));

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y), (byte)((x * 50) + y)));
	}

	[TestMethod]
	[DataRow(40, 6u, DisplayName = "an info header with four masks after it")]
	[DataRow(56, 3u, DisplayName = "a header with the alpha mask inside it")]
	[DataRow(108, 3u, DisplayName = "a version 4 header")]
	[DataRow(124, 3u, DisplayName = "a version 5 header")]
	public void Decode_A32BitBitmapWithBitFieldMasksAndAlpha_ReadsTheAlpha(int headerLength, uint compression)
	{
		byte[] file = BmpTestHelpers.BuildFile(
			Width,
			Height,
			depth: 32,
			pixel: (x, y) => ((uint)((x * 50) + y + 1) << 24) | BmpTestHelpers.ColorOf(x, y),
			masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000],
			compression: compression,
			headerLength: headerLength
		);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y), (byte)((x * 50) + y + 1)));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWithMasksThatLeaveTheTopByteUnused_IsOpaqueWhateverThatByteHolds()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			Width,
			Height,
			depth: 32,
			pixel: (x, y) => 0x7F000000u | BmpTestHelpers.ColorOf(x, y),
			masks: [0x00FF0000, 0x0000FF00, 0x000000FF]
		);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWithAnAlphaMaskWhoseBytesAreAllZero_IsTransparent()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			Width,
			Height,
			depth: 32,
			masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000],
			headerLength: 108
		);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y), alpha: 0));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWithMasksInAnotherByteOrder_ReadsEachChannelFromItsMask()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			width: 2,
			height: 1,
			depth: 32,
			pixel: (x, _) => x == 0 ? 0x11223344u : 0xAABBCCDDu,
			masks: [0xFF000000, 0x00FF0000, 0x0000FF00, 0x000000FF]
		);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		Assert.AreSequenceEqual(new byte[] { 0x11, 0x22, 0x33, 0x44 }, BmpTestHelpers.Pixel(image, 0, 0));
		Assert.AreSequenceEqual(new byte[] { 0xAA, 0xBB, 0xCC, 0xDD }, BmpTestHelpers.Pixel(image, 1, 0));
	}

	[TestMethod]
	public void Decode_ABitmapWithTheOs2Header_ReadsTheColorsAndThePalette()
	{
		byte[] plain = BmpTestHelpers.BuildFile(width: 3, height: 2, depth: 24, headerLength: 12);

		uint[] palette = [0x112233, 0x445566, 0x778899];

		byte[] indexed = BmpTestHelpers.BuildFile(
			width: 3,
			height: 2,
			depth: 8,
			pixel: (x, y) => (uint)((x + y) % 3),
			palette: [.. palette, .. new uint[253]],
			headerLength: 12
		);

		AssertPixels(BmpCodec.Decode(plain).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)), "24 bits");
		AssertPixels(BmpCodec.Decode(indexed).GetImage(), (x, y) => BmpTestHelpers.Rgba(palette[(x + y) % 3]), "8 bits");
	}

	[TestMethod]
	public void Decode_ABitmapOfAnOdd1BitWidth_ReadsEveryColumn()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 35, height: 2, depth: 1, pixel: (x, y) => (uint)((x + y) % 2), palette: [0x000000, 0xFFFFFF]);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba((x + y) % 2 == 0 ? 0x000000u : 0xFFFFFFu));
	}

	[TestMethod]
	public void Decode_AFileWhoseDataStartsAfterAGap_ReadsThePixelsAtTheOffsetOfTheFileHeader()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			Width,
			Height,
			depth: 8,
			pixel: (x, y) => (uint)((x + y) % 2),
			palette: [0x102030, 0x405060],
			paletteGap: 24
		);

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba((x + y) % 2 == 0 ? 0x102030u : 0x405060u));
	}

	[TestMethod]
	public void Decode_AFileWhoseDataStartCutsThePaletteShort_KeepsTheEntriesThatFit()
	{
		uint[] palette = [.. Enumerable.Range(0, 256).Select(i => (uint)i)];

		byte[] file = BmpTestHelpers.BuildFile(width: 4, height: 1, depth: 8, pixel: (x, _) => (uint)x, palette);

		// The header says 256 entries, and the data starts after the fourth.
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(10), 14 + 40 + (4 * 4));

		file = [.. file.Take(14 + 40 + (4 * 4)), .. file.Skip(14 + 40 + (256 * 4))];

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, _) => BmpTestHelpers.Rgba((uint)x));
	}

	[TestMethod]
	public void Decode_AFileWithBytesAfterThePixelRows_IgnoresThem()
	{
		byte[] file = [.. BmpTestHelpers.BuildFile(Width, Height, depth: 24), .. new byte[37]];

		AssertPixels(BmpCodec.Decode(file).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)));
	}

	[TestMethod]
	public void DecodeDib_ABitmapWithNoFileHeader_ReadsThePixelsAndTellsWhereTheyEnd()
	{
		byte[] dib = BmpTestHelpers.BuildDib(Width, Height, depth: 24);

		RasterImage image = BmpCodec.DecodeDib(dib, new ImageDecodeOptions { MaxPixels = Width * Height }, out int bytesConsumed).GetImage();

		Assert.AreEqual(dib.Length, bytesConsumed);

		AssertPixels(image, (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)));
	}

	[TestMethod]
	public void DecodeDib_BytesAfterThePixelRows_StayOutsideTheBytesConsumed()
	{
		byte[] dib = BmpTestHelpers.BuildDib(Width, Height, depth: 24);
		byte[] withMask = [.. dib, .. new byte[24]];

		RasterImage image = BmpCodec.DecodeDib(withMask, new ImageDecodeOptions { MaxPixels = Width * Height }, out int bytesConsumed).GetImage();

		Assert.AreEqual(dib.Length, bytesConsumed);
		Assert.AreEqual(Height, image.Height);
		Assert.AreEqual(Height, BmpCodec.DecodeDib(withMask).GetImage().Height);
	}

	[TestMethod]
	public void DecodeDib_APaletteBitmap_PutsThePixelsAfterThePalette()
	{
		byte[] dib = BmpTestHelpers.BuildDib(Width, Height, depth: 4, pixel: (x, y) => (uint)((x + y) % 2), palette: [0x010203, 0x040506]);

		_ = BmpCodec.DecodeDib(dib, new ImageDecodeOptions { MaxPixels = Width * Height }, out int bytesConsumed).GetImage();

		Assert.AreEqual(dib.Length, bytesConsumed);
		Assert.AreEqual(40 + (2 * 4) + (4 * Height), bytesConsumed);
	}

	[TestMethod]
	public void DecodeDib_A24BitBitmapWithAHugePaletteLength_IgnoresTheLength()
	{
		byte[] dib = BmpTestHelpers.BuildDib(Width, Height, depth: 24, colorsUsed: 0xFFFFFFFF);

		AssertPixels(BmpCodec.DecodeDib(dib).GetImage(), (x, y) => BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)));
	}

	[TestMethod]
	public void DecodeDib_ANullOptions_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => BmpCodec.DecodeDib(BmpTestHelpers.BuildDib(1, 1, 24), null!, out _));

	[TestMethod]
	public void Decode_AMaxPixelsBelowOne_ThrowsArgumentOutOfRange() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BmpCodec.Decode(BmpTestHelpers.BuildFile(1, 1, 24), new ImageDecodeOptions { MaxPixels = 0 }).GetImage());

	[TestMethod]
	public void Decode_AnImageOfExactlyMaxPixels_IsReadAndOneMorePixelIsRefused()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 10, height: 10, depth: 24);

		Assert.AreEqual(10, BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 100 }).GetImage().Width);
		Assert.AreEqual(ImageDecodeOutcome.TooLarge, BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 99 }).Outcome);
	}

	[TestMethod]
	public void Decode_AnImageAboveTheDefaultMaxPixelsButWithinTheGivenOnes_IsRead()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 4097, height: 4097, depth: 1, palette: [0, 0xFFFFFF], pixel: (_, _) => 0u);

		ImageDecodeResult refused = BmpCodec.Decode(file);

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, refused.Outcome);
		Assert.AreEqual((4097, 4097), (refused.Width, refused.Height));
		Assert.AreEqual(4097, BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 4097 * 4097 }).GetImage().Height);
	}

	[TestMethod]
	public void Decode_ATextureWiderThanTheFormerBound_IsReadWhenTheCallAllowsItsPixels()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 9000, height: 2, depth: 1, palette: [0, 0xFFFFFF], pixel: (_, _) => 1u);

		RasterImage image = BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 9000 * 2 }).GetImage();

		Assert.AreEqual(9000, image.Width);
	}

	[TestMethod]
	public void Decode_AHeaderThatClaimsAHugeImageWithNoData_IsRefusedBeforeAnythingIsAllocated()
	{
		byte[] header = BmpTestHelpers.BuildFile(width: RasterImage.MaxSize, height: RasterImage.MaxSize, depth: 24, rawRows: []);

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(header, new ImageDecodeOptions { MaxPixels = int.MaxValue }));

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.IsLessThan(1L << 20, allocated, $"The refusal allocated {allocated:N0} bytes.");
	}

	[TestMethod]
	public void Decode_ASparseRunLengthBitmapBelowAMillionPixels_IsReadAsTransparent()
	{
		byte[] tiny = BmpTestHelpers.BuildFile(width: 64, height: 64, depth: 8, palette: [0x000000], compression: 1, rawRows: [0, 1]);

		// A large sprite whose empty rows are skipped with jumps of 255 columns and 255 rows.
		byte[] sprite = BmpTestHelpers.BuildFile(
			width: 640,
			height: 480,
			depth: 8,
			palette: [0x000000, 0xFF0000],
			compression: 1,
			rawRows: [0, 2, 0, 255, 0, 2, 0, 255, 1, 1, 0, 1]
		);

		RasterImage image = BmpCodec.Decode(tiny).GetImage();

		Assert.AreEqual(64, image.Width);
		Assert.IsTrue(image.Pixels.Span.ToArray().All(value => value == 0));
		Assert.AreEqual(480, BmpCodec.Decode(sprite).GetImage().Height);
	}

	[TestMethod]
	public void Decode_ARunLengthBitmapThatClaimsAHugeImageWithLittleData_IsRefusedBeforeAnythingIsAllocated()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			width: RasterImage.MaxSize,
			height: RasterImage.MaxSize,
			depth: 8,
			palette: [0x000000],
			compression: 1,
			rawRows: [0, 1]
		);

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue }).GetImage());

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.IsLessThan(1L << 20, allocated, $"The refusal allocated {allocated:N0} bytes.");
	}

	[TestMethod]
	[DataRow(0x80000000u, 1u)]
	[DataRow(0xFFFFFFFFu, 1u)]
	[DataRow(0u, 1u)]
	[DataRow(1u, 0u)]
	public void Decode_AHeaderWithAZeroOrNegativeWidthOrNoHeight_ThrowsInvalidData(uint width, uint height)
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 1, height: 1, depth: 24);

		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14 + 4), width);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14 + 8), height);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file));
	}

	[TestMethod]
	[DataRow(16385u, 1u, 16385, 1)]
	[DataRow(1u, 16385u, 1, 16385)]
	[DataRow(1u, 0x80000001u, 1, int.MaxValue)]
	[DataRow(1u, 0x80000000u, 1, int.MaxValue)]
	public void Decode_AHeaderWithASideAboveTheMaximum_ReturnsTooLargeWithTheSizeOfTheHeader(uint width, uint height, int expectedWidth, int expectedHeight)
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 1, height: 1, depth: 24);

		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14 + 4), width);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14 + 8), height);

		ImageDecodeResult result = BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual(expectedWidth, result.Width);
		Assert.AreEqual(expectedHeight, result.Height);
	}

	[TestMethod]
	public void Decode_AnImageWithTheLargestSideInOneRow_IsRead()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: RasterImage.MaxSize, height: 1, depth: 1, palette: [0, 0xFFFFFF], pixel: (x, _) => (uint)(x % 2));

		RasterImage image = BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = RasterImage.MaxSize }).GetImage();

		Assert.AreEqual(RasterImage.MaxSize, image.Width);
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFFFFFF), BmpTestHelpers.Pixel(image, RasterImage.MaxSize - 1, 0));
	}

	[TestMethod]
	[DataRow(4u, DisplayName = "a JPEG compression")]
	[DataRow(5u, DisplayName = "a PNG compression")]
	[DataRow(11u, DisplayName = "a CMYK compression")]
	public void Decode_ACompressionThatThisCodecDoesNotRead_ReturnsUnsupportedWithTheSize(uint compression)
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24, compression: compression);

		ImageDecodeResult result = BmpCodec.Decode(file);

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, result.Outcome);
		Assert.AreEqual((Width, Height), (result.Width, result.Height));
		Assert.IsNull(result.Image);
	}

	[TestMethod]
	public void Decode_ACompressionThatNoSpecificationNames_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24, compression: 99);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file));
	}

	[TestMethod]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(15)]
	[DataRow(48)]
	[DataRow(64)]
	public void Decode_ADepthThatThisCodecDoesNotRead_ThrowsInvalidData(int depth)
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24);

		file[14 + 14] = (byte)depth;

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	[DataRow(0u)]
	[DataRow(11u)]
	[DataRow(41u)]
	[DataRow(64u)]
	[DataRow(0xFFFFFFFFu)]
	public void Decode_AHeaderOfASizeThatThisCodecDoesNotRead_IsUnrecognized(uint headerSize)
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24);

		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(14), headerSize);

		Assert.AreEqual(ImageDecodeOutcome.Unrecognized, BmpCodec.Decode(file).Outcome);
	}

	[TestMethod]
	[DataRow(1u, 24, DisplayName = "RLE8 at 24 bits")]
	[DataRow(2u, 8, DisplayName = "RLE4 at 8 bits")]
	[DataRow(3u, 24, DisplayName = "bit fields at 24 bits")]
	[DataRow(3u, 8, DisplayName = "bit fields at 8 bits")]
	public void Decode_ACompressionThatTheDepthCannotUse_ThrowsInvalidData(uint compression, int depth)
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth, compression: compression, palette: depth <= 8 ? new uint[] { 0x000000, 0xFFFFFF } : null);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	public void Decode_ABitFieldMaskThatIsNoRunOfBits_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 32, masks: [0x00FF00FF, 0x0000FF00, 0x000000FF]);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	public void Decode_A16BitMaskThatReachesPastTheTwoBytes_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 2, height: 1, depth: 16, masks: [0x00FF0000, 0x0000FF00, 0x000000FF]);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	public void Decode_ARunLengthBitmapStoredTopDown_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			width: 2,
			height: 1,
			depth: 8,
			palette: [0, 0xFFFFFF],
			compression: 1,
			topDown: true,
			rawRows: [2, 1, 0, 1]
		);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	public void Decode_APaletteWithMoreColorsThanTheDepthAllows_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 2, height: 1, depth: 1, palette: [0, 0xFFFFFF], colorsUsed: 3);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	public void Decode_APaletteBitmapWhoseDataStartsInsideTheHeader_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 2, height: 1, depth: 8, palette: [0, 0xFFFFFF]);

		file[10] = 20;

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	public void Decode_AFileWhoseDataStartLiesBeyondItsEnd_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24);

		file[10] = 0xFF;
		file[11] = 0xFF;

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	public void Decode_BytesThatAreNoBmp_AreUnrecognized() => Assert.AreEqual(ImageDecodeOutcome.Unrecognized, BmpCodec.Decode(new byte[100]).Outcome);

	[TestMethod]
	public void DecodeDib_AHeaderOfASizeThatNoSpecificationDefines_ThrowsInvalidData()
	{
		byte[] dib = BmpTestHelpers.BuildDib(Width, Height, depth: 24);

		BinaryPrimitives.WriteUInt32LittleEndian(dib, 41);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.DecodeDib(dib));
	}

	[TestMethod]
	public void DecodeDib_ABitmapWithAPaletteThatRunsPastTheData_ThrowsInvalidData()
	{
		byte[] dib = BmpTestHelpers.BuildDib(width: 2, height: 1, depth: 8, palette: [0x000000, 0xFFFFFF], colorsUsed: 256);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.DecodeDib(dib).GetImage());
	}

	[TestMethod]
	public void Decode_ARunLengthEightBitBitmap_ReadsRunsAbsoluteRunsAndJumps()
	{
		uint[] palette = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF];

		// The rows are stored bottom first. The first row is two runs, the second an absolute run of four pixels and a run
		// of two, and the third a jump over two columns, an absolute run of three pixels with its padding byte and a run.
		byte[] rows =
		[
			..new byte[] { 3, 1, 3, 2, 0, 0 },
			..new byte[] { 0, 4, 0, 1, 2, 3, 2, 0, 0, 0 },
			..new byte[] { 0, 2, 2, 0, 0, 3, 1, 2, 3, 0, 1, 3, 0, 1 },
		];

		byte[] file = BmpTestHelpers.BuildFile(width: 6, height: 3, depth: 8, palette: palette, compression: 1, rawRows: rows);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		byte[] transparent = [0, 0, 0, 0];

		// Image row 2 is the first row of the file.
		uint[] bottom = [palette[1], palette[1], palette[1], palette[2], palette[2], palette[2]];
		uint[] middle = [palette[0], palette[1], palette[2], palette[3], palette[0], palette[0]];

		for (int x = 0; x < 6; x++)
		{
			Assert.AreSequenceEqual(BmpTestHelpers.Rgba(bottom[x]), BmpTestHelpers.Pixel(image, x, 2), $"bottom row at {x}");
			Assert.AreSequenceEqual(BmpTestHelpers.Rgba(middle[x]), BmpTestHelpers.Pixel(image, x, 1), $"middle row at {x}");
		}

		Assert.AreSequenceEqual(transparent, BmpTestHelpers.Pixel(image, 0, 0));
		Assert.AreSequenceEqual(transparent, BmpTestHelpers.Pixel(image, 1, 0));
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(palette[1]), BmpTestHelpers.Pixel(image, 2, 0));
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(palette[2]), BmpTestHelpers.Pixel(image, 3, 0));
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(palette[3]), BmpTestHelpers.Pixel(image, 4, 0));
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(palette[3]), BmpTestHelpers.Pixel(image, 5, 0));
	}

	[TestMethod]
	public void Decode_ARunLengthFourBitBitmap_ReadsNibblesInPairs()
	{
		uint[] palette = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF];

		// One run of five pixels from the two nibbles 1 and 2, then an absolute run of five nibbles with its padding byte.
		byte[] rows = [5, 0x12, 0, 5, 0x31, 0x23, 0x10, 0, 0, 1];

		byte[] file = BmpTestHelpers.BuildFile(width: 10, height: 1, depth: 4, palette: palette, compression: 2, rawRows: rows);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		int[] expected = [1, 2, 1, 2, 1, 3, 1, 2, 3, 1];

		for (int x = 0; x < 10; x++)
			Assert.AreSequenceEqual(BmpTestHelpers.Rgba(palette[expected[x]]), BmpTestHelpers.Pixel(image, x, 0), $"at {x}");
	}

	[TestMethod]
	public void Decode_ARunLengthBitmapWithNoEndOfBitmapCode_ReadsWhatItHolds()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 4, height: 1, depth: 8, palette: [0x000000, 0xFF0000], compression: 1, rawRows: [4, 1]);

		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFF0000), BmpTestHelpers.Pixel(BmpCodec.Decode(file).GetImage(), 3, 0));
	}

	[TestMethod]
	public void Decode_ARunLengthBitmapWhoseRunReachesPastItsRow_ClipsTheRun()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			width: 3,
			height: 2,
			depth: 8,
			palette: [0x000000, 0xFF0000],
			compression: 1,
			rawRows: [9, 1, 0, 0, 1, 1, 0, 1]
		);

		RasterImage image = BmpCodec.Decode(file).GetImage();

		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFF0000), BmpTestHelpers.Pixel(image, 2, 1));
		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFF0000), BmpTestHelpers.Pixel(image, 0, 0));
		Assert.AreSequenceEqual(new byte[] { 0, 0, 0, 0 }, BmpTestHelpers.Pixel(image, 1, 0));
	}

	[TestMethod]
	public void Decode_ARunLengthBitmapWithMoreRowsThanItsHeightHolds_DropsTheExtraRows()
	{
		byte[] file = BmpTestHelpers.BuildFile(
			width: 2,
			height: 1,
			depth: 8,
			palette: [0x000000, 0xFF0000],
			compression: 1,
			rawRows: [2, 1, 0, 0, 2, 1, 0, 0, 2, 1, 0, 1]
		);

		Assert.AreSequenceEqual(BmpTestHelpers.Rgba(0xFF0000), BmpTestHelpers.Pixel(BmpCodec.Decode(file).GetImage(), 1, 0));
	}

	[TestMethod]
	public void Decode_ARunLengthBitmapWithAJumpFarPastTheImage_DoesNotOverflow()
	{
		byte[] jumps = [.. Enumerable.Range(0, 5000).SelectMany(_ => new byte[] { 0, 2, 255, 255 })];

		byte[] file = BmpTestHelpers.BuildFile(width: 4, height: 4, depth: 8, palette: [0x000000], compression: 1, rawRows: [.. jumps, 1, 0, 0, 1]);

		Assert.AreEqual(4, BmpCodec.Decode(file).GetImage().Width);
	}

	[TestMethod]
	public void Decode_ARunLengthBitmapWhosePixelNamesAMissingColor_ThrowsInvalidData()
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 2, height: 1, depth: 8, palette: [0x000000, 0xFFFFFF], compression: 1, rawRows: [2, 2, 0, 1]);

		Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file).GetImage());
	}

	[TestMethod]
	[DataRow(new byte[] { 2 }, DisplayName = "a command cut after its count")]
	[DataRow(new byte[] { 0, 2, 1 }, DisplayName = "a jump cut after its first offset")]
	[DataRow(new byte[] { 0, 4, 0, 1 }, DisplayName = "an absolute run cut inside its pixels")]
	[DataRow(new byte[] { 2, 1, 0 }, DisplayName = "an escape cut after its marker")]
	public void Decode_ARunLengthBitmapCutInsideACommand_IsIncompleteWithThePixelsBeforeIt(byte[] rows)
	{
		byte[] file = BmpTestHelpers.BuildFile(width: 4, height: 1, depth: 8, palette: [0x101010, 0x202020, 0x303030], compression: 1, rawRows: rows);

		RasterImage image = BmpCodec.Instance.DecodeIncomplete(file);

		// The rows code the colors 0 and 1 before each cut: a run of two of color 1, or an absolute run that keeps 0 and 1.
		byte[][] expected = rows switch
		{
			[0, 4, ..] => [BmpTestHelpers.Rgba(0x101010), BmpTestHelpers.Rgba(0x202020), [0, 0, 0, 0], [0, 0, 0, 0]],
			[2, 1, ..] => [BmpTestHelpers.Rgba(0x202020), BmpTestHelpers.Rgba(0x202020), [0, 0, 0, 0], [0, 0, 0, 0]],
			_ => [[0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0]],
		};

		for (int x = 0; x < 4; x++)
			Assert.AreSequenceEqual(expected[x], BmpTestHelpers.Pixel(image, x, 0), $"at {x}");

		Assert.AreEqual("The coded rows of the bitmap are truncated.", BmpCodec.Decode(file).Message);
	}

	[TestMethod]
	public void Decode_AFileCutInsideThePaddingOfItsLastRow_IsIncompleteWithEveryPixel()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24);

		RasterImage image = BmpCodec.Instance.DecodeIncomplete(file[..^1]);

		Assert.AreSequenceEqual(BmpCodec.Decode(file).GetImage().Pixels.ToArray(), image.Pixels.ToArray());
		Assert.AreEqual("The pixel rows of the bitmap are truncated.", BmpCodec.Decode(file[..^1]).Message);
	}

	[TestMethod]
	public void Decode_AnOpaqueFileCutByTwoRows_KeepsItsBottomRowsAndLeavesTheRestOpaqueBlack()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24);

		// A row of 24 bits and five pixels takes 16 bytes with its padding.
		RasterImage image = BmpCodec.Instance.DecodeIncomplete(file[..^(2 * 16)]);

		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x < Width; x++)
				Assert.AreSequenceEqual(y >= 2 ? BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y)) : [0, 0, 0, 255], BmpTestHelpers.Pixel(image, x, y), $"at {x},{y}");
		}
	}

	[TestMethod]
	public void Decode_AFileWithAnAlphaMaskCutInsideARow_KeepsTheWholePixelsAndLeavesTheRestTransparent()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 32, (x, y) => 0x80000000u | BmpTestHelpers.ColorOf(x, y), masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000], headerLength: 108);

		// Three rows are cut, and two bytes of the third pixel of the bottom row are left.
		RasterImage image = BmpCodec.Instance.DecodeIncomplete(file[..^((3 * Width * 4) + 10)]);

		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x < Width; x++)
			{
				byte[] expected = y == Height - 1 && x < 2 ? BmpTestHelpers.Rgba(BmpTestHelpers.ColorOf(x, y), 0x80) : [0, 0, 0, 0];

				Assert.AreSequenceEqual(expected, BmpTestHelpers.Pixel(image, x, y), $"at {x},{y}");
			}
		}
	}

	[TestMethod]
	public void DecodeDib_ABitmapCutAmongItsRows_IsIncompleteAndConsumesTheWholeData()
	{
		byte[] dib = BmpTestHelpers.BuildDib(Width, Height, depth: 24);

		ImageDecodeResult result = BmpCodec.DecodeDib(dib.AsSpan(0, dib.Length - 20), ImageDecodeOptions.Default, out int bytesConsumed);

		Assert.AreEqual(ImageDecodeOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(dib.Length - 20, bytesConsumed);
	}

	[TestMethod]
	public void Decode_ACutFileWhoseHeaderClaimsAHugeImage_ThrowsBeforeAnythingIsAllocated()
	{
		byte[] file = BmpTestHelpers.BuildFile(Width, Height, depth: 24);

		BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), 4096);
		BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), 4096);

		long before = GC.GetAllocatedBytesForCurrentThread();

		InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue }));

		Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
		Assert.AreEqual("The pixel rows of the bitmap are truncated.", thrown.Message);
	}

	[TestMethod]
	[DynamicData(nameof(GdiCases))]
	public void Decode_AFileGdiPlusWrote_ReturnsTheExpectedPixels(string name, byte[] bmp, byte[] expected, int width, int height)
	{
		RasterImage image = BmpCodec.Decode(bmp).GetImage();

		Assert.AreEqual(width, image.Width, name);
		Assert.AreEqual(height, image.Height, name);
		Assert.AreSequenceEqual(expected, image.Pixels.ToArray(), name);
	}

	[TestMethod]
	[DynamicData(nameof(GdiCases))]
	public void DecodeDib_AFileGdiPlusWroteWithoutItsFileHeader_ReturnsTheExpectedPixels(string name, byte[] bmp, byte[] expected, int width, int height)
	{
		RasterImage image = BmpCodec.DecodeDib(bmp.AsSpan(14)).GetImage();

		Assert.AreEqual(width, image.Width, name);
		Assert.AreEqual(height, image.Height, name);
		Assert.AreSequenceEqual(expected, image.Pixels.ToArray(), name);
	}

	public static IEnumerable<object[]> GdiCases => GdiBmpTestHelpers.Cases();
}
