namespace Nickelony.Toolkit.Imaging.Bmp;

/// <summary>Decodes the run-length coded rows of an RLE4 or RLE8 bitmap.</summary>
/// <remarks>
/// A run that reaches past the end of its row, or a jump past the last row, is clipped, so a damaged file decodes
/// as much of its image as it holds. A pixel that no run writes stays transparent, and so does each pixel after coded rows
/// that end inside a command.
/// </remarks>
internal static class BmpRleDecoder
{
	private const byte EndOfLine = 0;
	private const byte EndOfBitmap = 1;
	private const byte Jump = 2;

	private const string CutMessage = "The coded rows of the bitmap are truncated.";

	/// <param name="dib">The bitmap, starting at its header.</param>
	/// <param name="header">The header of the bitmap.</param>
	/// <param name="palette">The palette as RGBA colors.</param>
	/// <param name="dataStart">The offset of the coded rows.</param>
	/// <param name="bytesConsumed">Receives the offset at which the coded rows end.</param>
	/// <param name="cut">
	/// Receives where the coded rows end when they end inside a command, which keeps the pixels written before it, and
	/// otherwise <see langword="null"/>.
	/// </param>
	/// <exception cref="InvalidDataException">A pixel names a color that the palette lacks.</exception>
	internal static byte[] Decode(ReadOnlySpan<byte> dib, BmpHeader header, byte[] palette, int dataStart, out int bytesConsumed, out string? cut)
	{
		ReadOnlySpan<byte> coded = dib[dataStart..];

		BmpDecoder.ValidateEnoughRleData(header, coded.Length);

		byte[] pixels = new byte[header.Width * header.Height * 4];
		bool fourBit = header.Compression == BmpCompressionKind.Rle4;

		int entries = palette.Length / 4;
		int position = 0;

		int x = 0;
		int row = 0;

		cut = null;

		while (position < coded.Length)
		{
			if (coded.Length - position < 2)
			{
				cut = CutMessage;
				position = coded.Length;

				break;
			}

			byte count = coded[position];
			byte value = coded[position + 1];

			position += 2;

			if (count > 0)
			{
				for (int i = 0; i < count; i++)
				{
					int index = fourBit ? (i % 2 == 0 ? value >> 4 : value & 0xF) : value;

					Put(pixels, header, palette, entries, x + i, row, index);
				}

				x = Math.Min(x + count, header.Width);
				continue;
			}

			if (value == EndOfBitmap)
				break;

			if (value == EndOfLine)
			{
				x = 0;
				row = Math.Min(row + 1, header.Height);
			}
			else if (value == Jump)
			{
				if (coded.Length - position < 2)
				{
					cut = CutMessage;
					position = coded.Length;

					break;
				}

				x = Math.Min(x + coded[position], header.Width);
				row = Math.Min(row + coded[position + 1], header.Height);

				position += 2;
			}
			else
			{
				int dataBytes = fourBit ? (value + 1) / 2 : value;

				if (coded.Length - position < dataBytes)
				{
					cut = CutMessage;

					// The pixels of the cut run that the data holds are kept.
					int present = fourBit ? (coded.Length - position) * 2 : coded.Length - position;
					ReadLiteral(coded[position..], present, fourBit, pixels, header, palette, entries, x, row);
					position = coded.Length;

					break;
				}

				position += ReadLiteral(coded[position..], value, fourBit, pixels, header, palette, entries, x, row);
				x = Math.Min(x + value, header.Width);
			}
		}

		bytesConsumed = dataStart + position;

		return pixels;
	}

	/// <summary>
	/// Reads the pixels that an absolute run stores as they are, and gives the bytes it takes, with its padding to a whole number of
	/// words. The caller checks that the data holds the pixels.
	/// </summary>
	private static int ReadLiteral(
		ReadOnlySpan<byte> coded,
		int count,
		bool fourBit,
		byte[] pixels,
		BmpHeader header,
		byte[] palette,
		int entries,
		int x,
		int row
	)
	{
		int dataBytes = fourBit ? (count + 1) / 2 : count;
		int taken = dataBytes + (dataBytes % 2);

		for (int i = 0; i < count; i++)
		{
			int index = fourBit ? (i % 2 == 0 ? coded[i / 2] >> 4 : coded[i / 2] & 0xF) : coded[i];

			Put(pixels, header, palette, entries, x + i, row, index);
		}

		// The padding byte may be missing at the very end of the data, where the bitmap ends with the run.
		return Math.Min(taken, coded.Length);
	}

	/// <summary>Writes one pixel of the coded row, which counts from the bottom of the image, and drops one outside the image.</summary>
	private static void Put(byte[] pixels, BmpHeader header, byte[] palette, int entries, int x, int row, int index)
	{
		if (x >= header.Width || row >= header.Height)
			return;

		if (index >= entries)
			throw new InvalidDataException($"A pixel of the bitmap names the palette entry {index}, and the palette holds {entries}.");

		palette.AsSpan(index * 4, 4).CopyTo(pixels.AsSpan((((header.Height - 1 - row) * header.Width) + x) * 4, 4));
	}
}
