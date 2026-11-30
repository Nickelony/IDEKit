using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>
/// The PNG row filters for the encoder. Sub, Up and Average and the cost of a row run on 128-bit vectors, which every
/// processor architecture that the runtime accelerates supports, and Paeth stays scalar because each byte depends on three
/// neighbors. A destination never aliases a source.
/// </summary>
internal static class PngRowFilter
{
	private const int VectorSize = 16;

	/// <summary>Filter type 1: each byte minus the byte one pixel to the left.</summary>
	internal static void Sub(ReadOnlySpan<byte> current, Span<byte> destination, int bytesPerPixel)
	{
		int i = Math.Min(bytesPerPixel, current.Length);

		current[..i].CopyTo(destination);

		if (Vector128.IsHardwareAccelerated)
		{
			for (; i + VectorSize <= current.Length; i += VectorSize)
			{
				var value = Vector128.Create(current[i..]);
				var left = Vector128.Create(current[(i - bytesPerPixel)..]);

				(value - left).CopyTo(destination[i..]);
			}
		}

		for (; i < current.Length; i++)
			destination[i] = (byte)(current[i] - current[i - bytesPerPixel]);
	}

	/// <summary>Filter type 2: each byte minus the byte above it.</summary>
	internal static void Up(ReadOnlySpan<byte> current, ReadOnlySpan<byte> previous, Span<byte> destination)
	{
		int i = 0;

		if (Vector128.IsHardwareAccelerated)
		{
			for (; i + VectorSize <= current.Length; i += VectorSize)
				(Vector128.Create(current[i..]) - Vector128.Create(previous[i..])).CopyTo(destination[i..]);
		}

		for (; i < current.Length; i++)
			destination[i] = (byte)(current[i] - previous[i]);
	}

	/// <summary>Filter type 3: each byte minus the rounded-down average of the byte to its left and the byte above it.</summary>
	internal static void Average(ReadOnlySpan<byte> current, ReadOnlySpan<byte> previous, Span<byte> destination, int bytesPerPixel)
	{
		int i = 0;

		for (; i < Math.Min(bytesPerPixel, current.Length); i++)
			destination[i] = (byte)(current[i] - (previous[i] >> 1));

		if (Vector128.IsHardwareAccelerated)
		{
			for (; i + VectorSize <= current.Length; i += VectorSize)
			{
				var left = Vector128.Create(current[(i - bytesPerPixel)..]);
				var up = Vector128.Create(previous[i..]);

				// floor((a + b) / 2) without a wider type: the bits both share, plus half of the bits that differ.
				var average = (left & up) + (Vector128.ShiftRightLogical((left ^ up).AsUInt16(), 1).AsByte() & Vector128.Create((byte)0x7F));

				(Vector128.Create(current[i..]) - average).CopyTo(destination[i..]);
			}
		}

		for (; i < current.Length; i++)
			destination[i] = (byte)(current[i] - ((current[i - bytesPerPixel] + previous[i]) >> 1));
	}

	/// <summary>Filter type 4: each byte minus the Paeth predictor of the bytes to its left, above it and above that.</summary>
	internal static void Paeth(ReadOnlySpan<byte> current, ReadOnlySpan<byte> previous, Span<byte> destination, int bytesPerPixel)
	{
		for (int i = 0; i < current.Length; i++)
		{
			int left = i >= bytesPerPixel ? current[i - bytesPerPixel] : 0;
			int upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;

			destination[i] = (byte)(current[i] - PngChunkOperations.Paeth(left, previous[i], upLeft));
		}
	}

	/// <summary>The sum of the absolute values of a filtered row read as signed bytes, which the encoder minimizes.</summary>
	internal static long Cost(ReadOnlySpan<byte> filtered)
	{
		long cost = 0;
		int i = 0;

		if (Vector128.IsHardwareAccelerated)
		{
			var total = Vector128<uint>.Zero;

			for (; i + VectorSize <= filtered.Length; i += VectorSize)
			{
				// The absolute value of -128 stays 0x80, which read as unsigned is the 128 that the scalar form gives.
				var magnitude = Vector128.Abs(Vector128.Create(MemoryMarshal.Cast<byte, sbyte>(filtered[i..])[..VectorSize])).AsByte();

				var (low, high) = Vector128.Widen(magnitude);
				var (lowLow, lowHigh) = Vector128.Widen(low + high);

				total += lowLow + lowHigh;
			}

			cost = Vector128.Sum(total);
		}

		for (; i < filtered.Length; i++)
			cost += Math.Abs((int)(sbyte)filtered[i]);

		return cost;
	}
}
