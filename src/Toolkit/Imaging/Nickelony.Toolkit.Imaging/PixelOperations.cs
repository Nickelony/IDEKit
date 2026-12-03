using System.Runtime.Intrinsics;

namespace Nickelony.Toolkit.Imaging;

/// <summary>The pixel conversions and tests that the image formats share.</summary>
/// <remarks>
/// The methods work on spans, so a format package converts a row at a time and a host that holds its own pixel
/// buffer converts it in place of a copy. A source and a destination are either the same span or do not overlap.
/// </remarks>
public static class PixelOperations
{
	private static readonly Vector128<byte> s_swapRedBlue = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);

	/// <summary>Copies 4-byte pixels and swaps the red and the blue byte of each, which turns BGRA into RGBA and back.</summary>
	/// <param name="source">The pixels to read, four bytes each.</param>
	/// <param name="destination">Receives the converted pixels; it may be the same span as <paramref name="source"/>.</param>
	/// <exception cref="ArgumentException">
	/// The length of <paramref name="source"/> is no multiple of 4, or <paramref name="destination"/> is shorter.
	/// </exception>
	public static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination)
	{
		ValidateBufferLengths(source.Length, 4, destination.Length);

		int i = 0;

		if (Vector128.IsHardwareAccelerated)
		{
			for (; i + 16 <= source.Length; i += 16)
				Vector128.Shuffle(Vector128.Create(source[i..]), s_swapRedBlue).CopyTo(destination[i..]);
		}

		for (; i < source.Length; i += 4)
		{
			byte first = source[i];
			byte last = source[i + 2];

			destination[i] = last;
			destination[i + 1] = source[i + 1];
			destination[i + 2] = first;
			destination[i + 3] = source[i + 3];
		}
	}

	/// <summary>Turns 3-byte pixels in the order red, green, blue into opaque RGBA pixels.</summary>
	/// <param name="rgb">The pixels to read, three bytes each.</param>
	/// <param name="rgba">Receives four bytes for each pixel, with an alpha of 255.</param>
	/// <exception cref="ArgumentException">
	/// The length of <paramref name="rgb"/> is no multiple of 3, or <paramref name="rgba"/> is too short.
	/// </exception>
	public static void ExpandRgb(ReadOnlySpan<byte> rgb, Span<byte> rgba)
	{
		ValidateBufferLengths(rgb.Length, 3, rgba.Length);

		for (int source = 0, target = 0; source < rgb.Length; source += 3, target += 4)
		{
			rgba[target] = rgb[source];
			rgba[target + 1] = rgb[source + 1];
			rgba[target + 2] = rgb[source + 2];
			rgba[target + 3] = 255;
		}
	}

	/// <summary>Turns 3-byte pixels in the order blue, green, red into opaque RGBA pixels.</summary>
	/// <param name="bgr">The pixels to read, three bytes each.</param>
	/// <param name="rgba">Receives four bytes for each pixel, with an alpha of 255.</param>
	/// <exception cref="ArgumentException">
	/// The length of <paramref name="bgr"/> is no multiple of 3, or <paramref name="rgba"/> is too short.
	/// </exception>
	public static void ExpandBgr(ReadOnlySpan<byte> bgr, Span<byte> rgba)
	{
		ValidateBufferLengths(bgr.Length, 3, rgba.Length);

		for (int source = 0, target = 0; source < bgr.Length; source += 3, target += 4)
		{
			rgba[target] = bgr[source + 2];
			rgba[target + 1] = bgr[source + 1];
			rgba[target + 2] = bgr[source];
			rgba[target + 3] = 255;
		}
	}

	/// <summary>Replaces each palette index by the RGBA color of its palette entry.</summary>
	/// <param name="indices">One palette index per pixel.</param>
	/// <param name="palette">The palette, four bytes in the order red, green, blue, alpha for each entry.</param>
	/// <param name="rgba">Receives four bytes for each index.</param>
	/// <exception cref="ArgumentException">
	/// The length of <paramref name="palette"/> is no multiple of 4, or <paramref name="rgba"/> is too short.
	/// </exception>
	/// <exception cref="InvalidDataException">An index names an entry that the palette lacks.</exception>
	public static void ExpandPalette(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> palette, Span<byte> rgba)
	{
		if (palette.Length % 4 != 0)
			throw new ArgumentException($"The palette holds {palette.Length} bytes, which is no whole number of 4-byte entries.", nameof(palette));

		ValidateBufferLengths(indices.Length, 1, rgba.Length);

		int entries = palette.Length / 4;

		for (int i = 0; i < indices.Length; i++)
		{
			int index = indices[i];

			if (index >= entries)
				throw new InvalidDataException($"A pixel names the palette entry {index}, and the palette holds {entries}.");

			palette.Slice(index * 4, 4).CopyTo(rgba.Slice(i * 4, 4));
		}
	}

	/// <summary>Tells whether every pixel of RGBA data is fully opaque.</summary>
	/// <param name="rgba">The pixels to test, four bytes each.</param>
	/// <returns><see langword="true"/> when every alpha byte is 255, and for empty data.</returns>
	public static bool IsOpaque(ReadOnlySpan<byte> rgba)
	{
		for (int i = 3; i < rgba.Length; i += 4)
		{
			if (rgba[i] != 255)
				return false;
		}

		return true;
	}

	private static void ValidateBufferLengths(int sourceLength, int sourceStride, int destinationLength)
	{
		if (sourceLength % sourceStride != 0)
			throw new ArgumentException($"The source holds {sourceLength} bytes, which is no whole number of {sourceStride}-byte pixels.");

		if (destinationLength < sourceLength / sourceStride * 4)
			throw new ArgumentException($"The destination holds {destinationLength} bytes, which is too short for the source.");
	}
}
