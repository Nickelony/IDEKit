using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Decodes the device-independent bitmap that an ICO file or a group icon resource stores for one image.
/// </summary>
/// <remarks>
/// The bitmap is a <c>BITMAPINFOHEADER</c> or a later header, followed by the palette when the depth
/// is 8 bits or less, the color rows, and the one-bit AND mask. The depths 1, 4, 8, 16, 24 and 32 are read,
/// with or without the bit field masks. The height field counts the color rows and the mask rows together.
/// Transparency comes from the alpha channel of a 32-bit bitmap that has one, and from the mask otherwise.
/// </remarks>
internal static class DibDecoder
{
	private const int InfoHeaderLength = 40;
	private const int Rgb = 0;
	private const int BitFields = 3;

	/// <param name="data">The bitmap, starting at its header.</param>
	/// <param name="expectedWidth">The width the directory of the icon states.</param>
	/// <param name="expectedHeight">The height the directory of the icon states.</param>
	/// <exception cref="InvalidDataException">
	/// The bitmap is truncated, compressed, or states another size than the directory.
	/// </exception>
	internal static RasterImage Decode(ReadOnlySpan<byte> data, int expectedWidth, int expectedHeight)
	{
		if (data.Length < InfoHeaderLength)
			throw new InvalidDataException("The bitmap of the icon image is shorter than its header.");

		uint storedHeaderLength = BinaryPrimitives.ReadUInt32LittleEndian(data);

		int width = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
		int storedHeight = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
		int depth = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]);

		uint compression = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
		uint paletteLength = BinaryPrimitives.ReadUInt32LittleEndian(data[32..]);

		bool topDown = storedHeight < 0;
		long rows = Math.Abs((long)storedHeight);

		if (storedHeaderLength < InfoHeaderLength || storedHeaderLength > data.Length)
			throw new InvalidDataException("The bitmap of the icon image has a header that this decoder does not read.");

		if (depth is not (1 or 4 or 8 or 16 or 24 or 32) || compression is not (Rgb or BitFields))
		{
			throw new InvalidDataException(
				$"The bitmap of the icon image has {depth} bits per pixel and compression {compression}, which this decoder does not read."
			);
		}

		if (width != expectedWidth)
			throw new InvalidDataException("The bitmap of the icon image is not as wide as its directory entry says.");

		bool hasMask = rows == (long)expectedHeight * 2;

		if (!hasMask && rows != expectedHeight)
			throw new InvalidDataException("The bitmap of the icon image is not as high as its directory entry says.");

		int headerLength = (int)storedHeaderLength;
		int offset = headerLength;

		uint[] masks = ReadMasks(data, headerLength, depth, compression: (int)compression, ref offset);

		byte[]? palette = null;

		if (depth <= 8)
		{
			uint entries = paletteLength != 0 ? paletteLength : 1u << depth;

			if (entries > 1u << depth || data.Length < offset + (entries * 4L))
				throw new InvalidDataException("The palette of the bitmap of the icon image is truncated.");

			palette = data.Slice(offset, (int)entries * 4).ToArray();
			offset += (int)entries * 4;
		}

		int stride = ((width * depth) + 31) / 32 * 4;
		int maskStride = (width + 31) / 32 * 4;

		if (data.Length < offset + ((long)stride * expectedHeight))
			throw new InvalidDataException("The color rows of the bitmap of the icon image are truncated.");

		ReadOnlySpan<byte> colorRows = data.Slice(offset, stride * expectedHeight);

		ReadOnlySpan<byte> maskRows =
			hasMask && data.Length >= offset + (stride * expectedHeight) + (maskStride * expectedHeight)
				? data.Slice(offset + (stride * expectedHeight), maskStride * expectedHeight)
				: [];

		byte[] pixels = new byte[width * expectedHeight * 4];
		bool anyAlpha = false;

		for (int y = 0; y < expectedHeight; y++)
		{
			ReadOnlySpan<byte> row = colorRows.Slice((topDown ? y : expectedHeight - 1 - y) * stride, stride);

			for (int x = 0; x < width; x++)
				anyAlpha |= ReadPixel(row, x, depth, palette, masks, destination: pixels.AsSpan(((y * width) + x) * 4, 4));
		}

		if (!anyAlpha)
			ApplyMask(pixels, maskRows, width, height: expectedHeight, maskStride, topDown);

		return new RasterImage(width, expectedHeight, pixels);
	}

	/// <summary>
	/// Makes every pixel opaque except the ones the AND mask marks, whose set bits are the pixels the icon leaves out.
	/// </summary>
	private static void ApplyMask(Span<byte> pixels, ReadOnlySpan<byte> maskRows, int width, int height, int maskStride, bool topDown)
	{
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> row = maskRows.IsEmpty ? [] : maskRows.Slice((topDown ? y : height - 1 - y) * maskStride, maskStride);

			for (int x = 0; x < width; x++)
			{
				bool leftOut = !row.IsEmpty && (row[x >> 3] & (0x80 >> (x & 7))) != 0;
				pixels[(((y * width) + x) * 4) + 3] = leftOut ? (byte)0 : (byte)255;
			}
		}
	}

	/// <summary>
	/// Reads the three color masks of a 16-bit or 32-bit bitmap, or their defaults, and moves past masks that follow
	/// a short header.
	/// </summary>
	private static uint[] ReadMasks(ReadOnlySpan<byte> data, int headerLength, int depth, int compression, ref int offset)
	{
		if (compression == BitFields)
		{
			int at = headerLength >= 52 ? 40 : headerLength;

			if (data.Length < at + 12)
				throw new InvalidDataException("The bit field masks of the bitmap of the icon image are truncated.");

			uint[] masks =
			[
				BinaryPrimitives.ReadUInt32LittleEndian(data[at..]),
				BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 4)..]),
				BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 8)..]),
				headerLength >= 56 ? BinaryPrimitives.ReadUInt32LittleEndian(data[52..]) : 0,
			];

			if (headerLength < 52)
				offset += 12;

			return masks;
		}

		return depth == 16 ? [0x7C00, 0x03E0, 0x001F, 0] : [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000];
	}

	/// <summary>Writes the four bytes of one pixel, and tells whether the pixel carries a meaningful alpha.</summary>
	private static bool ReadPixel(ReadOnlySpan<byte> row, int x, int depth, byte[]? palette, uint[] masks, Span<byte> destination)
	{
		switch (depth)
		{
			case 1 or 4 or 8:
			{
				int bit = x * depth;
				int index = (row[bit >> 3] >> (8 - depth - (bit & 7))) & ((1 << depth) - 1);

				if (palette is null || (index * 4) + 3 >= palette.Length)
					throw new InvalidDataException("A pixel of the bitmap of the icon image names a color that the palette lacks.");

				destination[0] = palette[(index * 4) + 2];
				destination[1] = palette[(index * 4) + 1];
				destination[2] = palette[index * 4];
				destination[3] = 255;

				return false;
			}

			case 16:
			{
				uint value = BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]);

				destination[0] = Channel(value, masks[0]);
				destination[1] = Channel(value, masks[1]);
				destination[2] = Channel(value, masks[2]);
				destination[3] = masks[3] != 0 ? Channel(value, masks[3]) : (byte)255;

				return masks[3] != 0;
			}

			case 24:
				destination[0] = row[(x * 3) + 2];
				destination[1] = row[(x * 3) + 1];
				destination[2] = row[x * 3];
				destination[3] = 255;

				return false;

			default:
			{
				uint value = BinaryPrimitives.ReadUInt32LittleEndian(row[(x * 4)..]);
				bool hasAlphaMask = masks[3] != 0;

				destination[0] = Channel(value, masks[0]);
				destination[1] = Channel(value, masks[1]);
				destination[2] = Channel(value, masks[2]);
				destination[3] = hasAlphaMask ? Channel(value, masks[3]) : (byte)255;

				return hasAlphaMask && destination[3] != 0;
			}
		}
	}

	/// <summary>Extracts the bits a mask selects from a pixel value and scales them to eight bits.</summary>
	private static byte Channel(uint value, uint mask)
	{
		if (mask == 0)
			return 0;

		int shift = System.Numerics.BitOperations.TrailingZeroCount(mask);
		uint width = mask >> shift;

		return (byte)(((value & mask) >> shift) * 255 / width);
	}
}
