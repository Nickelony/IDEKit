using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Tga;

/// <summary>Decodes a TGA file to 8-bit RGBA pixels.</summary>
/// <remarks>
/// <para>
/// The image types 1, 2, 3, 9, 10 and 11 are read: color-mapped images with 8-bit indexes, true-color images at 15, 16, 24 and
/// 32 bits and grayscale images at 8 and 16 bits, each uncompressed or run-length coded, from any of the four origins.
/// A pixel is opaque unless the alpha bits of the descriptor say that the file has alpha, because writers leave the fourth byte
/// of an opaque 32-bit pixel as zero. A file that ends with the footer of the second version and points at an extension area
/// refines that by its attributes type: 3 is straight alpha and 4 is premultiplied alpha, which the decoder undoes, and 0, 1 and
/// 2 leave the descriptor in charge, as the specification says. A 32-bit file with no footer at all, which an old tool wrote, has
/// no such statement, so the decoder guesses: when every fourth byte is zero the image is opaque, and otherwise the fourth byte is
/// straight alpha. A descriptor that states alpha bits is trusted in every case.
/// </para>
/// <para>
/// The interleave bits of the descriptor, which the first version of the format defined and no program writes, are ignored.
/// </para>
/// <para>
/// A packet of a run-length coded image may run across the end of a row, as the first version of the format allows, and a
/// packet that reaches past the last pixel is cut at it.
/// </para>
/// <para>
/// Pixel data that ends early gives an incomplete image of the whole pixels it holds, including those of a cut raw packet,
/// and leaves the rest black.
/// </para>
/// </remarks>
internal static class TgaDecoder
{
	// The most pixels that one byte of run-length coded data can stand for: a run of 128 pixels takes a header byte and one pixel.
	private const int MaxRunPixelsPerByte = 64;

	// An image of this many pixels or fewer is read whatever its coded bytes, because its pixels are a harmless allocation.
	private const int HarmlessPixels = 1 << 20;

	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode.</param>
	/// <exception cref="InvalidDataException">The file is damaged.</exception>
	internal static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		if (!TgaCodec.CanDecode(data))
			return ImageDecodeResult.Declined(ImageDecodeOutcome.Unrecognized, "The data holds no header of a TGA file.");

		TgaHeader header = TgaHeader.Read(data);

		if (header.Width == 0 || header.Height == 0)
			throw new InvalidDataException("The TGA file states a size of no pixel.");

