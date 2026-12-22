using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Pcx.Tests;

/// <summary>Builds PCX files of both forms from known pixels, with their own packer of runs, so the decoder meets each layout without the encoder under test.</summary>
internal static class PcxTestHelpers
{
	/// <summary>The palette of an 8-bit file: 256 colors, each as red, green and blue.</summary>
	internal static byte[] Palette() => [.. Enumerable.Range(0, 256).SelectMany(i => new[] { (byte)i, (byte)(255 - i), (byte)((i * 7) % 256) })];

	/// <summary>Builds the 128-byte header of a file.</summary>
	internal static byte[] Header(int width, int height, int bitsPerPixel, int planes, int bytesPerLine, int version = 5, int encoding = 1)
	{
		byte[] header = new byte[128];

		header[0] = 0x0A;
		header[1] = (byte)version;
		header[2] = (byte)encoding;
		header[3] = (byte)bitsPerPixel;

		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), (ushort)(width - 1));
		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)(height - 1));

		header[65] = (byte)planes;

		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(66), (ushort)bytesPerLine);

		return header;
	}

	/// <summary>Builds an 8-bit file whose pixel at a column and row is an index of <see cref="Palette"/>.</summary>
	internal static byte[] BuildIndexed(int width, int height, Func<int, int, int> index, int bytesPerLine = -1, bool marker = true, bool palette = true)
	{
		int stride = bytesPerLine < 0 ? width + (width % 2) : bytesPerLine;
		List<byte> lines = [];

		for (int y = 0; y < height; y++)
		{
			byte[] line = new byte[stride];

			for (int x = 0; x < width; x++)
				line[x] = (byte)index(x, y);

			lines.AddRange(line);
		}

		byte[] file = [.. Header(width, height, 8, 1, stride), .. Pack(lines, stride)];

		if (!palette)
			return file;

		return [.. file, .. new[] { marker ? (byte)0x0C : (byte)0x0D }, .. Palette()];
	}

	/// <summary>The length of the header, which the scanlines follow.</summary>
	internal const int HeaderLength = 128;

	/// <summary>
	/// Checks that the image of a cut file holds the rows of the whole file up to a row, and opaque black rows after it, and
	/// gives the number of rows that it kept.
	/// </summary>
	internal static int CountKeptRows(RasterImage cut, RasterImage whole, string label)
	{
		int rowBytes = cut.Width * 4;
		int kept = 0;

		while (kept < cut.Height && cut.Pixels.Span.Slice(kept * rowBytes, rowBytes).SequenceEqual(whole.Pixels.Span.Slice(kept * rowBytes, rowBytes)))
			kept++;

		for (int i = kept * rowBytes; i < cut.Pixels.Length; i += 4)
			Assert.AreSequenceEqual(new byte[] { 0, 0, 0, 255 }, cut.Pixels.Slice(i, 4).ToArray(), $"{label}: pixel {i / 4}");

		return kept;
	}

	/// <summary>Builds a 24-bit file whose pixel at a column and row is the red, green and blue that the function gives.</summary>
	internal static byte[] BuildPlanar(int width, int height, Func<int, int, byte[]> color, int bytesPerLine = -1)
	{
		int stride = bytesPerLine < 0 ? width + (width % 2) : bytesPerLine;
		List<byte> lines = [];

		for (int y = 0; y < height; y++)
		{
			byte[] line = new byte[stride * 3];

			for (int x = 0; x < width; x++)
			{
				byte[] rgb = color(x, y);

				line[x] = rgb[0];
				line[stride + x] = rgb[1];
				line[(stride * 2) + x] = rgb[2];
			}

			lines.AddRange(line);
		}

		return [.. Header(width, height, 8, 3, stride), .. Pack(lines, stride * 3)];
	}

	/// <summary>
	/// Packs scanlines as runs of at most 63, letting a run cross the end of a scanline, which a stream decoder reads the same.
	/// </summary>
	internal static byte[] Pack(List<byte> bytes, int lineLength)
	{
		List<byte> output = [];
		int index = 0;

		while (index < bytes.Count)
		{
			byte value = bytes[index];
			int run = 1;

			while (index + run < bytes.Count && run < 63 && bytes[index + run] == value)
				run++;

			if (run > 1 || (value & 0xC0) == 0xC0)
				output.Add((byte)(0xC0 | run));

			output.Add(value);
			index += run;
		}

		return [.. output];
	}
}
