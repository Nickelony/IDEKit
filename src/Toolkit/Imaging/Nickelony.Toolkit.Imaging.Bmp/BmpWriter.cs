using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp;

/// <summary>Writes pixels as a BMP file or a bare device-independent bitmap.</summary>
/// <remarks>
/// An image with no transparent pixel is written as 24 bits per pixel under a 40-byte header, and any other as 32 bits
/// per pixel under a 108-byte header whose masks name the alpha channel, so a reader needs no guess about it. The rows
/// run bottom-up.
/// </remarks>
internal static class BmpWriter
{
	private const int FileHeaderLength = 14;
	private const int InfoHeaderLength = 40;
	private const int Version4HeaderLength = 108;

	// The color space type of a version 4 header that names sRGB, the four letters of its name read as a number.
	private const uint SrgbColorSpace = 0x73524742;

	/// <param name="image">The image to write.</param>
	/// <param name="withFileHeader">Whether the bitmap starts with the 14-byte header of a BMP file.</param>
	internal static byte[] Encode(RasterImage image, bool withFileHeader)
	{
		ReadOnlySpan<byte> pixels = image.Pixels.Span;

		bool opaque = PixelOperations.IsOpaque(pixels);

		int depth = opaque ? 24 : 32;
		int headerLength = opaque ? InfoHeaderLength : Version4HeaderLength;
		int stride = ((image.Width * depth) + 31) / 32 * 4;
		int fileHeaderLength = withFileHeader ? FileHeaderLength : 0;

		byte[] bytes = new byte[fileHeaderLength + headerLength + (stride * image.Height)];
		Span<byte> output = bytes;

		if (withFileHeader)
			WriteFileHeader(output, bytes.Length, FileHeaderLength + headerLength);

		WriteHeader(output[fileHeaderLength..], image, depth, headerLength, stride * image.Height);

		Span<byte> rows = output[(fileHeaderLength + headerLength)..];

		for (int y = 0; y < image.Height; y++)
		{
			Span<byte> target = rows.Slice((image.Height - 1 - y) * stride, stride);
			ReadOnlySpan<byte> source = pixels.Slice(y * image.Width * 4, image.Width * 4);

			if (opaque)
				PackBgr(source, target);
			else
				PixelOperations.SwapRedBlue(source, target);
		}

		return bytes;
	}

	private static void WriteFileHeader(Span<byte> output, int fileLength, int dataOffset)
	{
		output[0] = (byte)'B';
		output[1] = (byte)'M';

		BinaryPrimitives.WriteUInt32LittleEndian(output[2..], (uint)fileLength);
		BinaryPrimitives.WriteUInt32LittleEndian(output[10..], (uint)dataOffset);
	}

	private static void WriteHeader(Span<byte> output, RasterImage image, int depth, int headerLength, int dataLength)
	{
		BinaryPrimitives.WriteUInt32LittleEndian(output, (uint)headerLength);

		BinaryPrimitives.WriteInt32LittleEndian(output[4..], image.Width);
		BinaryPrimitives.WriteInt32LittleEndian(output[8..], image.Height);

		BinaryPrimitives.WriteUInt16LittleEndian(output[12..], 1);
		BinaryPrimitives.WriteUInt16LittleEndian(output[14..], (ushort)depth);

		BinaryPrimitives.WriteUInt32LittleEndian(output[20..], (uint)dataLength);

		if (headerLength == InfoHeaderLength)
			return;

		// BI_BITFIELDS with the masks of the BGRA byte order.
		BinaryPrimitives.WriteUInt32LittleEndian(output[16..], (uint)BmpCompressionKind.BitFields);

		BinaryPrimitives.WriteUInt32LittleEndian(output[40..], 0x00FF0000);
		BinaryPrimitives.WriteUInt32LittleEndian(output[44..], 0x0000FF00);
		BinaryPrimitives.WriteUInt32LittleEndian(output[48..], 0x000000FF);
		BinaryPrimitives.WriteUInt32LittleEndian(output[52..], 0xFF000000);

		BinaryPrimitives.WriteUInt32LittleEndian(output[56..], SrgbColorSpace);
	}

	private static void PackBgr(ReadOnlySpan<byte> rgba, Span<byte> destination)
	{
		for (int source = 0, target = 0; source < rgba.Length; source += 4, target += 3)
		{
			destination[target] = rgba[source + 2];
			destination[target + 1] = rgba[source + 1];
			destination[target + 2] = rgba[source];
		}
	}
}