		if (header.Width > RasterImage.MaxSize || header.Height > RasterImage.MaxSize || (long)header.Width * header.Height > options.MaxPixels)
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.TooLarge,
				$"The TGA image is {header.Width} by {header.Height} pixels, and a decode reads at most {options.MaxPixels} pixels with sides of at most {RasterImage.MaxSize}.",
				header.Width,
				header.Height
			);
		}

		string? unsupported = FindUnsupported(header);

		if (unsupported is not null)
			return ImageDecodeResult.Declined(ImageDecodeOutcome.Unsupported, unsupported, header.Width, header.Height);

		AttributesKind attributes = ReadAttributesKind(data);

		// A descriptor that states alpha bits is trusted, and only a 32-bit true-color pixel has a fourth byte to guess from.
		bool hasFourthByte = header.PixelDepth == 32 && !header.IsColorMapped && !header.IsGray;

		if (attributes is AttributesKind.Guess && (header.AlphaBits != 0 || !hasFourthByte))
			attributes = AttributesKind.FromDescriptor;

		// An attributes type that states alpha, or leaves it to a guess, makes the decoder read the alpha even when the descriptor says
		// that there is none.
		if (attributes is not AttributesKind.FromDescriptor && header.AlphaBits == 0)
			header = header with { Descriptor = header.Descriptor | 8 };

		long position = TgaHeader.Length + header.IdLength;
		byte[] colors = [];

		if (header.ColorMapType == 1)
		{
			int entryBytes = (header.ColorMapEntryBits + 7) / 8;
			long mapEnd = position + ((long)header.ColorMapLength * entryBytes);

			if (mapEnd > data.Length)
				throw new InvalidDataException("The color map of the TGA file is truncated.");

			colors = header.IsColorMapped ? ReadColorMap(header, data.Slice((int)position, (int)(mapEnd - position))) : [];
			position = mapEnd;
		}

		if (position > data.Length)
			throw new InvalidDataException("The identification field of the TGA file is truncated.");

		ReadOnlySpan<byte> coded = data[(int)position..];
		int pixelCount = header.Width * header.Height;

		if (header.IsRunLength && pixelCount > HarmlessPixels && pixelCount > (long)coded.Length * MaxRunPixelsPerByte)
			throw new InvalidDataException("The TGA file holds less data than its size needs.");

		byte[] stored;
		int decoded;
		string? cut = null;

		if (header.IsRunLength)
		{
			stored = new byte[pixelCount * 4];
			decoded = DecodeRunLength(header, coded, colors, stored, out cut);
		}
		else
		{
			decoded = pixelCount;

			if ((long)pixelCount * header.BytesPerPixel > coded.Length)
			{
				cut = "The pixels of the TGA file are truncated.";
				decoded = coded.Length / header.BytesPerPixel;

				// The pixels are allocated whatever data follows, so a cut raw image takes the bound of a run-length one.
				if (pixelCount > HarmlessPixels && pixelCount > (long)coded.Length * MaxRunPixelsPerByte)
					throw new InvalidDataException(cut);
			}

			stored = new byte[pixelCount * 4];
			ConvertPixels(header, coded, decoded, colors, stored);
		}

		// A missing pixel stays transparent black where the pixels carry alpha. A guessed alpha counts as alpha here, and
		// ApplyAttributes makes every pixel opaque when no decoded pixel has any.
		if (header.AlphaBits == 0)
			MakeOpaque(stored.AsSpan(decoded * 4));

		ApplyAttributes(attributes, stored);

		var image = new RasterImage(header.Width, header.Height, Orient(header, stored));

		return cut is null ? ImageDecodeResult.FromImage(image) : ImageDecodeResult.FromIncompleteImage(image, cut);
	}

	/// <summary>How the alpha of the pixels is to be read.</summary>
	private enum AttributesKind
	{
		/// <summary>The descriptor decides: a file of the second version says what it holds, and an extension area of type 0, 1 or 2 adds nothing.</summary>
		FromDescriptor,

		/// <summary>A file with no footer says nothing about alpha, so the fourth byte is read only if some pixel has any.</summary>
		Guess,

		/// <summary>Straight alpha.</summary>
		Straight,

		/// <summary>Premultiplied alpha.</summary>
		Premultiplied,
	}

	/// <summary>
	/// Reads the attributes type of the extension area, which the footer of the second version points at, when the data is a whole
	/// file that ends with the footer and the area has the length that the format gives it. A file with no footer is a guess, and a
	/// footer with no usable extension area leaves the descriptor in charge.
	/// </summary>
	private static AttributesKind ReadAttributesKind(ReadOnlySpan<byte> data)
	{
		const int FooterLength = 26;
		const int ExtensionLength = 495;
		const int AttributesTypeOffset = 494;

		if (data.Length < TgaHeader.Length + FooterLength || !data[^TgaWriter.FooterSignature.Length..].SequenceEqual(TgaWriter.FooterSignature))
			return AttributesKind.Guess;

		uint offset = BinaryPrimitives.ReadUInt32LittleEndian(data[^FooterLength..]);

		if (offset < TgaHeader.Length || offset > (long)data.Length - FooterLength - ExtensionLength)
			return AttributesKind.FromDescriptor;

		if (BinaryPrimitives.ReadUInt16LittleEndian(data[(int)offset..]) != ExtensionLength)
			return AttributesKind.FromDescriptor;

		return data[(int)offset + AttributesTypeOffset] switch
		{
			3 => AttributesKind.Straight,
			4 => AttributesKind.Premultiplied,
			_ => AttributesKind.FromDescriptor,
		};
	}

	/// <summary>Settles the alpha of the decoded pixels: a guess drops an alpha that is zero everywhere, and premultiplied colors are divided by alpha.</summary>
	private static void ApplyAttributes(AttributesKind attributes, byte[] stored)
	{
		switch (attributes)
		{
			case AttributesKind.Guess:
				if (!HasAlpha(stored))
					MakeOpaque(stored);

				break;

			case AttributesKind.Premultiplied:
				for (int i = 0; i < stored.Length; i += 4)
				{
					int alpha = stored[i + 3];

					for (int channel = 0; channel < 3; channel++)
						stored[i + channel] = alpha == 0 ? (byte)0 : (byte)Math.Min(255, ((stored[i + channel] * 255) + (alpha / 2)) / alpha);
				}

				break;
		}
	}

	private static bool HasAlpha(ReadOnlySpan<byte> rgba)
	{
		for (int i = 3; i < rgba.Length; i += 4)
		{
			if (rgba[i] != 0)
				return true;
		}

		return false;
	}

	/// <summary>Names what the decoder does not read in a header that is otherwise legal, or gives <see langword="null"/>.</summary>
	private static string? FindUnsupported(TgaHeader header)
	{
		if (header.ImageType is not (1 or 2 or 3 or 9 or 10 or 11))
			return $"A TGA file of the image type {header.ImageType} is not read; the types read are 1, 2, 3, 9, 10 and 11.";

		if (header.IsColorMapped)
		{
			if (header.PixelDepth != 8)
				return $"A color-mapped TGA image with {header.PixelDepth}-bit indexes is not read.";

			if (header.ColorMapEntryBits is not (15 or 16 or 24 or 32))
				return $"A TGA color map with {header.ColorMapEntryBits} bits to an entry is not read.";

			return null;
		}

		if (header.IsGray)
			return header.PixelDepth is 8 or 16 ? null : $"A grayscale TGA image with {header.PixelDepth} bits to a pixel is not read.";

		return header.PixelDepth is 15 or 16 or 24 or 32 ? null : $"A true-color TGA image with {header.PixelDepth} bits to a pixel is not read.";
	}

	/// <summary>Turns the entries of the color map into RGBA colors, in the order of the file.</summary>
	private static byte[] ReadColorMap(TgaHeader header, ReadOnlySpan<byte> map)
	{
		var entryHeader = header with { PixelDepth = header.ColorMapEntryBits, ImageType = 2 };

		byte[] colors = new byte[header.ColorMapLength * 4];

		ConvertPixels(entryHeader, map, header.ColorMapLength, [], colors);

		return colors;
	}

	/// <summary>Converts <paramref name="count"/> stored pixels to RGBA, and checks every palette index.</summary>
	private static void ConvertPixels(TgaHeader header, ReadOnlySpan<byte> source, int count, byte[] colors, Span<byte> target)
	{
		bool opaque = header.AlphaBits == 0;

		if (header.IsColorMapped)
		{
			for (int i = 0; i < count; i++)
			{
				int entry = source[i] - header.ColorMapFirst;

				if (entry < 0 || entry >= colors.Length / 4)
					throw new InvalidDataException($"A pixel of the TGA file names the color {source[i]}, which the color map lacks.");

				colors.AsSpan(entry * 4, 4).CopyTo(target.Slice(i * 4, 4));
			}

			return;
		}

		if (header.IsGray)
		{
			for (int i = 0; i < count; i++)
			{
				byte gray = source[i * header.BytesPerPixel];

				target[i * 4] = gray;
				target[(i * 4) + 1] = gray;
				target[(i * 4) + 2] = gray;
				target[(i * 4) + 3] = header.PixelDepth == 16 && !opaque ? source[(i * 2) + 1] : (byte)255;
			}

			return;
		}

		switch (header.PixelDepth)
		{
			case 24:
				PixelOperations.ExpandBgr(source[..(count * 3)], target[..(count * 4)]);
				break;

			case 32:
				PixelOperations.SwapRedBlue(source[..(count * 4)], target[..(count * 4)]);

				if (opaque)
					MakeOpaque(target[..(count * 4)]);

				break;

			default:
				for (int i = 0; i < count; i++)
				{
					int value = source[i * 2] | (source[(i * 2) + 1] << 8);

					target[i * 4] = Expand5((value >> 10) & 0x1F);
					target[(i * 4) + 1] = Expand5((value >> 5) & 0x1F);
					target[(i * 4) + 2] = Expand5(value & 0x1F);
					target[(i * 4) + 3] = opaque || (value & 0x8000) != 0 ? (byte)255 : (byte)0;
				}

				break;
		}
	}

	private static byte Expand5(int value) => (byte)((value << 3) | (value >> 2));

	private static void MakeOpaque(Span<byte> rgba)
	{
		for (int i = 3; i < rgba.Length; i += 4)
			rgba[i] = 255;
	}

	/// <summary>
	/// Decodes the packets of a run-length coded image into RGBA pixels in the order of the file, and gives the pixels that it
	/// decoded. Packets that end early leave the rest, and <paramref name="cut"/> receives where they end.
	/// </summary>
	private static int DecodeRunLength(TgaHeader header, ReadOnlySpan<byte> coded, byte[] colors, byte[] target, out string? cut)
	{
		int bytesPerPixel = header.BytesPerPixel;
		int pixelCount = target.Length / 4;

		int position = 0;
		int written = 0;

		cut = null;

		while (written < pixelCount)
		{
			if (position >= coded.Length)
			{
				cut = "The packets of the TGA file end before its last pixel.";
				return written;
			}

			int packet = coded[position++];
			int count = Math.Min((packet & 0x7F) + 1, pixelCount - written);

			if ((packet & 0x80) != 0)
			{
				if (coded.Length - position < bytesPerPixel)
				{
					cut = "A run of the TGA file is truncated.";
					return written;
				}

				Span<byte> first = target.AsSpan(written * 4, 4);

				ConvertPixels(header, coded.Slice(position, bytesPerPixel), 1, colors, first);

				for (int i = 1; i < count; i++)
					first.CopyTo(target.AsSpan((written + i) * 4, 4));

				position += bytesPerPixel;
			}
			else
			{
				if ((long)coded.Length - position < (long)count * bytesPerPixel)
				{
					cut = "A raw packet of the TGA file is truncated.";

					// The whole pixels that the cut packet holds are kept.
					count = (coded.Length - position) / bytesPerPixel;
					ConvertPixels(header, coded[position..], count, colors, target.AsSpan(written * 4, count * 4));

					return written + count;
				}

				ConvertPixels(header, coded.Slice(position, count * bytesPerPixel), count, colors, target.AsSpan(written * 4, count * 4));

				position += count * bytesPerPixel;
			}

			written += count;
		}

		return written;
	}

	/// <summary>Puts the pixels in the order of the image, which runs row by row from the top and from the left.</summary>
	private static byte[] Orient(TgaHeader header, byte[] stored)
	{
		if (header.StartsAtTop && !header.StartsAtRight)
			return stored;

		byte[] pixels = new byte[stored.Length];
		int width = header.Width;

		for (int row = 0; row < header.Height; row++)
		{
			int y = header.StartsAtTop ? row : header.Height - 1 - row;

			if (!header.StartsAtRight)
			{
				stored.AsSpan(row * width * 4, width * 4).CopyTo(pixels.AsSpan(y * width * 4, width * 4));
				continue;
			}

			for (int column = 0; column < width; column++)
				stored.AsSpan(((row * width) + column) * 4, 4).CopyTo(pixels.AsSpan(((y * width) + (width - 1 - column)) * 4, 4));
		}

		return pixels;
	}
}
