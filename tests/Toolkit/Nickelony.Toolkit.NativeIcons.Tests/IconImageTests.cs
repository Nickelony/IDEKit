using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the pixels an icon image stores: the bitmap depths and their transparency, and the conversion
/// to and from a raster.
/// </summary>
[TestClass]
public sealed class IconImageTests
{
	private const int Size = 5;

	private static IconImage Dib(byte[] data, int width = Size, int height = Size) => new(width, height, bitsPerPixel: 0, data);

	private static byte[] Pixel(RasterImage image, int x, int y) => image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray();

	private static byte[] Rgba(uint rgb, byte alpha) => [(byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha];

	private static uint ColorOf(int x, int y) => (uint)(((x * 40) << 16) | ((y * 50) << 8) | ((x + y) * 20));

	[TestMethod]
	public void Decode_A24BitBitmapWithAMask_ReadsTheColorsAndTheMask()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 24, pixel: ColorOf, leftOut: (x, y) => x == 1 && y == 3);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(ColorOf(2, 4), 255), Pixel(image, 2, 4));
		Assert.AreSequenceEqual(Rgba(ColorOf(1, 3), 0), Pixel(image, 1, 3));
		Assert.AreSequenceEqual(Rgba(ColorOf(0, 0), 255), Pixel(image, 0, 0));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWithAlpha_ReadsTheAlphaAndIgnoresTheMask()
	{
		byte[] data = DibTestHelpers.Build(
			width: Size,
			height: Size,
			depth: 32,
			pixel: (x, y) => ((uint)(x * 50) << 24) | ColorOf(x, y),
			leftOut: (_, _) => true
		);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(ColorOf(3, 2), 150), Pixel(image, 3, 2));
		Assert.AreSequenceEqual(Rgba(ColorOf(0, 0), 0), Pixel(image, 0, 0));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWhoseAlphaBytesAreAll255_KeepsItOpaqueWhateverTheMaskSays()
	{
		byte[] data = DibTestHelpers.Build(
			width: Size,
			height: Size,
			depth: 32,
			pixel: (x, y) => 0xFF000000u | ColorOf(x, y),
			leftOut: (x, y) => x == y
		);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(ColorOf(2, 2), 255), Pixel(image, 2, 2));
		Assert.AreSequenceEqual(Rgba(ColorOf(1, 2), 255), Pixel(image, 1, 2));
	}

	[TestMethod]
	[DataRow(56, DisplayName = "a header with the alpha mask inside it")]
	[DataRow(124, DisplayName = "a version 5 header")]
	[DataRow(40, DisplayName = "an info header with four masks after it")]
	public void Decode_A32BitBitFieldBitmapWhoseAlphaBytesAreAllZero_TakesTheTransparencyFromTheMask(int headerLength)
	{
		byte[] data = DibTestHelpers.Build(
			width: Size,
			height: Size,
			depth: 32,
			pixel: ColorOf,
			leftOut: (x, y) => x == y,
			masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000],
			headerLength: headerLength
		);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(ColorOf(2, 2), 0), Pixel(image, 2, 2));
		Assert.AreSequenceEqual(Rgba(ColorOf(1, 2), 255), Pixel(image, 1, 2));
	}

	[TestMethod]
	public void Decode_A32BitBitFieldBitmapWhoseMasksLeaveTheTopByteUnused_TakesTheTransparencyFromTheMask()
	{
		byte[] data = DibTestHelpers.Build(
			width: Size,
			height: Size,
			depth: 32,
			pixel: (x, y) => 0x7F000000u | ColorOf(x, y),
			leftOut: (x, y) => x == y,
			masks: [0x00FF0000, 0x0000FF00, 0x000000FF]
		);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(ColorOf(2, 2), 0), Pixel(image, 2, 2));
		Assert.AreSequenceEqual(Rgba(ColorOf(1, 2), 255), Pixel(image, 1, 2));
	}

	[TestMethod]
	public void Decode_A16BitBitmapWithAnAlphaMask_KeepsTheAlphaOfItsPixels()
	{
		byte[] data = DibTestHelpers.Build(
			width: Size,
			height: Size,
			depth: 16,
			pixel: (x, _) => x == 0 ? 0x001Fu : 0x801Fu,
			leftOut: (_, _) => true,
			masks: [0x7C00, 0x03E0, 0x001F, 0x8000],
			headerLength: 56
		);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(0x0000FF, 0), Pixel(image, 0, 0));
		Assert.AreSequenceEqual(Rgba(0x0000FF, 255), Pixel(image, 3, 0));
	}

	[TestMethod]
	public void Decode_A32BitBitmapWithoutAlpha_TakesTheTransparencyFromTheMask()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 32, pixel: ColorOf, leftOut: (x, y) => x == y);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(ColorOf(2, 2), 0), Pixel(image, 2, 2));
		Assert.AreSequenceEqual(Rgba(ColorOf(1, 2), 255), Pixel(image, 1, 2));
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(4)]
	[DataRow(8)]
	public void Decode_APaletteBitmap_ReadsThePaletteColors(int depth)
	{
		uint[] palette = depth == 1 ? [0xFF0000, 0x00FF00] : [0xFF0000, 0x00FF00, 0x0000FF, 0x123456];

		byte[] data = DibTestHelpers.Build(
			width: Size,
			height: Size,
			depth,
			pixel: (x, y) => (uint)((x + y) % 2),
			palette,
			leftOut: (x, y) => y == 4
		);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(palette[1], 255), Pixel(image, 1, 0));
		Assert.AreSequenceEqual(Rgba(palette[0], 255), Pixel(image, 2, 0));
		Assert.AreSequenceEqual(Rgba(palette[0], 0), Pixel(image, 0, 4));
	}

	[TestMethod]
	public void Decode_ABitmapWithAShortPalette_ReadsTheListedEntries()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 8, pixel: (x, _) => (uint)(x % 2), palette: [0x010203, 0x040506]);
		Assert.AreSequenceEqual(Rgba(0x040506, 255), Pixel(Dib(data).Decode(), 1, 3));
	}

	[TestMethod]
	public void Decode_A16BitBitmap_ReadsFiveBitChannels()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 16, pixel: (x, _) => x == 0 ? 0x7C00u : 0x001Fu);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(0xFF0000, 255), Pixel(image, 0, 0));
		Assert.AreSequenceEqual(Rgba(0x0000FF, 255), Pixel(image, 1, 0));
	}

	[TestMethod]
	public void Decode_A16BitBitmapWithBitFields_UsesTheMasks()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 16, pixel: (_, _) => 0xF800, masks: [0xF800, 0x07E0, 0x001F]);
		Assert.AreSequenceEqual(Rgba(0xFF0000, 255), Pixel(Dib(data).Decode(), 2, 2));
	}

	[TestMethod]
	public void Decode_ATopDownBitmap_KeepsTheRowOrderOfTheFile()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 24, pixel: ColorOf, topDown: true);
		Assert.AreSequenceEqual(Rgba(ColorOf(1, 4), 255), Pixel(Dib(data).Decode(), 1, 4));
	}

	[TestMethod]
	public void Decode_ABitmapWithoutMaskRows_IsOpaque()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 24, pixel: ColorOf, includeMask: false);

		RasterImage image = Dib(data).Decode();

		Assert.AreSequenceEqual(Rgba(ColorOf(3, 3), 255), Pixel(image, 3, 3));
	}

	[TestMethod]
	public void Decode_ABitmapWhoseMaskRowsAreCut_IsOpaque()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 24, pixel: ColorOf);
		Assert.AreSequenceEqual(Rgba(ColorOf(0, 1), 255), Pixel(Dib(data[..^10]).Decode(), 0, 1));
	}

	[TestMethod]
	public void Decode_ABitmapOfAnotherWidthThanTheDirectory_ThrowsInvalidData()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 24, pixel: ColorOf);
		Assert.ThrowsExactly<InvalidDataException>(() => Dib(data, width: Size + 1).Decode());
	}

	[TestMethod]
	public void Decode_ABitmapWithCutColorRows_ThrowsInvalidData()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 24, pixel: ColorOf, includeMask: false);
		Assert.ThrowsExactly<InvalidDataException>(() => Dib(data[..^20]).Decode());
	}

	[TestMethod]
	public void Decode_ARunLengthBitmap_ThrowsInvalidData()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 8, pixel: (_, _) => 0u, palette: [0x000000]);
		data[16] = 1;

		Assert.ThrowsExactly<InvalidDataException>(() => Dib(data).Decode());
	}

	[TestMethod]
	[DataRow(0, 0xFFFFFFFFu, "header length")]
	[DataRow(0, 0x80000000u, "header length")]
	[DataRow(8, 0x80000000u, "height")]
	[DataRow(16, 0xFFFFFFFFu, "compression")]
	[DataRow(16, 0x80000000u, "compression")]
	[DataRow(32, 0xFFFFFFFFu, "palette length")]
	[DataRow(32, 0x80000000u, "palette length")]
	public void Decode_AnEightBitBitmapWithAHeaderFieldBeyondTheSignedRange_ThrowsInvalidData(int offset, uint value, string field)
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 8, pixel: (_, _) => 0u, palette: [0x000000]);
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);

		Assert.ThrowsExactly<InvalidDataException>(() => Dib(data).Decode(), field);
	}

	[TestMethod]
	public void Decode_A24BitBitmapWithAHugePaletteLength_IgnoresTheLength()
	{
		byte[] data = DibTestHelpers.Build(width: Size, height: Size, depth: 24, pixel: ColorOf);
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(32), 0xFFFFFFFFu);

		Assert.AreSequenceEqual(Rgba(ColorOf(2, 3), 255), Pixel(Dib(data).Decode(), 2, 3));
	}

	[TestMethod]
	public void Decode_APngOfAnotherSizeThanTheImageStates_ThrowsInvalidData()
	{
		byte[] png = PngCodec.Encode(new RasterImage(4, 4, new byte[64]));
		Assert.ThrowsExactly<InvalidDataException>(() => new IconImage(width: 8, height: 8, bitsPerPixel: 32, data: png).Decode());
	}

	[TestMethod]
	public void Decode_ADecompressionBombThatTheImageStatesAsSmall_IsRefusedWithoutDecodingIt()
	{
		var image = new IconImage(width: 16, height: 16, bitsPerPixel: 32, data: PngTestHelpers.DecompressionBomb());

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(image.Decode);

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.IsLessThan(1L << 20, allocated, $"The refusal allocated {allocated:N0} bytes.");
	}

	[TestMethod]
	public void FromBitmap_ThenDecode_ReturnsTheSamePixels()
	{
		byte[] pixels = new byte[7 * 9 * 4];
		new Random(11).NextBytes(pixels);

		var raster = new RasterImage(7, 9, pixels);
		var image = IconImage.FromBitmap(raster);

		Assert.IsFalse(image.IsPng);
		Assert.AreEqual(32, image.BitsPerPixel);
		Assert.AreSequenceEqual(pixels, image.Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void FromBitmap_ATransparentPixel_SetsItsMaskBit()
	{
		var raster = new RasterImage(2, 1, new byte[] { 1, 2, 3, 0, 4, 5, 6, 255 });

		byte[] data = IconImage.FromBitmap(raster).Data.ToArray();

		// 40 header bytes, 8 color bytes, then one 4-byte mask row whose first bit marks the transparent pixel.
		Assert.AreEqual(0x80, data[48]);
		Assert.AreEqual(2, BitConverter.ToInt32(data, 8));
	}

	[TestMethod]
	public void FromPng_ThenDecode_ReturnsTheSamePixels()
	{
		byte[] pixels = new byte[16 * 16 * 4];
		new Random(5).NextBytes(pixels);

		var image = IconImage.FromPng(new RasterImage(16, 16, pixels));

		Assert.IsTrue(image.IsPng);
		Assert.AreEqual(16, image.Width);
		Assert.AreSequenceEqual(pixels, image.Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void FromPng_ANullImage_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => IconImage.FromPng(null!));

	[TestMethod]
	public void Constructor_AnImageLargerThanAnIconFileAllows_IsAccepted() =>
		Assert.AreEqual(1024, new IconImage(width: 1024, height: 1024, bitsPerPixel: 32, data: new byte[] { 1 }).Width);
}
