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
	private const int DepthOffset = 14;
	private const int CompressionOffset = 16;
	private const int AlphaMaskOffset = 52;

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

		// The bitmap reader takes the height of the color rows alone, so a bitmap with a mask is read from a copy whose header says so.
		byte[] colorBitmap = data.ToArray();

		if (hasMask)
			BinaryPrimitives.WriteInt32LittleEndian(colorBitmap.AsSpan(HeightOffset), topDown ? -expectedHeight : expectedHeight);

		RasterImage image = BmpCodec.DecodeDib(colorBitmap, new ImageDecodeOptions { MaxPixels = expectedWidth * expectedHeight }, out int colorEnd).GetImageOrThrow();

		// The stored bits decide, as they do for Windows: a bitmap that has an alpha channel with some alpha above zero keeps it, whatever the
		// mask says, and the mask serves every other bitmap.
		if (HasStoredAlpha(colorBitmap, colorEnd, expectedWidth, expectedHeight))
			return image;

		int maskStride = (width + 31) / 32 * 4;

		ReadOnlySpan<byte> maskRows =
			hasMask && colorBitmap.Length - colorEnd >= (long)maskStride * expectedHeight ? colorBitmap.AsSpan(colorEnd, maskStride * expectedHeight) : [];

		return ApplyMask(image, maskRows, maskStride, topDown);
	}

	/// <summary>
	/// Tells whether the bitmap has an alpha channel that holds some alpha above zero, which is read from the stored rows
	/// and not from the decoded pixels.
	/// </summary>
	/// <remarks>
	/// A 32-bit bitmap with no masks has the alpha mask of its fourth byte, one with bit field masks has the mask it states,
	/// and a 16-bit bitmap has an alpha channel only where its masks state one.
	/// </remarks>
	private static bool HasStoredAlpha(byte[] bitmap, int colorEnd, int width, int height)
	{
		int depth = BinaryPrimitives.ReadUInt16LittleEndian(bitmap.AsSpan(DepthOffset));

		if (depth is not (16 or 32))
			return false;

		uint compression = BinaryPrimitives.ReadUInt32LittleEndian(bitmap.AsSpan(CompressionOffset));
		uint headerLength = BinaryPrimitives.ReadUInt32LittleEndian(bitmap);

		uint alphaMask = 0;

		if (compression == 0)
			alphaMask = depth == 32 ? 0xFF000000 : 0;
		else if (headerLength >= 56 || (headerLength == 40 && compression == 6))
			alphaMask = BinaryPrimitives.ReadUInt32LittleEndian(bitmap.AsSpan(AlphaMaskOffset));

		if (depth == 16 || alphaMask == 0)
			return alphaMask != 0;

		int stride = width * 4;
		int rowsStart = colorEnd - (stride * height);

		for (int offset = rowsStart; offset < colorEnd; offset += 4)
		{
			if ((BinaryPrimitives.ReadUInt32LittleEndian(bitmap.AsSpan(offset)) & alphaMask) != 0)
				return true;
		}

		return false;
	}

	/// <summary>
	/// Sets the alpha of every pixel from the AND mask, whose set bits are the pixels the icon leaves out, and makes every
	/// pixel opaque where the bitmap holds no mask.
	/// </summary>
	private static RasterImage ApplyMask(RasterImage image, ReadOnlySpan<byte> maskRows, int maskStride, bool topDown)
	{
		byte[] pixels = image.Pixels.ToArray();

		for (int y = 0; y < image.Height; y++)
		{
			ReadOnlySpan<byte> row = maskRows.IsEmpty ? [] : maskRows.Slice((topDown ? y : image.Height - 1 - y) * maskStride, maskStride);

			for (int x = 0; x < image.Width; x++)
			{
				bool leftOut = !row.IsEmpty && (row[x >> 3] & (0x80 >> (x & 7))) != 0;

				pixels[(((y * image.Width) + x) * 4) + 3] = leftOut ? (byte)0 : (byte)255;
			}
		}

		return new RasterImage(image.Width, image.Height, pixels);
	}
}
