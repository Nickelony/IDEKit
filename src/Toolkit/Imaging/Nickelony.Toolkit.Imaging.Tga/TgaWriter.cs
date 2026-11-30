using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Tga;

/// <summary>Writes pixels as a TGA file with the version 2 footer.</summary>
/// <remarks>
/// An image with no transparent pixel is written at 24 bits and any other at 32 bits with eight alpha bits. The rows start at
/// the top and the left, so a reader needs no flip, and the footer lets a detector tell the file by its end.
/// </remarks>
internal static class TgaWriter
{
	internal static ReadOnlySpan<byte> FooterSignature => "TRUEVISION-XFILE.\0"u8;

	internal static byte[] Encode(RasterImage image, TgaEncodeOptions options)
	{
		ReadOnlySpan<byte> pixels = image.Pixels.Span;

		bool opaque = PixelOperations.IsOpaque(pixels);

		int bytesPerPixel = opaque ? 3 : 4;
		int rowLength = image.Width * bytesPerPixel;

		using var output = new MemoryStream(TgaHeader.Length + (rowLength * image.Height) + 26);

		WriteHeader(output, image, opaque, options.UseRunLengthCoding);

		byte[] row = new byte[rowLength];

		for (int y = 0; y < image.Height; y++)
		{
			ReadOnlySpan<byte> source = pixels.Slice(y * image.Width * 4, image.Width * 4);

			if (opaque)
				PackBgr(source, row);
			else
				PixelOperations.SwapRedBlue(source, row);

			if (options.UseRunLengthCoding)
				WritePackets(output, row, bytesPerPixel);
			else
				output.Write(row);
		}

		// The footer: the offsets of the extension area and the developer directory, which this file has none of, and the signature.
		output.Write(new byte[8]);
		output.Write(FooterSignature);

		return output.ToArray();
	}

	private static void WriteHeader(MemoryStream output, RasterImage image, bool opaque, bool runLength)
	{
		Span<byte> header = stackalloc byte[TgaHeader.Length];

		header[2] = (byte)(runLength ? 10 : 2);

		BinaryPrimitives.WriteUInt16LittleEndian(header[12..], (ushort)image.Width);
		BinaryPrimitives.WriteUInt16LittleEndian(header[14..], (ushort)image.Height);

		header[16] = (byte)(opaque ? 24 : 32);
		header[17] = (byte)(opaque ? 0x20 : 0x28);

		output.Write(header);
	}

	/// <summary>Writes one row as packets: a run for two or more equal pixels in a row and a raw packet for the others, each of at most 128 pixels.</summary>
	private static void WritePackets(MemoryStream output, byte[] row, int bytesPerPixel)
	{
		int count = row.Length / bytesPerPixel;
		int index = 0;

		while (index < count)
		{
			int run = RunLength(row, index, count, bytesPerPixel);

			if (run >= 2)
			{
				output.WriteByte((byte)(0x80 | (run - 1)));
				output.Write(row, index * bytesPerPixel, bytesPerPixel);

				index += run;
				continue;
			}

			int raw = 1;

			while (index + raw < count && raw < 128 && RunLength(row, index + raw, count, bytesPerPixel) < 2)
				raw++;

			output.WriteByte((byte)(raw - 1));
			output.Write(row, index * bytesPerPixel, raw * bytesPerPixel);

			index += raw;
		}
	}

	/// <summary>Counts the pixels from an index that equal the pixel at it, up to 128.</summary>
	private static int RunLength(byte[] row, int index, int count, int bytesPerPixel)
	{
		int run = 1;

		while (index + run < count && run < 128 && row.AsSpan((index + run) * bytesPerPixel, bytesPerPixel).SequenceEqual(row.AsSpan(index * bytesPerPixel, bytesPerPixel)))
			run++;

		return run;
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
