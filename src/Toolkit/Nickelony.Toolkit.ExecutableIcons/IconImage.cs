namespace Nickelony.Toolkit.ExecutableIcons;

/// <summary>One image of an icon, stored the way an ICO file and a PE resource store it.</summary>
/// <remarks>
/// The data is either a PNG file or a device-independent bitmap, which is a <c>BITMAPINFOHEADER</c> whose height counts the color rows
/// and the mask rows together, followed by the color bits and the one-bit mask. <see cref="IsPng"/> tells the two apart.
/// </remarks>
public sealed class IconImage
{
	private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	/// <summary>Creates an image of the given size and stored data.</summary>
	/// <param name="width">The width in pixels, from 1 to <see cref="MaxSize"/>.</param>
	/// <param name="height">The height in pixels, from 1 to <see cref="MaxSize"/>.</param>
	/// <param name="bitsPerPixel">The color depth, from 0 to 32; 0 means that the data does not say.</param>
	/// <param name="data">The stored PNG or bitmap bytes.</param>
	/// <exception cref="ArgumentOutOfRangeException">A size or the depth is outside its range.</exception>
	/// <exception cref="ArgumentException"><paramref name="data"/> is empty.</exception>
	public IconImage(int width, int height, int bitsPerPixel, ReadOnlyMemory<byte> data)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaxSize);
		ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaxSize);
		ArgumentOutOfRangeException.ThrowIfNegative(bitsPerPixel);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(bitsPerPixel, 32);

		if (data.IsEmpty)
			throw new ArgumentException("The image data is empty.", nameof(data));

		Width = width;
		Height = height;
		BitsPerPixel = bitsPerPixel;
		Data = data;
	}

	/// <summary>The most pixels an icon image is wide or high.</summary>
	public static int MaxSize => 256;

	/// <summary>The width in pixels.</summary>
	public int Width { get; }

	/// <summary>The height in pixels.</summary>
	public int Height { get; }

	/// <summary>The color depth, or 0 where the stored data does not say.</summary>
	public int BitsPerPixel { get; }

	/// <summary>The stored PNG or bitmap bytes.</summary>
	public ReadOnlyMemory<byte> Data { get; }

	/// <summary>Whether <see cref="Data"/> is a PNG file and not a bitmap.</summary>
	public bool IsPng => Data.Span.StartsWith(PngSignature);
}
