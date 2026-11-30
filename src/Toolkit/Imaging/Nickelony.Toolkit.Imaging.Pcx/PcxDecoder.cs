using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Pcx;

/// <summary>Decodes a PCX file to 8-bit RGBA pixels.</summary>
/// <remarks>
/// <para>
/// The two forms that images use are read: 8 bits to a pixel with the palette of 256 colors in the last 769 bytes of the
/// file, and 24 bits in three planes, each run-length coded. The forms with 1, 2 and 4 bits to a pixel and the form with
/// four planes end as <see cref="ImageDecodeOutcome.Unsupported"/>.
/// </para>
/// <para>
/// A run that reaches past the last scanline is cut at it. The format has no alpha, so every pixel is opaque.
/// </para>
/// </remarks>
internal static class PcxDecoder
{
	internal const int HeaderLength = 128;

	private const int PaletteLength = 768;
	private const int PaletteMarker = 0x0C;

	// The most scanline bytes that one byte of run-length coded data can stand for: a run of 63 takes two bytes.
	private const int MaxRunBytesPerByte = 32;

	// Scanlines of this many bytes or fewer are read whatever the coded bytes, because their buffer is a harmless allocation.
	// The floor applies to the bytes of the scanlines and not to the pixels, because the length of a line is a claim of its own.
	private const int HarmlessScanlineBytes = 1 << 22;

	// The scanlines of one image never exceed this many bytes, whatever the header says about the length of a line.
	private const long MaxScanlineBytes = 1L << 30;

	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode.</param>
	/// <exception cref="InvalidDataException">The file is damaged.</exception>
	internal static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		if (!PcxCodec.CanDecode(data))
			return ImageDecodeResult.Declined(ImageDecodeOutcome.Unrecognized, "The data does not start with the header of a PCX file.");

		if (data.Length < HeaderLength)
			throw new InvalidDataException("The header of the PCX file is truncated.");

		int bitsPerPixel = data[3];
		int planes = data[65];

		long width = (long)BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) - BinaryPrimitives.ReadUInt16LittleEndian(data[4..]) + 1;
		long height = (long)BinaryPrimitives.ReadUInt16LittleEndian(data[10..]) - BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) + 1;
		int bytesPerLine = BinaryPrimitives.ReadUInt16LittleEndian(data[66..]);

		if (width < 1 || height < 1)
			throw new InvalidDataException("The PCX file states a window of no pixel.");

		if (width > RasterImage.MaxSize || height > RasterImage.MaxSize || width * height > options.MaxPixels)
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.TooLarge,
				$"The PCX image is {width} by {height} pixels, and a decode reads at most {options.MaxPixels} pixels with sides of at most {RasterImage.MaxSize}.",
				(int)Math.Min(width, int.MaxValue),
				(int)Math.Min(height, int.MaxValue)
			);
		}

		if (bitsPerPixel != 8 || planes is not (1 or 3))
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.Unsupported,
				$"A PCX image with {bitsPerPixel} bits and {planes} planes is not read; the forms read are 8 bits with one plane and 8 bits with three.",
				(int)width,
				(int)height
			);
		}

		if (bytesPerLine < width)
			throw new InvalidDataException("A scanline of the PCX file is shorter than the image is wide.");

		long scanlineBytes = (long)bytesPerLine * planes * height;

		if (scanlineBytes > MaxScanlineBytes)
			throw new InvalidDataException("The scanlines of the PCX file are longer than an image can have.");

		ReadOnlySpan<byte> coded = data[HeaderLength..];

		if (scanlineBytes > HarmlessScanlineBytes && scanlineBytes > (long)coded.Length * MaxRunBytesPerByte)
			throw new InvalidDataException("The PCX file holds less data than its size needs.");

		byte[] scanlines = new byte[scanlineBytes];
		int consumed = ReadScanlines(coded, scanlines);

		byte[] pixels = new byte[(int)(width * height * 4)];

		if (planes == 1)
			ExpandIndexed(data, HeaderLength + consumed, scanlines, bytesPerLine, (int)width, (int)height, pixels);
		else
			ExpandPlanes(scanlines, bytesPerLine, (int)width, (int)height, pixels);

		return ImageDecodeResult.FromImage(new RasterImage((int)width, (int)height, pixels));
	}

	/// <summary>
	/// Unpacks the run-length code, where a byte with the two top bits set repeats the byte after it by its low six bits, and any
	/// other byte is itself, and gives the bytes that the code took.
	/// </summary>
	private static int ReadScanlines(ReadOnlySpan<byte> coded, byte[] scanlines)
	{
		int position = 0;
		int index = 0;

		while (index < scanlines.Length)
		{
			if (position >= coded.Length)
				throw new InvalidDataException("The PCX file ends before its last scanline.");

			byte value = coded[position++];
			int count = 1;

			if ((value & 0xC0) == 0xC0)
			{
				count = value & 0x3F;

				if (position >= coded.Length)
					throw new InvalidDataException("A run of the PCX file is truncated.");

				value = coded[position++];
			}

			count = Math.Min(count, scanlines.Length - index);

			scanlines.AsSpan(index, count).Fill(value);

			index += count;
		}

		return position;
	}

	/// <summary>Turns the indexes of the scanlines into the colors of the palette that ends the file.</summary>
	private static void ExpandIndexed(ReadOnlySpan<byte> file, int dataEnd, byte[] scanlines, int bytesPerLine, int width, int height, byte[] pixels)
	{
		int paletteStart = file.Length - PaletteLength;

		if (paletteStart - 1 < dataEnd || file[paletteStart - 1] != PaletteMarker)
			throw new InvalidDataException("The PCX file holds no palette of 256 colors after its scanlines.");

		byte[] palette = new byte[256 * 4];

		PixelOperations.ExpandRgb(file.Slice(paletteStart, PaletteLength), palette);

		for (int y = 0; y < height; y++)
			PixelOperations.ExpandPalette(scanlines.AsSpan(y * bytesPerLine, width), palette, pixels.AsSpan(y * width * 4, width * 4));
	}

	/// <summary>Joins the planes of each scanline, which holds the red of the whole row, then its green, then its blue.</summary>
	private static void ExpandPlanes(byte[] scanlines, int bytesPerLine, int width, int height, byte[] pixels)
	{
		for (int y = 0; y < height; y++)
		{
			int line = y * bytesPerLine * 3;

			for (int x = 0; x < width; x++)
			{
				int target = ((y * width) + x) * 4;

				pixels[target] = scanlines[line + x];
				pixels[target + 1] = scanlines[line + bytesPerLine + x];
				pixels[target + 2] = scanlines[line + (bytesPerLine * 2) + x];
				pixels[target + 3] = 255;
			}
		}
	}
}
