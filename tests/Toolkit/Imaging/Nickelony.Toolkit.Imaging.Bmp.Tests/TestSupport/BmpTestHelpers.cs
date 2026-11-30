using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp.Tests;

/// <summary>
/// Builds bitmaps of every header, depth and compression from known pixels, so the decoder meets each layout.
/// </summary>
internal static class BmpTestHelpers
{
	/// <summary>Builds a bitmap with no file header.</summary>
	/// <param name="pixel">
	/// The value of the pixel at a column and row: a palette index, a packed 16-bit value, <c>0xRRGGBB</c> for 24 bits
	/// or <c>0xAARRGGBB</c> for 32 bits.
	/// </param>
	/// <param name="palette">The palette as <c>0xRRGGBB</c> values, for a depth of 8 bits or less.</param>
	/// <param name="masks">The red, green, blue and optionally alpha masks of a bit field bitmap.</param>
	/// <param name="compression">The compression code, which is 0, or 3 when the masks are given, unless stated.</param>
	/// <param name="headerLength">The length of the header: 12, 40, 52, 56, 108 or 124.</param>
	/// <param name="colorsUsed">The color count that the header states, which is the palette length unless stated.</param>
	/// <param name="rawRows">The bytes that replace the pixel rows, for run-length coded data.</param>
	/// <param name="paletteGap">The bytes between the palette and the pixel rows.</param>
	internal static byte[] BuildDib(
		int width,
		int height,
		int depth,
		Func<int, int, uint>? pixel = null,
		uint[]? palette = null,
		uint[]? masks = null,
		uint? compression = null,
		bool topDown = false,
		int headerLength = 40,
		uint? colorsUsed = null,
		byte[]? rawRows = null,
		int paletteGap = 0
	) => Build(width, height, depth, pixel, palette, masks, compression, topDown, headerLength, colorsUsed, rawRows, paletteGap).Dib;

	/// <summary>Builds a BMP file, whose pixel data starts where the header says.</summary>
	internal static byte[] BuildFile(
		int width,
		int height,
		int depth,
		Func<int, int, uint>? pixel = null,
		uint[]? palette = null,
		uint[]? masks = null,
		uint? compression = null,
		bool topDown = false,
		int headerLength = 40,
		uint? colorsUsed = null,
		byte[]? rawRows = null,
		int paletteGap = 0
	)
	{
		(byte[] dib, int dataStart) = Build(width, height, depth, pixel, palette, masks, compression, topDown, headerLength, colorsUsed, rawRows, paletteGap);

		return WrapAsFile(dib, dataStart);
	}

	/// <summary>Puts the 14-byte file header in front of a bitmap whose pixel data starts at an offset.</summary>
	internal static byte[] WrapAsFile(byte[] dib, int dataStart)
	{
		byte[] file = new byte[14 + dib.Length];

		file[0] = (byte)'B';
		file[1] = (byte)'M';

		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(2), (uint)file.Length);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(10), (uint)(14 + dataStart));

		dib.CopyTo(file, 14);

		return file;
	}

	/// <summary>The red, green, blue and alpha bytes of a color, with an alpha of 255 unless stated.</summary>
	internal static byte[] Rgba(uint rgb, byte alpha = 255) => [(byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha];

	/// <summary>The bytes of one pixel of an image, at a column and row.</summary>
	internal static byte[] Pixel(RasterImage image, int x, int y) => image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray();

	/// <summary>A color that differs from pixel to pixel, so a misplaced row or column shows.</summary>
	internal static uint ColorOf(int x, int y) =>
		(uint)((((x * 40) + 5) % 256 << 16) | (((y * 50) + 9) % 256 << 8) | (((x + y) * 20) + 3) % 256);

	private static (byte[] Dib, int DataStart) Build(
		int width,
		int height,
		int depth,
		Func<int, int, uint>? pixel,
		uint[]? palette,
		uint[]? masks,
		uint? compression,
		bool topDown,
		int headerLength,
		uint? colorsUsed,
		byte[]? rawRows,
		int paletteGap
	)
	{
		int stride = ((width * depth) + 31) / 32 * 4;

		using var output = new MemoryStream();
		byte[] header = new byte[headerLength];

		BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)headerLength);

		if (headerLength == 12)
		{
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)width);
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)height);
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), 1);
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)depth);
		}
		else
		{
			BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), width);
			BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), topDown ? -height : height);
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), 1);
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), (ushort)depth);
			BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), compression ?? (masks is null ? 0u : masks.Length == 4 && headerLength == 40 ? 6u : 3u));
			BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(32), colorsUsed ?? (uint)(palette?.Length ?? 0));

			if (masks is not null && headerLength >= 52)
			{
				for (int i = 0; i < Math.Min(masks.Length, headerLength >= 56 ? 4 : 3); i++)
					BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40 + (i * 4)), masks[i]);
			}
		}

		output.Write(header);

		if (masks is not null && headerLength == 40)
		{
			foreach (uint mask in masks)
				output.Write(BitConverter.GetBytes(mask));
		}

		foreach (uint color in palette ?? [])
		{
			if (headerLength == 12)
				output.Write([(byte)color, (byte)(color >> 8), (byte)(color >> 16)]);
			else
				output.Write([(byte)color, (byte)(color >> 8), (byte)(color >> 16), 0]);
		}

		output.Write(new byte[paletteGap]);

		int dataStart = (int)output.Length;

		if (rawRows is not null)
		{
			output.Write(rawRows);
			return (output.ToArray(), dataStart);
		}

		Func<int, int, uint> read = pixel ?? ColorOf;

		for (int row = 0; row < height; row++)
		{
			int y = topDown ? row : height - 1 - row;
			byte[] bytes = new byte[stride];

			for (int x = 0; x < width; x++)
				WritePixel(bytes, x, depth, read(x, y));

			output.Write(bytes);
		}

		return (output.ToArray(), dataStart);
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
