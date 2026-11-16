using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Builds an <see cref="IconImage"/> from the directory fields of an ICO file or of a group icon resource.
/// </summary>
internal static class IconImageFactory
{
	private const int PngHeaderLength = 26;
	private const int BitmapHeaderLength = 16;
	private const int MaxEdge = 256;

	/// <summary>Creates the image, taking the size and depth from the data where it carries them.</summary>
	/// <param name="widthByte">The width byte of the directory entry, where 0 means 256.</param>
	/// <param name="heightByte">The height byte of the directory entry, where 0 means 256.</param>
	/// <param name="bitCount">The depth of the directory entry, or 0.</param>
	/// <param name="data">The stored image bytes.</param>
	/// <exception cref="InvalidDataException">
	/// The data is empty, or a PNG image is wider or higher than <see cref="IconFileCodec.MaxImageSize"/>.
	/// </exception>
	internal static IconImage Create(int widthByte, int heightByte, int bitCount, byte[] data)
	{
		if (data.Length == 0)
			throw new InvalidDataException("An image of the icon holds no data.");

		int width = widthByte == 0 ? IconFileCodec.MaxImageSize : widthByte;
		int height = heightByte == 0 ? IconFileCodec.MaxImageSize : heightByte;
		int bitsPerPixel = Math.Min(bitCount, 32);

		var image = new IconImage(width, height, bitsPerPixel, data);

		if (image.IsPng && data.Length >= PngHeaderLength)
		{
			int pngWidth = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16));
			int pngHeight = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20));

			if (pngWidth is < 1 or > MaxEdge || pngHeight is < 1 or > MaxEdge)
				throw new InvalidDataException("A PNG image of the icon is larger than 256 pixels.");

			return new IconImage(width: pngWidth, height: pngHeight, bitsPerPixel: bitsPerPixel != 0 ? bitsPerPixel : DescribePngDepth(data), data);
		}

		if (bitsPerPixel == 0 && data.Length >= BitmapHeaderLength)
			bitsPerPixel = Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(14)), (ushort)32);

		return bitsPerPixel == image.BitsPerPixel ? image : new IconImage(width, height, bitsPerPixel, data);
	}

	private static int DescribePngDepth(byte[] data)
	{
		int channels = data[25] switch
		{
			0 => 1,
			2 => 3,
			3 => 1,
			4 => 2,
			6 => 4,
			_ => 4,
		};

		return Math.Min(data[24] * channels, 32);
	}
}
