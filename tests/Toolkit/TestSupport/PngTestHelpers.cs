using System.Buffers.Binary;
using System.IO.Compression;

namespace Nickelony.Toolkit.Testing;

/// <summary>
/// Builds PNG files of any color type, depth, filter and interlace from known samples, and the pixels
/// each must decode to.
/// </summary>
internal static class PngTestHelpers
{
	private static readonly int[] s_columnStart = [0, 4, 0, 2, 0, 1, 0];
	private static readonly int[] s_rowStart = [0, 0, 4, 0, 2, 0, 1];
	private static readonly int[] s_columnStep = [8, 8, 4, 4, 2, 2, 1];
	private static readonly int[] s_rowStep = [8, 8, 8, 4, 4, 2, 2];

	private static readonly byte[] s_signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	private static readonly Lazy<byte[]> s_decompressionBomb = new(() => ZeroImage(width: 8192, height: 8192, depth: 16, colorType: 6));

	/// <summary>The eight bytes that start every PNG file.</summary>
	internal static ReadOnlySpan<byte> Signature => s_signature;

	/// <summary>Writes one chunk: the length, the type, the data and the CRC-32 of the type and the data.</summary>
	internal static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
	{
		byte[] typeAndData = new byte[4 + data.Length];

		for (int i = 0; i < 4; i++)
			typeAndData[i] = (byte)type[i];

		data.CopyTo(typeAndData.AsSpan(4));

		Span<byte> number = stackalloc byte[4];

		BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length);
		output.Write(number);
		output.Write(typeAndData);

		BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typeAndData));
		output.Write(number);
	}

	/// <summary>Computes the CRC-32 of the PNG specification bit by bit, which needs no table.</summary>
	internal static uint Crc32(ReadOnlySpan<byte> bytes)
	{
		uint crc = 0xFFFFFFFF;

		foreach (byte value in bytes)
		{
			crc ^= value;

			for (int bit = 0; bit < 8; bit++)
				crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
		}

		return crc ^ 0xFFFFFFFF;
	}

	internal static int Channels(int colorType)
	{
		return colorType switch
		{
			0 or 3 => 1,
			2 => 3,
			4 => 2,
			_ => 4,
		};
	}

	/// <summary>
	/// Builds a PNG whose scanlines cycle through the five filter types, so every filter meets every neighbor rule.
	/// </summary>
	/// <param name="samples">
	/// The samples of every pixel in row order, one value below <c>2^depth</c> for each channel.
	/// </param>
	/// <param name="palette">The PLTE bytes of a palette image.</param>
	/// <param name="transparency">The tRNS bytes, or <see langword="null"/> for none.</param>
	internal static byte[] Build(
		int width,
		int height,
		int depth,
		int colorType,
		bool interlaced,
		int[] samples,
		byte[]? palette = null,
		byte[]? transparency = null,
		int firstFilter = 0
	)
	{
		int channels = Channels(colorType);
		using var raw = new MemoryStream();

		foreach ((int ColumnStart, int ColumnStep, int RowStart, int RowStep) pass in Passes(width, height, interlaced))
		{
			byte[] previous = [];
			int rowIndex = 0;

			for (int y = pass.RowStart; y < height; y += pass.RowStep)
			{
				int[] rowSamples =
				[
					.. Enumerable
						.Range(0, PassWidth(width, pass))
						.SelectMany(column =>
							Enumerable
								.Range(0, channels)
								.Select(channel => samples[(((y * width) + pass.ColumnStart + (column * pass.ColumnStep)) * channels) + channel])
						),
				];

				byte[] packed = Pack(rowSamples, depth);
				previous = previous.Length == 0 ? new byte[packed.Length] : previous;

				int filter = (firstFilter + rowIndex) % 5;
				raw.WriteByte((byte)filter);
				raw.Write(Filter(filter, row: packed, previous, bytesPerPixel: Math.Max(1, channels * depth / 8)));

				previous = packed;
				rowIndex++;
			}
		}

		using var compressed = new MemoryStream();

		using (var deflater = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
			deflater.Write(raw.ToArray());

		using var file = new MemoryStream();

		file.Write(Signature);

		byte[] header = new byte[13];

		header[3] = (byte)width;
		header[7] = (byte)height;
		header[8] = (byte)depth;
		header[9] = (byte)colorType;
		header[12] = interlaced ? (byte)1 : (byte)0;

		WriteChunk(file, "IHDR", header);

		if (palette is not null)
			WriteChunk(file, "PLTE", palette);

		if (transparency is not null)
			WriteChunk(file, "tRNS", transparency);

		WriteChunk(file, "IDAT", compressed.ToArray());
		WriteChunk(file, "IEND", []);

		return file.ToArray();
	}

	/// <summary>
	/// Builds a PNG that holds only its IHDR and IEND chunks, with the width and height the header states.
	/// </summary>
	internal static byte[] HeaderOnly(uint width, uint height, int depth = 8, int colorType = 6) =>
		Assemble(width, height, depth, colorType, imageData: null);

	/// <summary>
	/// A valid 8192 by 8192 PNG of 16-bit RGBA whose compressed data is about half a megabyte and whose raw scanlines
	/// fill over 500 MiB.
	/// </summary>
	internal static byte[] DecompressionBomb() => s_decompressionBomb.Value;

	/// <summary>
	/// Builds a valid PNG whose every scanline is zero, which deflate shrinks by a factor of about a thousand.
	/// </summary>
	internal static byte[] ZeroImage(int width, int height, int depth = 8, int colorType = 6)
	{
		byte[] scanline = new byte[1 + (((width * Channels(colorType) * depth) + 7) / 8)];

		using var compressed = new MemoryStream();

		using (var deflater = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
		{
			for (int row = 0; row < height; row++)
				deflater.Write(scanline);
		}

		return Assemble(width: (uint)width, height: (uint)height, depth, colorType, imageData: compressed.ToArray());
	}

	private static byte[] Assemble(uint width, uint height, int depth, int colorType, byte[]? imageData)
	{
		using var file = new MemoryStream();

		file.Write(Signature);

		byte[] header = new byte[13];

		BinaryPrimitives.WriteUInt32BigEndian(header, width);
		BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), height);

		header[8] = (byte)depth;
		header[9] = (byte)colorType;

		WriteChunk(file, "IHDR", header);

		if (imageData is not null)
			WriteChunk(file, "IDAT", imageData);

		WriteChunk(file, "IEND", []);

		return file.ToArray();
	}

	/// <summary>Computes the 8-bit RGBA pixels that the specification gives for the samples.</summary>
	internal static byte[] Expected(
		int width,
		int height,
		int depth,
		int colorType,
		int[] samples,
		byte[]? palette = null,
		byte[]? transparency = null
	)
	{
		int channels = Channels(colorType);
		byte[] rgba = new byte[width * height * 4];

		for (int i = 0; i < width * height; i++)
		{
			int s0 = samples[i * channels];
			int s1 = channels > 1 ? samples[(i * channels) + 1] : 0;
			int s2 = channels > 2 ? samples[(i * channels) + 2] : 0;
			int s3 = channels > 3 ? samples[(i * channels) + 3] : 0;

			(int r, int g, int b, int a) = colorType switch
			{
				0 => (Scale(s0, depth), Scale(s0, depth), Scale(s0, depth), IsTransparent(transparency, s0) ? 0 : 255),
				2 => (Scale(s0, depth), Scale(s1, depth), Scale(s2, depth), IsTransparent(transparency, s0, s1, s2) ? 0 : 255),

				3 => (
					palette![s0 * 3],
					palette[(s0 * 3) + 1],
					palette[(s0 * 3) + 2],
					transparency is not null && s0 < transparency.Length ? transparency[s0] : 255
				),

				4 => (Scale(s0, depth), Scale(s0, depth), Scale(s0, depth), Scale(s1, depth)),
				_ => (Scale(s0, depth), Scale(s1, depth), Scale(s2, depth), Scale(s3, depth)),
			};

			rgba[i * 4] = (byte)r;
			rgba[(i * 4) + 1] = (byte)g;
			rgba[(i * 4) + 2] = (byte)b;
			rgba[(i * 4) + 3] = (byte)a;
		}

		return rgba;
	}

	internal static int Scale(int sample, int depth)
	{
		return depth switch
		{
			8 => sample,
			16 => ((sample * 255) + 32767) / 65535,
			_ => sample * 255 / ((1 << depth) - 1),
		};
	}

	/// <summary>Writes the big-endian 16-bit transparent samples that a gray or RGB tRNS chunk holds.</summary>
	internal static byte[] TransparentColor(params int[] samples) => [.. samples.SelectMany(sample => new[] { (byte)(sample >> 8), (byte)sample })];

	private static bool IsTransparent(byte[]? transparency, params int[] samples)
	{
		if (transparency is null)
			return false;

		for (int i = 0; i < samples.Length; i++)
		{
			if (((transparency[i * 2] << 8) | transparency[(i * 2) + 1]) != samples[i])
				return false;
		}

		return true;
	}

	private static IEnumerable<(int ColumnStart, int ColumnStep, int RowStart, int RowStep)> Passes(int width, int height, bool interlaced)
	{
		if (!interlaced)
		{
			yield return (0, 1, 0, 1);
			yield break;
		}

		for (int pass = 0; pass < 7; pass++)
		{
			(int, int, int, int) candidate = (s_columnStart[pass], s_columnStep[pass], s_rowStart[pass], s_rowStep[pass]);

			if (candidate.Item1 < width && candidate.Item3 < height)
				yield return candidate;
		}
	}

	private static int PassWidth(int width, (int ColumnStart, int ColumnStep, int RowStart, int RowStep) pass) =>
		(width - pass.ColumnStart + pass.ColumnStep - 1) / pass.ColumnStep;

	private static byte[] Pack(int[] samples, int depth)
	{
		if (depth == 16)
			return [.. samples.SelectMany(sample => new[] { (byte)(sample >> 8), (byte)sample })];

		if (depth == 8)
			return [.. samples.Select(sample => (byte)sample)];

		byte[] packed = new byte[((samples.Length * depth) + 7) / 8];

		for (int i = 0; i < samples.Length; i++)
		{
			int bit = i * depth;
			packed[bit >> 3] |= (byte)(samples[i] << (8 - depth - (bit & 7)));
		}

		return packed;
	}

	private static byte[] Filter(int filter, byte[] row, byte[] previous, int bytesPerPixel)
	{
		byte[] filtered = new byte[row.Length];

		for (int i = 0; i < row.Length; i++)
		{
			int left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
			int up = previous[i];
			int upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;

			int predicted = filter switch
			{
				1 => left,
				2 => up,
				3 => (left + up) / 2,
				4 => Paeth(left, up, upLeft),
				_ => 0,
			};

			filtered[i] = (byte)(row[i] - predicted);
		}

		return filtered;
	}

	private static int Paeth(int a, int b, int c)
	{
		int p = a + b - c;
		int pa = Math.Abs(p - a);
		int pb = Math.Abs(p - b);
		int pc = Math.Abs(p - c);

		return pa <= pb && pa <= pc ? a
			: pb <= pc ? b
			: c;
	}
}
