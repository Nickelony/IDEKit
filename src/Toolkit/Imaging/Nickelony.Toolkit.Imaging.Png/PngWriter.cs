using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.Intrinsics;

namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>Writes pixels as a PNG file with eight bits per channel.</summary>
/// <remarks>
/// Pixels with no transparent pixel are written as RGB and any other as RGBA. In <see cref="PngEncodeMode.Smallest"/> each
/// scanline takes the filter that leaves the smallest sum of absolute residuals, which is the heuristic the PNG specification
/// recommends, and the image data is deflated at the optimal level. In <see cref="PngEncodeMode.Fast"/> each scanline takes
/// the Sub filter and the data is deflated at the fastest level.
/// </remarks>
internal static class PngWriter
{
	private const int FilterCount = 5;

	private static readonly Vector128<byte> s_rgbaToRgb = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 0, 0, 0, 0);
	private static readonly Vector128<byte> s_bgraToRgb = Vector128.Create((byte)2, 1, 0, 6, 5, 4, 10, 9, 8, 14, 13, 12, 0, 0, 0, 0);

	/// <summary>Encodes pixels whose bytes run in the order red, green, blue, alpha, or blue, green, red, alpha.</summary>
	internal static byte[] Encode(ReadOnlySpan<byte> pixels, int width, int height, bool bgra, PngEncodeOptions options)
	{
		bool opaque = PixelOperations.IsOpaque(pixels);

		int channels = opaque ? 3 : 4;
		int rowLength = width * channels;
		bool fast = options.Mode is PngEncodeMode.Fast;

		byte[] raw = new byte[(rowLength + 1) * height];
		byte[] previous = new byte[rowLength];
		byte[] current = new byte[rowLength];

		byte[][] candidates = fast ? [] : [.. Enumerable.Range(0, FilterCount).Select(_ => new byte[rowLength])];

		for (int y = 0; y < height; y++)
		{
			Pack(pixels.Slice(y * width * 4, width * 4), current, channels, bgra);

			int offset = y * (rowLength + 1);

			if (fast)
			{
				raw[offset] = 1;
				PngRowFilter.Sub(current, raw.AsSpan(offset + 1, rowLength), channels);
			}
			else
			{
				int best = FilterSmallest(current, previous, candidates, channels);

				raw[offset] = (byte)best;
				candidates[best].CopyTo(raw, offset + 1);
			}

			(previous, current) = (current, previous);
		}

		using var output = new MemoryStream();

		output.Write(PngChunkOperations.Signature);

		Span<byte> header = stackalloc byte[13];

		BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
		BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)height);

		header[8] = 8;
		header[9] = opaque ? (byte)2 : (byte)6;

		PngChunkOperations.WriteChunk(output, "IHDR", header);
		PngChunkOperations.WriteChunk(output, "IDAT", Deflate(raw, fast ? CompressionLevel.Fastest : CompressionLevel.Optimal));
		PngChunkOperations.WriteChunk(output, "IEND", []);

		return output.ToArray();
	}

	private static int FilterSmallest(byte[] current, byte[] previous, byte[][] candidates, int bytesPerPixel)
	{
		current.CopyTo(candidates[0], 0);

		PngRowFilter.Sub(current, candidates[1], bytesPerPixel);
		PngRowFilter.Up(current, previous, candidates[2]);
		PngRowFilter.Average(current, previous, candidates[3], bytesPerPixel);
		PngRowFilter.Paeth(current, previous, candidates[4], bytesPerPixel);

		int best = 0;
		long bestCost = long.MaxValue;

		for (int filter = 0; filter < FilterCount; filter++)
		{
			long cost = PngRowFilter.Cost(candidates[filter]);

			if (cost < bestCost)
			{
				best = filter;
				bestCost = cost;
			}
		}

		return best;
	}

	private static byte[] Deflate(byte[] raw, CompressionLevel level)
	{
		using var compressed = new MemoryStream();

		using (var deflater = new ZLibStream(compressed, level, leaveOpen: true))
			deflater.Write(raw);

		return compressed.ToArray();
	}

	/// <summary>Turns a row of 4-byte pixels into the red, green, blue (and alpha) bytes of a PNG row.</summary>
	internal static void Pack(ReadOnlySpan<byte> source, Span<byte> destination, int channels, bool bgra)
	{
		if (channels == 4)
		{
			if (bgra)
				PixelOperations.SwapRedBlue(source, destination);
			else
				source.CopyTo(destination);

			return;
		}

		int x = 0;
		int target = 0;

		if (Vector128.IsHardwareAccelerated)
		{
			var shuffle = bgra ? s_bgraToRgb : s_rgbaToRgb;

			// Each step stores 16 bytes, of which 12 are pixels, and the next step overwrites the other 4.
			for (; x + 16 <= source.Length && target + 16 <= destination.Length; x += 16, target += 12)
				Vector128.Shuffle(Vector128.Create(source[x..]), shuffle).CopyTo(destination[target..]);
		}

		int red = bgra ? 2 : 0;
		int blue = bgra ? 0 : 2;

		for (; x < source.Length; x += 4, target += 3)
		{
			destination[target] = source[x + red];
			destination[target + 1] = source[x + 1];
			destination[target + 2] = source[x + blue];
		}
	}
}
