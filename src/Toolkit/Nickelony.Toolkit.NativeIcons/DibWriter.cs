using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Writes pixels as the 32-bit device-independent bitmap that an ICO file stores for one image.</summary>
/// <remarks>
/// The bitmap holds a <c>BITMAPINFOHEADER</c> whose height counts the color rows and the mask rows together,
/// the bottom-up BGRA color rows with straight alpha, and the one-bit AND mask whose set bits mark
/// the transparent pixels.
/// </remarks>
internal static class DibWriter
{
	private const int HeaderLength = 40;

	internal static byte[] Encode(RasterImage image)
	{
		ReadOnlySpan<byte> pixels = image.Pixels.Span;

		int width = image.Width;
		int height = image.Height;
		int maskStride = (width + 31) / 32 * 4;

		byte[] bitmap = new byte[HeaderLength + (width * height * 4) + (maskStride * height)];
		Span<byte> bytes = bitmap;

		BinaryPrimitives.WriteUInt32LittleEndian(bytes, HeaderLength);

		BinaryPrimitives.WriteInt32LittleEndian(bytes[4..], width);
		BinaryPrimitives.WriteInt32LittleEndian(bytes[8..], height * 2);

		BinaryPrimitives.WriteUInt16LittleEndian(bytes[12..], 1);
		BinaryPrimitives.WriteUInt16LittleEndian(bytes[14..], 32);

		BinaryPrimitives.WriteUInt32LittleEndian(bytes[20..], (uint)((width * height * 4) + (maskStride * height)));

		int colorStart = HeaderLength;
		int maskStart = colorStart + (width * height * 4);

		for (int y = 0; y < height; y++)
		{
			int target = height - 1 - y;

			for (int x = 0; x < width; x++)
			{
				int source = ((y * width) + x) * 4;
				int at = colorStart + (((target * width) + x) * 4);

				bytes[at] = pixels[source + 2];
				bytes[at + 1] = pixels[source + 1];
				bytes[at + 2] = pixels[source];
				bytes[at + 3] = pixels[source + 3];

				if (pixels[source + 3] == 0)
					bytes[maskStart + (target * maskStride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
			}
		}

		return bitmap;
	}
}
