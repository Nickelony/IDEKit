using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp;

/// <summary>Decodes a BMP file or a bare device-independent bitmap to 8-bit RGBA pixels.</summary>
/// <remarks>
/// <para>
/// The headers of 12, 40, 52, 56, 108 and 124 bytes are read, at the depths 1, 4, 8, 16, 24 and 32, bottom-up or
/// top-down, with the bit field masks and the run-length coding RLE4 and RLE8. Transparency comes from the alpha
/// channel that an alpha mask states. A 32-bit bitmap with no masks has a fourth byte that some writers fill with alpha
/// and the rest leave zero, so it counts as alpha where some byte is above zero, and the bitmap is opaque otherwise. A
/// pixel that RLE coding never writes is transparent.
/// </para>
/// <para>
/// Rows that end early give an incomplete image of the whole pixels they hold, with the rest black, and coded rows that end
/// inside a command keep the pixels written before it.
/// </para>
/// <para>
/// The color management fields of the later headers are ignored, so the values are taken as sRGB.
/// </para>
/// </remarks>
internal static class BmpDecoder
{
	private const int FileHeaderLength = 14;

	// The most pixels that one byte of run-length coded data can stand for with a run: two bytes make a run of at most 255 pixels.
	private const int MaxRlePixelsPerByte = 128;

	// An image of this many pixels or fewer is read whatever its coded bytes, because its pixels are a harmless allocation.
	private const int HarmlessRlePixels = 1 << 20;

	/// <param name="file">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode; a larger image is refused before any pixel is allocated.</param>
	/// <exception cref="InvalidDataException">The file is damaged.</exception>
	internal static ImageDecodeResult DecodeFile(ReadOnlySpan<byte> file, ImageDecodeOptions options)
	{
		if (!BmpCodec.CanDecode(file))
			return ImageDecodeResult.Declined(ImageDecodeOutcome.Unrecognized, "The data does not start with the header of a BMP file.");

		uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(file[10..]);

		if (dataOffset < FileHeaderLength + 4 || dataOffset > file.Length)
			throw new InvalidDataException("The pixel data of the BMP file starts outside the file.");

		return Decode(file[FileHeaderLength..], options, (int)dataOffset - FileHeaderLength, out _);
	}

	/// <param name="dib">The bitmap, starting at its header. The pixel data follows the header, any masks and the palette.</param>
	/// <param name="options">The bounds of the decode; a larger image is refused before any pixel is allocated.</param>
	/// <param name="bytesConsumed">
	/// Receives the offset at which the bitmap ends, or 0 when the decode gave no image.
	/// </param>
	/// <exception cref="InvalidDataException">The bitmap is damaged.</exception>
	internal static ImageDecodeResult DecodeDib(ReadOnlySpan<byte> dib, ImageDecodeOptions options, out int bytesConsumed) =>
		Decode(dib, options, declaredDataStart: null, out bytesConsumed);

