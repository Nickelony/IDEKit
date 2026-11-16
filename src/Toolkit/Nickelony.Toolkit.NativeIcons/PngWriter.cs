using System.Buffers.Binary;
using System.IO.Compression;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Writes pixels as a PNG file with eight bits per channel.</summary>
/// <remarks>
/// An image with no transparent pixel is written as RGB and any other as RGBA. Each scanline takes the filter
/// that leaves the smallest sum of absolute residuals, which is the heuristic the PNG specification recommends,
/// and the image data is deflated at the optimal level.
/// </remarks>
internal static class PngWriter
{
	private const int FilterCount = 5;

	internal static byte[] Encode(RasterImage image)
	{
		ReadOnlySpan<byte> pixels = image.Pixels.Span;

		bool opaque = true;

		for (int i = 3; i < pixels.Length && opaque; i += 4)
			opaque = pixels[i] == 255;

		int channels = opaque ? 3 : 4;
		int rowLength = image.Width * channels;

		byte[] raw = new byte[(rowLength + 1) * image.Height];
		byte[] previous = new byte[rowLength];
		byte[] current = new byte[rowLength];

		byte[][] candidates = [.. Enumerable.Range(0, FilterCount).Select(_ => new byte[rowLength])];

		for (int y = 0; y < image.Height; y++)
		{
			Pack(pixels.Slice(y * image.Width * 4, image.Width * 4), current, channels);

			int best = 0;
			long bestCost = long.MaxValue;

			for (int filter = 0; filter < FilterCount; filter++)
			{
				ApplyFilter(filter, current, previous, destination: candidates[filter], bytesPerPixel: channels);

				long cost = Cost(candidates[filter]);

				if (cost < bestCost)
				{
					best = filter;
					bestCost = cost;
				}
			}

			int offset = y * (rowLength + 1);

			raw[offset] = (byte)best;
			candidates[best].CopyTo(raw, offset + 1);

			(previous, current) = (current, previous);
		}

		using var output = new MemoryStream();

		output.Write(PngChunkOperations.Signature);

		Span<byte> header = stackalloc byte[13];

		BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
		BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)image.Height);

		header[8] = 8;
		header[9] = opaque ? (byte)2 : (byte)6;

		PngChunkOperations.WriteChunk(output, "IHDR", header);
		PngChunkOperations.WriteChunk(output, "IDAT", Deflate(raw));
		PngChunkOperations.WriteChunk(output, "IEND", []);

		return output.ToArray();
	}

	private static byte[] Deflate(byte[] raw)
	{
		using var compressed = new MemoryStream();

		using (var deflater = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
			deflater.Write(raw);

		return compressed.ToArray();
	}

	private static void Pack(ReadOnlySpan<byte> rgba, Span<byte> destination, int channels)
	{
		for (int x = 0, target = 0; x < rgba.Length; x += 4, target += channels)
		{
			destination[target] = rgba[x];
			destination[target + 1] = rgba[x + 1];
			destination[target + 2] = rgba[x + 2];

			if (channels == 4)
				destination[target + 3] = rgba[x + 3];
		}
	}

	private static void ApplyFilter(int filter, byte[] current, byte[] previous, byte[] destination, int bytesPerPixel)
	{
		for (int i = 0; i < current.Length; i++)
		{
			int left = i >= bytesPerPixel ? current[i - bytesPerPixel] : 0;
			int up = previous[i];
			int upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;

			int predicted = filter switch
			{
				1 => left,
				2 => up,
				3 => (left + up) >> 1,
				4 => PngChunkOperations.Paeth(left, up, upLeft),
				_ => 0,
			};

			destination[i] = (byte)(current[i] - predicted);
		}
	}

	private static long Cost(byte[] filtered)
	{
		long cost = 0;

		foreach (byte value in filtered)
			cost += Math.Abs((int)(sbyte)value);

		return cost;
	}
}
