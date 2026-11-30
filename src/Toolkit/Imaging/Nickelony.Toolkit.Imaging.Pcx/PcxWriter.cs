using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Pcx;

/// <summary>Writes pixels as a PCX file.</summary>
/// <remarks>
/// An image of at most 256 colors is written at 8 bits with its palette at the end, and any other at 24 bits in three planes.
/// The format has no alpha, so the alpha of a pixel is dropped and its color is written as it is. Each scanline is run-length
/// coded on its own.
/// </remarks>
internal static class PcxWriter
{
	private const int PaletteMarker = 0x0C;

	internal static byte[] Encode(RasterImage image)
	{
		ReadOnlySpan<byte> pixels = image.Pixels.Span;

		byte[]? palette = BuildPalette(pixels, out byte[] indexes);

		int planes = palette is null ? 3 : 1;
		int bytesPerLine = image.Width + (image.Width % 2);

		using var output = new MemoryStream();

		WriteHeader(output, image, planes, bytesPerLine);

		byte[] line = new byte[bytesPerLine * planes];

		for (int y = 0; y < image.Height; y++)
		{
			Array.Clear(line);

			if (palette is not null)
			{
				indexes.AsSpan(y * image.Width, image.Width).CopyTo(line);
			}
			else
			{
				for (int x = 0; x < image.Width; x++)
				{
					int source = ((y * image.Width) + x) * 4;

					line[x] = pixels[source];
					line[bytesPerLine + x] = pixels[source + 1];
					line[(bytesPerLine * 2) + x] = pixels[source + 2];
				}
			}

			WriteRuns(output, line);
		}

		if (palette is not null)
		{
			output.WriteByte(PaletteMarker);
			output.Write(palette);
		}

		return output.ToArray();
	}

	/// <summary>Collects the colors of the image in the order they first appear, or gives <see langword="null"/> when there are more than 256.</summary>
	private static byte[]? BuildPalette(ReadOnlySpan<byte> pixels, out byte[] indexes)
	{
		var seen = new Dictionary<int, byte>();
		byte[] palette = new byte[768];

		indexes = new byte[pixels.Length / 4];

		for (int i = 0; i < indexes.Length; i++)
		{
			int color = (pixels[i * 4] << 16) | (pixels[(i * 4) + 1] << 8) | pixels[(i * 4) + 2];

			if (!seen.TryGetValue(color, out byte index))
			{
				if (seen.Count == 256)
					return null;

				index = (byte)seen.Count;
				seen.Add(color, index);

				palette[index * 3] = pixels[i * 4];
				palette[(index * 3) + 1] = pixels[(i * 4) + 1];
				palette[(index * 3) + 2] = pixels[(i * 4) + 2];
			}

			indexes[i] = index;
		}

		return palette;
	}

	private static void WriteHeader(MemoryStream output, RasterImage image, int planes, int bytesPerLine)
	{
		Span<byte> header = stackalloc byte[PcxDecoder.HeaderLength];

		header[0] = 0x0A;
		header[1] = 5;
		header[2] = 1;
		header[3] = 8;

		BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)(image.Width - 1));
		BinaryPrimitives.WriteUInt16LittleEndian(header[10..], (ushort)(image.Height - 1));
		BinaryPrimitives.WriteUInt16LittleEndian(header[12..], 72);
		BinaryPrimitives.WriteUInt16LittleEndian(header[14..], 72);

		header[65] = (byte)planes;

		BinaryPrimitives.WriteUInt16LittleEndian(header[66..], (ushort)bytesPerLine);
		BinaryPrimitives.WriteUInt16LittleEndian(header[68..], 1);

		output.Write(header);
	}

	/// <summary>Writes a scanline as runs of up to 63 equal bytes, and as a run of one for a byte that would read as a run itself.</summary>
	private static void WriteRuns(MemoryStream output, byte[] line)
	{
		int index = 0;

		while (index < line.Length)
		{
			byte value = line[index];
			int run = 1;

			while (index + run < line.Length && run < 63 && line[index + run] == value)
				run++;

			if (run > 1 || (value & 0xC0) == 0xC0)
				output.WriteByte((byte)(0xC0 | run));

			output.WriteByte(value);

			index += run;
		}
	}
}