	private static ImageDecodeResult Decode(ReadOnlySpan<byte> dib, ImageDecodeOptions options, int? declaredDataStart, out int bytesConsumed)
	{
		bytesConsumed = 0;

		BmpHeader header = BmpHeader.Read(dib);

		if (header.Compression == BmpCompressionKind.Unsupported)
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.Unsupported,
				"The bitmap uses a compression that this decoder does not read, such as JPEG or PNG.",
				header.Width,
				header.Height
			);
		}

		if (header.Width > RasterImage.MaxSize || header.Height > RasterImage.MaxSize || (long)header.Width * header.Height > options.MaxPixels)
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.TooLarge,
				$"The bitmap is {header.Width} by {header.Height} pixels, and a decode reads at most {options.MaxPixels} pixels with sides of at most {RasterImage.MaxSize}.",
				header.Width,
				header.Height
			);
		}

		int dataStart;
		long entries = header.IsIndexed ? header.StoredPaletteEntries : 0;

		if (declaredDataStart is { } declared)
		{
			if (declared < header.PaletteStart)
				throw new InvalidDataException("The pixel data of the bitmap starts inside its header.");

			dataStart = declared;

			// A palette that the start of the data cuts short keeps the entries that fit.
			entries = Math.Min(entries, (dataStart - header.PaletteStart) / header.EntryLength);
		}
		else
		{
			// The color table of a bitmap with more than 8 bits per pixel only optimizes a system palette, so its stored
			// size is ignored and the pixels follow the header.
			long paletteEnd = header.PaletteStart + (entries * header.EntryLength);

			if (paletteEnd > dib.Length)
				throw new InvalidDataException("The palette of the bitmap is truncated.");

			dataStart = (int)paletteEnd;
		}

		if (header.IsIndexed && entries == 0)
			throw new InvalidDataException("The palette of the bitmap holds no color.");

		byte[] palette = header.IsIndexed ? ReadPalette(dib.Slice(header.PaletteStart, (int)entries * header.EntryLength), header.EntryLength) : [];

		string? cut;

		byte[] pixels =
			header.Compression is BmpCompressionKind.Rle8 or BmpCompressionKind.Rle4
				? BmpRleDecoder.Decode(dib, header, palette, dataStart, out bytesConsumed, out cut)
				: DecodeRows(dib, header, palette, dataStart, out bytesConsumed, out cut);

		var image = new RasterImage(header.Width, header.Height, pixels);

		return cut is null ? ImageDecodeResult.FromImage(image) : ImageDecodeResult.FromIncompleteImage(image, cut);
	}

	/// <summary>Turns the palette entries into RGBA colors, which is the form that the pixel conversions take.</summary>
	private static byte[] ReadPalette(ReadOnlySpan<byte> entries, int entryLength)
	{
		byte[] palette = new byte[entries.Length / entryLength * 4];

		for (int source = 0, target = 0; source < entries.Length; source += entryLength, target += 4)
		{
			palette[target] = entries[source + 2];
			palette[target + 1] = entries[source + 1];
			palette[target + 2] = entries[source];
			palette[target + 3] = 255;
		}

		return palette;
	}

	/// <summary>
	/// Decodes the uncompressed rows. Rows that end early give the whole pixels that the data holds, the rest stay black, and
	/// <paramref name="cut"/> receives where they end.
	/// </summary>
	private static byte[] DecodeRows(ReadOnlySpan<byte> dib, BmpHeader header, byte[] palette, int dataStart, out int bytesConsumed, out string? cut)
	{
		long stride = (((long)header.Width * header.Depth) + 31) / 32 * 4;
		long available = dib.Length - dataStart;

		int pixelCount = header.Width * header.Height;
		int decoded = pixelCount;

		cut = null;

		if (stride * header.Height > available)
		{
			cut = "The pixel rows of the bitmap are truncated.";

			// The pixels are allocated whatever data follows, so cut rows take the bound of the run-length forms.
			if (pixelCount > (available * MaxRlePixelsPerByte) + HarmlessRlePixels)
				throw new InvalidDataException(cut);
		}

		byte[] pixels = new byte[pixelCount * 4];

		if (cut is not null)
		{
			// The rows past the data hold no padding to skip, so the pixels that the data holds are counted by their bits.
			int wholeRows = (int)(available / stride);
			decoded = (wholeRows * header.Width) + (int)Math.Min(header.Width, (available - (wholeRows * stride)) * 8 / header.Depth);

			// A decoded pixel sets all four bytes, so this leaves only the missing pixels opaque black.
			if (!header.HasAlpha)
				MakeOpaque(pixels);
		}

		bytesConsumed = dataStart + (int)Math.Min(stride * header.Height, available);

		byte[] indices = header.IsIndexed ? new byte[header.Width] : [];

		bool anyAlpha = false;

		for (int i = 0; i * header.Width < decoded; i++)
		{
			int width = Math.Min(header.Width, decoded - (i * header.Width));

			ReadOnlySpan<byte> row = dib.Slice(dataStart + (int)(i * stride), (int)Math.Min(stride, available - (i * stride)));
			Span<byte> target = pixels.AsSpan((header.TopDown ? i : header.Height - 1 - i) * header.Width * 4, width * 4);

			switch (header.Depth)
			{
				case 24:
					PixelOperations.ExpandBgr(row[..(width * 3)], target);
					break;

				case 16 or 32:
					anyAlpha |= ReadMaskedRow(row, header, width, target);
					break;

				default:
					Unpack(row, header.Depth, indices.AsSpan(0, width));
					PixelOperations.ExpandPalette(indices.AsSpan(0, width), palette, target);

					break;
			}
		}

		if (header.AlphaIsGuessed && !anyAlpha)
			MakeOpaque(pixels);

		return pixels;
	}

	/// <summary>Reads the first <paramref name="width"/> pixels of a row of 16-bit or 32-bit pixels, and tells whether some pixel has an alpha above zero.</summary>
	private static bool ReadMaskedRow(ReadOnlySpan<byte> row, BmpHeader header, int width, Span<byte> target)
	{
		uint[] masks = header.Masks;
		bool anyAlpha = false;

		if (header.Depth == 32 && masks[0] == 0x00FF0000 && masks[1] == 0x0000FF00 && masks[2] == 0x000000FF && masks[3] is 0xFF000000 or 0)
		{
			PixelOperations.SwapRedBlue(row[..(width * 4)], target);

			for (int x = 0; x < target.Length; x += 4)
			{
				anyAlpha |= target[x + 3] != 0;

				if (!header.HasAlpha)
					target[x + 3] = 255;
			}

			return anyAlpha;
		}

		for (int x = 0; x < width; x++)
		{
			uint value = header.Depth == 16 ? BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]) : BinaryPrimitives.ReadUInt32LittleEndian(row[(x * 4)..]);
			Span<byte> pixel = target.Slice(x * 4, 4);

			pixel[0] = BmpHeader.Channel(value, masks[0]);
			pixel[1] = BmpHeader.Channel(value, masks[1]);
			pixel[2] = BmpHeader.Channel(value, masks[2]);

			if (masks[3] != 0)
			{
				pixel[3] = BmpHeader.Channel(value, masks[3]);
				anyAlpha |= pixel[3] != 0;
			}
			else
			{
				pixel[3] = 255;
			}
		}

		return anyAlpha;
	}

	/// <summary>Unpacks the palette indices of a 1-bit, 4-bit or 8-bit row, one byte for each.</summary>
	private static void Unpack(ReadOnlySpan<byte> row, int depth, Span<byte> indices)
	{
		if (depth == 8)
		{
			row[..indices.Length].CopyTo(indices);
			return;
		}

		int mask = (1 << depth) - 1;

		for (int x = 0; x < indices.Length; x++)
		{
			int bit = x * depth;
			indices[x] = (byte)((row[bit >> 3] >> (8 - depth - (bit & 7))) & mask);
		}
	}

	private static void MakeOpaque(Span<byte> pixels)
	{
		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = 255;
	}

	/// <summary>Refuses an RLE image whose size needs more data than the coded bytes could honestly hold.</summary>
	internal static void ValidateEnoughRleData(BmpHeader header, long codedLength)
	{
		if ((long)header.Width * header.Height > (codedLength * MaxRlePixelsPerByte) + HarmlessRlePixels)
			throw new InvalidDataException(
				$"The run-length coded bitmap is {header.Width} by {header.Height} pixels, which its {codedLength} coded bytes cannot honestly fill: above {HarmlessRlePixels} pixels, each coded byte stands for at most {MaxRlePixelsPerByte}."
			);
	}
}
