using System.Buffers.Binary;
using System.Numerics;

namespace Nickelony.Toolkit.Imaging.Bmp;

/// <summary>The fields of a bitmap header that the decoder reads, and the layout they imply.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels, which is positive for a top-down bitmap too.</param>
/// <param name="TopDown">Whether the first row stored is the top row.</param>
/// <param name="Depth">The bits per pixel.</param>
/// <param name="Compression">How the rows are stored.</param>
/// <param name="StoredPaletteEntries">The number of palette entries that the header states.</param>
/// <param name="EntryLength">The bytes of one palette entry: 3 in the OS/2 header and 4 in every other.</param>
/// <param name="Masks">The red, green, blue and alpha bit field masks, which are the defaults of the depth for an unmasked bitmap.</param>
/// <param name="PaletteStart">The offset of the palette, which follows the header and any masks stored after it.</param>
internal sealed record BmpHeader(
	int Width,
	int Height,
	bool TopDown,
	int Depth,
	BmpCompressionKind Compression,
	long StoredPaletteEntries,
	int EntryLength,
	uint[] Masks,
	int PaletteStart
)
{
	private const int OldHeaderLength = 12;
	private const int InfoHeaderLength = 40;

	/// <summary>Whether the bitmap has a palette that its pixels index.</summary>
	internal bool IsIndexed => Depth <= 8;

	/// <summary>
	/// Whether the fourth byte of a pixel may be alpha or may be unused: a 32-bit bitmap with no masks has a byte that some
	/// writers fill with alpha and the rest leave zero, so the reader takes it as alpha only where some pixel has one.
	/// </summary>
	internal bool AlphaIsGuessed => Depth == 32 && Compression == BmpCompressionKind.Rgb;

	/// <summary>Whether the pixels carry an alpha channel: a guessed one, or one that an alpha mask states.</summary>
	internal bool HasAlpha => AlphaIsGuessed || (Depth is 16 or 32 && Masks[3] != 0);

	/// <summary>Reads and checks the header at the start of a bitmap, and the bit field masks that follow it.</summary>
	/// <exception cref="InvalidDataException">
	/// The header is truncated, states a size or a form that this decoder does not read, or the image has more than <paramref name="maxPixels"/> pixels.
	/// </exception>
	internal static BmpHeader Read(ReadOnlySpan<byte> dib, int maxPixels)
	{
		if (dib.Length < 4)
			throw new InvalidDataException("The bitmap is shorter than the size field of its header.");

		uint size = BinaryPrimitives.ReadUInt32LittleEndian(dib);

		if (size is not (OldHeaderLength or InfoHeaderLength or 52 or 56 or 108 or 124))
			throw new InvalidDataException($"The bitmap has a header of {size} bytes, which this decoder does not read.");

		if (dib.Length < size)
			throw new InvalidDataException("The bitmap is shorter than its header.");

		return size == OldHeaderLength ? ReadOld(dib, maxPixels) : ReadInfo(dib, (int)size, maxPixels);
	}

	/// <summary>Extracts the bits that a mask selects from a pixel value and scales them to eight bits.</summary>
	internal static byte Channel(uint value, uint mask)
	{
		if (mask == 0)
			return 0;

		int shift = BitOperations.TrailingZeroCount(mask);
		uint maximum = mask >> shift;

		return (byte)(((((value & mask) >> shift) * 255UL) + (maximum / 2)) / maximum);
	}

	private static BmpHeader ReadOld(ReadOnlySpan<byte> dib, int maxPixels)
	{
		int width = BinaryPrimitives.ReadUInt16LittleEndian(dib[4..]);
		int height = BinaryPrimitives.ReadUInt16LittleEndian(dib[6..]);
		int depth = BinaryPrimitives.ReadUInt16LittleEndian(dib[10..]);

		if (depth is not (1 or 4 or 8 or 24))
			throw new InvalidDataException($"The bitmap has {depth} bits per pixel, which its header does not allow.");

		CheckSize(width, height, maxPixels);

		return new BmpHeader(
			width,
			height,
			TopDown: false,
			depth,
			BmpCompressionKind.Rgb,
			StoredPaletteEntries: depth <= 8 ? 1L << depth : 0,
			EntryLength: 3,
			DefaultMasks(depth),
			PaletteStart: OldHeaderLength
		);
	}

	private static BmpHeader ReadInfo(ReadOnlySpan<byte> dib, int size, int maxPixels)
	{
		int width = BinaryPrimitives.ReadInt32LittleEndian(dib[4..]);
		int storedHeight = BinaryPrimitives.ReadInt32LittleEndian(dib[8..]);
		int depth = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);

		uint compressionCode = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
		uint colorsUsed = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);

		long height = Math.Abs((long)storedHeight);
		bool topDown = storedHeight < 0;

		BmpCompressionKind compression = compressionCode switch
		{
			0 => BmpCompressionKind.Rgb,
			1 => BmpCompressionKind.Rle8,
			2 => BmpCompressionKind.Rle4,
			3 => BmpCompressionKind.BitFields,
			6 => BmpCompressionKind.AlphaBitFields,
			_ => throw new InvalidDataException($"The bitmap uses compression {compressionCode}, which this decoder does not read."),
		};

		if (depth is not (1 or 4 or 8 or 16 or 24 or 32))
			throw new InvalidDataException($"The bitmap has {depth} bits per pixel, which this decoder does not read.");

		CheckCompression(compression, depth, topDown);
		CheckSize(width, height, maxPixels);

		if (depth <= 8 && colorsUsed > 1u << depth)
			throw new InvalidDataException("The palette of the bitmap holds more colors than its depth allows.");

		uint[] masks = DefaultMasks(depth);
		int paletteStart = size;

		if (compression is BmpCompressionKind.BitFields or BmpCompressionKind.AlphaBitFields)
			paletteStart += ReadMasks(dib, size, compression, depth, masks);

		return new BmpHeader(
			width,
			(int)height,
			topDown,
			depth,
			compression,
			StoredPaletteEntries: depth <= 8 && colorsUsed == 0 ? 1L << depth : colorsUsed,
			EntryLength: 4,
			masks,
			paletteStart
		);
	}

	/// <summary>Reads the masks into the array, and gives the bytes they take after a 40-byte header.</summary>
	private static int ReadMasks(ReadOnlySpan<byte> dib, int size, BmpCompressionKind compression, int depth, uint[] masks)
	{
		int stored = compression == BmpCompressionKind.AlphaBitFields ? 4 : 3;
		int outside = 0;

		if (size == InfoHeaderLength)
		{
			outside = stored * 4;

			if (dib.Length < size + outside)
				throw new InvalidDataException("The bit field masks of the bitmap are truncated.");
		}

		int at = size >= 52 ? 40 : size;

		for (int i = 0; i < 4; i++)
		{
			bool present = size >= 52 ? i < 3 || size >= 56 : i < stored;

			masks[i] = present ? BinaryPrimitives.ReadUInt32LittleEndian(dib[(at + (i * 4))..]) : 0;

			if (!IsRunOfBits(masks[i]) || (depth == 16 && masks[i] > 0xFFFF))
				throw new InvalidDataException("A bit field mask of the bitmap is no run of bits within a pixel.");
		}

		return outside;
	}

	private static bool IsRunOfBits(uint mask)
	{
		if (mask == 0)
			return true;

		uint run = mask >> BitOperations.TrailingZeroCount(mask);

		return (run & (run + 1)) == 0;
	}

	private static void CheckCompression(BmpCompressionKind compression, int depth, bool topDown)
	{
		bool valid = compression switch
		{
			BmpCompressionKind.Rgb => true,
			BmpCompressionKind.Rle8 => depth == 8 && !topDown,
			BmpCompressionKind.Rle4 => depth == 4 && !topDown,
			_ => depth is 16 or 32,
		};

		if (!valid)
			throw new InvalidDataException($"A bitmap of {depth} bits per pixel cannot use the compression {compression}.");
	}

	private static void CheckSize(long width, long height, int maxPixels)
	{
		if (width < 1 || width > RasterImage.MaxSize || height < 1 || height > RasterImage.MaxSize)
			throw new InvalidDataException($"The bitmap is {width} by {height} pixels, and this decoder reads sizes from 1 to {RasterImage.MaxSize}.");

		if (width * height > maxPixels)
			throw new InvalidDataException($"The bitmap is {width} by {height} pixels, which is more than the {maxPixels} pixels allowed.");
	}

	private static uint[] DefaultMasks(int depth) => depth == 16 ? [0x7C00, 0x03E0, 0x001F, 0] : [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000];
}
