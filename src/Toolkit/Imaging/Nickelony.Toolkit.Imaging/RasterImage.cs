namespace Nickelony.Toolkit.Imaging;

/// <summary>
/// The decoded pixels of one image, as 8-bit red, green, blue and alpha values with straight (not premultiplied) alpha.
/// </summary>
/// <remarks>
/// The pixels run row by row from the top, four bytes each in the order red, green, blue, alpha. A color value
/// is a gamma-encoded sRGB value, as PNG and ICO files hold it, and <see cref="Resize"/> averages in linear light.
/// </remarks>
public sealed class RasterImage
{
	/// <summary>Creates an image from its pixels.</summary>
	/// <param name="width">The width in pixels, from 1 to <see cref="MaxSize"/>.</param>
	/// <param name="height">The height in pixels, from 1 to <see cref="MaxSize"/>.</param>
	/// <param name="pixels">The red, green, blue and alpha bytes of every pixel, row by row from the top.</param>
	/// <exception cref="ArgumentOutOfRangeException">A size is outside its range.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="pixels"/> does not hold exactly four bytes for each pixel.
	/// </exception>
	public RasterImage(int width, int height, ReadOnlyMemory<byte> pixels)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaxSize);
		ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaxSize);

		if (pixels.Length != (long)width * height * 4)
		{
			throw new ArgumentException(
				$"A {width} by {height} image holds {(long)width * height * 4} bytes of pixels, not {pixels.Length}.",
				nameof(pixels)
			);
		}

		Width = width;
		Height = height;
		Pixels = pixels;
	}

	/// <summary>The most pixels an image is wide or high.</summary>
	/// <remarks>
	/// The value is 16384, the largest power of two whose square of 4-byte pixels still fits in one array, so a
	/// texture of any common size is in range. The pixel bound of each decode call, which
	/// <see cref="DefaultMaxPixels"/> sets unless the caller gives another, is what keeps a decode from allocating
	/// more than a host expects.
	/// </remarks>
	public static int MaxSize => 16384;

	/// <summary>
	/// The most pixels, as width times height, that a decoder reads from one image when the caller gives no bound
	/// of its own; a square of 4096 pixels.
	/// </summary>
	/// <remarks>
	/// A decoder reads the header first and refuses a larger image before it allocates any pixel, so a few
	/// kilobytes of data cannot allocate hundreds of megabytes. A host that reads larger textures passes a bound of
	/// its own, which never lifts the limit of <see cref="MaxSize"/> on each side.
	/// </remarks>
	public static int DefaultMaxPixels => 4096 * 4096;

	/// <summary>The width in pixels.</summary>
	public int Width { get; }

	/// <summary>The height in pixels.</summary>
	public int Height { get; }

	/// <summary>The red, green, blue and alpha bytes of every pixel, row by row from the top.</summary>
	public ReadOnlyMemory<byte> Pixels { get; }

	/// <summary>Scales the image to another size.</summary>
	/// <param name="width">The new width in pixels.</param>
	/// <param name="height">The new height in pixels.</param>
	/// <returns>A new image; this image when the size is the same.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// A size is outside the range from 1 to <see cref="MaxSize"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A side that shrinks takes the area average of the source pixels it covers,
	/// weighted by how much of each pixel it covers, and a side that grows interpolates linearly between the two
	/// nearest source pixels. The average runs in linear light on premultiplied alpha, so a half-covered edge pixel
	/// of a transparent area carries the color of the opaque side and no dark fringe.
	/// </para>
	/// <para>
	/// A flat color stays that color at every size.
	/// </para>
	/// </remarks>
	public RasterImage Resize(int width, int height)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaxSize);
		ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaxSize);

		return width == Width && height == Height ? this : new RasterImage(width, height, RasterOperations.Resize(this, width, height));
	}
}
