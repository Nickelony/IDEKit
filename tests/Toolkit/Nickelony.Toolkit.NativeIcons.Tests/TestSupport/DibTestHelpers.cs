using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Builds the device-independent bitmaps that icon images store, in every depth, so a decoder meets each layout.
/// </summary>
internal static class DibTestHelpers
{
	/// <summary>
	/// Builds a bitmap with a 40-byte header, the palette, the color rows and, unless asked otherwise, the AND mask.
	/// </summary>
	/// <param name="pixel">
	/// The value of the pixel at a column and row: a palette index, a packed 16-bit value,
	/// <c>0xRRGGBB</c> or <c>0xAARRGGBB</c>.
	/// </param>
	/// <param name="palette">The palette as <c>0xRRGGBB</c> values, for a depth of 8 bits or less.</param>
	/// <param name="leftOut">Whether the AND mask marks the pixel at a column and row as transparent.</param>
	/// <param name="masks">
	/// The red, green and blue bit field masks of a bitmap whose compression is <c>BI_BITFIELDS</c>.
	/// </param>
	internal static byte[] Build(
		int width,
		int height,
		int depth,
		Func<int, int, uint> pixel,
		uint[]? palette = null,
		Func<int, int, bool>? leftOut = null,
		bool topDown = false,
		uint[]? masks = null,
		bool includeMask = true,
		int headerLength = 40
	)
	{
		int stride = ((width * depth) + 31) / 32 * 4;
		int maskStride = (width + 31) / 32 * 4;

		using var output = new MemoryStream();
		Span<byte> header = new byte[headerLength];

		BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)headerLength);

		BinaryPrimitives.WriteInt32LittleEndian(header[4..], width);
		BinaryPrimitives.WriteInt32LittleEndian(header[8..], (includeMask ? height * 2 : height) * (topDown ? -1 : 1));

		BinaryPrimitives.WriteUInt16LittleEndian(header[12..], 1);
		BinaryPrimitives.WriteUInt16LittleEndian(header[14..], (ushort)depth);

		BinaryPrimitives.WriteUInt32LittleEndian(header[16..], masks is null ? 0u : masks.Length == 4 && headerLength == 40 ? 6u : 3u);
		BinaryPrimitives.WriteUInt32LittleEndian(header[32..], (uint)(palette?.Length ?? 0));

		// A header of 52 bytes or more holds its masks, and a 40-byte header has them follow it.
		if (masks is not null && headerLength > 40)
		{
			for (int i = 0; i < masks.Length; i++)
				BinaryPrimitives.WriteUInt32LittleEndian(header[(40 + (i * 4))..], masks[i]);
		}

		output.Write(header);

		if (masks is not null && headerLength == 40)
		{
			foreach (uint mask in masks)
				output.Write(BitConverter.GetBytes(mask));
		}

		foreach (uint color in palette ?? [])
			output.Write([(byte)color, (byte)(color >> 8), (byte)(color >> 16), 0]);

		for (int row = 0; row < height; row++)
		{
			int y = topDown ? row : height - 1 - row;
			byte[] bytes = new byte[stride];

			for (int x = 0; x < width; x++)
				WritePixel(row: bytes, x, depth, value: pixel(x, y));

			output.Write(bytes);
		}

		for (int row = 0; row < height && includeMask; row++)
		{
			int y = topDown ? row : height - 1 - row;
			byte[] bytes = new byte[maskStride];

			for (int x = 0; x < width; x++)
			{
				if (leftOut?.Invoke(x, y) == true)
					bytes[x >> 3] |= (byte)(0x80 >> (x & 7));
			}

			output.Write(bytes);
		}

		return output.ToArray();
	}

	private static void WritePixel(byte[] row, int x, int depth, uint value)
	{
		switch (depth)
		{
			case 1 or 4 or 8:
				int bit = x * depth;
				row[bit >> 3] |= (byte)(value << (8 - depth - (bit & 7)));
				break;

			case 16:
				row[x * 2] = (byte)value;
				row[(x * 2) + 1] = (byte)(value >> 8);

				break;

			case 24:
				row[x * 3] = (byte)value;
				row[(x * 3) + 1] = (byte)(value >> 8);
				row[(x * 3) + 2] = (byte)(value >> 16);

				break;

			default:
				BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(x * 4), value);
				break;
		}
	}
}
