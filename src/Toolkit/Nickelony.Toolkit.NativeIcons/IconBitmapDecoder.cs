using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Decodes the device-independent bitmap that an ICO file or a group icon resource stores for one image.
/// </summary>
/// <remarks>
/// The bitmap holds the color rows of an ordinary bitmap, followed by the one-bit AND mask, under one height that
/// counts both. The color rows decode through <see cref="BmpCodec"/>, and the mask supplies the transparency
/// of a bitmap that has no alpha channel of its own.
/// </remarks>
internal static class IconBitmapDecoder
{
	private const int HeaderLength = 40;
	private const int WidthOffset = 4;
	private const int HeightOffset = 8;
	private const int CompressionOffset = 16;

	/// <param name="data">The bitmap, starting at its header.</param>
	/// <param name="expectedWidth">The width the directory of the icon states.</param>
	/// <param name="expectedHeight">The height the directory of the icon states.</param>
	/// <exception cref="InvalidDataException">
	/// The bitmap is truncated, in a form that <see cref="BmpCodec"/> does not read, or states another size than the directory.
	/// </exception>
	internal static RasterImage Decode(ReadOnlySpan<byte> data, int expectedWidth, int expectedHeight)
	{
		if (data.Length < HeaderLength)
			throw new InvalidDataException("The bitmap of the icon image is shorter than its header.");

		int width = BinaryPrimitives.ReadInt32LittleEndian(data[WidthOffset..]);
		int storedHeight = BinaryPrimitives.ReadInt32LittleEndian(data[HeightOffset..]);

		bool topDown = storedHeight < 0;
		long rows = Math.Abs((long)storedHeight);

		// The pixel rows of an icon image are never run-length coded, so a coded bitmap is a damaged one.
		if (BinaryPrimitives.ReadUInt32LittleEndian(data[CompressionOffset..]) is not (0 or 3 or 6))
			throw new InvalidDataException("The bitmap of the icon image is compressed, which an icon image never is.");

		if (width != expectedWidth)
			throw new InvalidDataException("The bitmap of the icon image is not as wide as its directory entry says.");

		bool hasMask = rows == (long)expectedHeight * 2;

		if (!hasMask && rows != expectedHeight)
			throw new InvalidDataException("The bitmap of the icon image is not as high as its directory entry says.");

		if (!hasMask)
			return BmpCodec.DecodeDib(data, new ImageDecodeOptions { MaxPixels = expectedWidth * expectedHeight }, out _).GetImageOrThrow();

		// The bitmap reader takes the height of the color rows alone, so it reads a copy whose header says so.
		byte[] colorBitmap = data.ToArray();

		BinaryPrimitives.WriteInt32LittleEndian(colorBitmap.AsSpan(HeightOffset), topDown ? -expectedHeight : expectedHeight);

		RasterImage image = BmpCodec.DecodeDib(colorBitmap, new ImageDecodeOptions { MaxPixels = expectedWidth * expectedHeight }, out int colorEnd).GetImageOrThrow();

		// A bitmap with an alpha channel of its own keeps it, and the mask serves only the bitmaps that have none.
		if (!PixelOperations.IsOpaque(image.Pixels.Span))
			return image;

		int maskStride = (width + 31) / 32 * 4;

		ReadOnlySpan<byte> maskRows =
			data.Length - colorEnd >= (long)maskStride * expectedHeight ? data.Slice(colorEnd, maskStride * expectedHeight) : [];

		return maskRows.IsEmpty ? image : ApplyMask(image, maskRows, maskStride, topDown);
	}

	/// <summary>Makes transparent the pixels that the AND mask marks, whose set bits are the pixels the icon leaves out.</summary>
	private static RasterImage ApplyMask(RasterImage image, ReadOnlySpan<byte> maskRows, int maskStride, bool topDown)
	{
		byte[] pixels = image.Pixels.ToArray();

		for (int y = 0; y < image.Height; y++)
		{
			ReadOnlySpan<byte> row = maskRows.Slice((topDown ? y : image.Height - 1 - y) * maskStride, maskStride);

			for (int x = 0; x < image.Width; x++)
			{
				if ((row[x >> 3] & (0x80 >> (x & 7))) != 0)
					pixels[(((y * image.Width) + x) * 4) + 3] = 0;
			}
		}

		return new RasterImage(image.Width, image.Height, pixels);
	}
}
