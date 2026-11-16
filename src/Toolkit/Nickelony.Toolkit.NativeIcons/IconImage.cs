namespace Nickelony.Toolkit.NativeIcons;

/// <summary>One image of an icon, stored as the bytes of a PNG file or of a device-independent bitmap.</summary>
/// <remarks>
/// <para>
/// An ICO file and a PE resource store the data this way. A bitmap is a <c>BITMAPINFOHEADER</c>
/// whose height counts the color rows and the mask rows together, followed by the color bits and the one-bit mask.
/// <see cref="IsPng"/> tells the two apart.
/// </para>
/// <para>
/// The image keeps the stored bytes unchanged. <see cref="Decode"/> reads the pixels,
/// and <see cref="FromPng"/> and <see cref="FromBitmap"/> store pixels in either form.
/// </para>
/// </remarks>
public sealed class IconImage
{
	private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	/// <summary>Creates an image of the given size and stored data.</summary>
	/// <param name="width">The width in pixels, from 1 to <see cref="RasterImage.MaxSize"/>.</param>
	/// <param name="height">The height in pixels, from 1 to <see cref="RasterImage.MaxSize"/>.</param>
	/// <param name="bitsPerPixel">The color depth, from 0 to 32; 0 means that the data does not say.</param>
	/// <param name="data">The stored PNG or bitmap bytes.</param>
	/// <exception cref="ArgumentOutOfRangeException">A size or the depth is outside its range.</exception>
	/// <exception cref="ArgumentException"><paramref name="data"/> is empty.</exception>
	public IconImage(int width, int height, int bitsPerPixel, ReadOnlyMemory<byte> data)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(width, RasterImage.MaxSize);
		ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(height, RasterImage.MaxSize);
		ArgumentOutOfRangeException.ThrowIfNegative(bitsPerPixel);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(bitsPerPixel, 32);

		if (data.IsEmpty)
			throw new ArgumentException("The image data is empty.", nameof(data));

		Width = width;
		Height = height;
		BitsPerPixel = bitsPerPixel;
		Data = data;
	}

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

	/// <summary>Stores pixels as a PNG file.</summary>
	/// <param name="image">The pixels to store.</param>
	/// <returns>An image with 32 bits per pixel whose data is a PNG file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static IconImage FromPng(RasterImage image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return new IconImage(width: image.Width, height: image.Height, bitsPerPixel: 32, data: PngCodec.Encode(image));
	}

	/// <summary>Stores pixels as a 32-bit device-independent bitmap with an alpha channel and an AND mask.</summary>
	/// <param name="image">The pixels to store.</param>
	/// <returns>An image with 32 bits per pixel whose data is a bitmap.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Windows versions before Vista read only the bitmap form of an image in an ICO file, so the icon of a Windows
	/// executable keeps PNG for the largest size alone.
	/// </remarks>
	public static IconImage FromBitmap(RasterImage image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return new IconImage(width: image.Width, height: image.Height, bitsPerPixel: 32, data: DibWriter.Encode(image));
	}

	/// <summary>Reads the pixels of the image.</summary>
	/// <returns>The pixels as 8-bit red, green, blue and alpha, with the size of this image.</returns>
	/// <exception cref="InvalidDataException">
	/// The stored data is damaged, is a bitmap in a form this package does not read, or is a PNG of another size
	/// than the image states.
	/// </exception>
	public RasterImage Decode()
	{
		if (!IsPng)
			return DibDecoder.Decode(Data.Span, Width, Height);

		(int width, int height) = PngDecoder.ReadSize(Data.Span);

		return width == Width && height == Height
			? PngCodec.Decode(Data.Span, maxPixels: Width * Height)
			: throw new InvalidDataException($"The PNG data of the icon image is {width} by {height} pixels, not {Width} by {Height}.");
	}
}
