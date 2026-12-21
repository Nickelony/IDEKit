using System.Buffers.Binary;
using System.IO.Compression;

namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>Decodes a PNG file to 8-bit RGBA pixels.</summary>
/// <remarks>
/// Every color type and bit depth the PNG specification defines is read,
/// with the palette, <c>tRNS</c> transparency and Adam7 interlacing. Color management chunks are ignored, so the values
/// are taken as sRGB. An animated PNG decodes as its default image.
/// A file that is cut short inside or after its image data gives an incomplete image of the scanlines that the data holds,
/// and the bytes of a cut chunk are used without the checksum that the cut took.
/// </remarks>
internal static class PngDecoder
{
	private const int HeaderLength = 13;
	private const int MaxPaletteEntries = 256;

	// The most that deflate shrinks data, which bounds the raw size that a given amount of compressed data can honestly stand for.
	private const int MaxDeflateRatio = 1032;

	private static readonly int[] s_passColumnStart = [0, 4, 0, 2, 0, 1, 0];
	private static readonly int[] s_passRowStart = [0, 0, 4, 0, 2, 0, 1];
	private static readonly int[] s_passColumnStep = [8, 8, 4, 4, 2, 2, 1];
	private static readonly int[] s_passRowStep = [8, 8, 8, 4, 4, 2, 2];

	/// <summary>
	/// Reads the width and height that the IHDR chunk of a PNG file states, without reading the image data.
	/// </summary>
	/// <exception cref="InvalidDataException">The bytes are no PNG file, or the header is damaged.</exception>
	internal static (int Width, int Height) ReadSize(ReadOnlySpan<byte> data)
	{
		int position = 0;
		PngLayout header = ReadFileHeader(data, ref position);

		return (header.Width, header.Height);
	}

	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode; a larger image is refused before any pixel is allocated.</param>
	/// <exception cref="InvalidDataException">The file is damaged.</exception>
	internal static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		if (!PngCodec.CanDecode(data))
			return ImageDecodeResult.Declined(ImageDecodeOutcome.Unrecognized, "The data does not start with the PNG signature.");

		int position = 0;
		PngLayout header = ReadFileHeader(data, ref position);

		if (header.Width > RasterImage.MaxSize || header.Height > RasterImage.MaxSize || (long)header.Width * header.Height > options.MaxPixels)
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.TooLarge,
				$"The PNG image is {header.Width} by {header.Height} pixels, and a decode reads at most {options.MaxPixels} pixels with sides of at most {RasterImage.MaxSize}.",
				header.Width,
				header.Height
			);
		}

		byte[]? palette = null;
		byte[]? transparency = null;

		bool ended = false;
		string? cut = null;

		using var compressed = new MemoryStream();

		while (!ended)
		{
			cut = FindCut(data, position);

			if (cut is not null)
			{
				WriteCutImageData(data, position, compressed);
				break;
			}

			string type = ReadChunk(data, ref position, out ReadOnlySpan<byte> chunk);

			switch (type)
			{
				case "IHDR":
					throw new InvalidDataException("A PNG file holds one IHDR chunk.");

				case "PLTE":
					palette = ReadPalette(chunk, header);
					break;

				case "tRNS":
					transparency = chunk.ToArray();
					break;

				case "IDAT":
					compressed.Write(chunk);
					break;

				case "IEND":
					ended = true;
					break;

				default:
					if ((type[0] & 0x20) == 0)
					{
						return ImageDecodeResult.Declined(
							ImageDecodeOutcome.Unsupported,
							$"The PNG file holds the critical chunk '{type}', which this decoder does not know.",
							header.Width,
							header.Height
						);
					}

					break;
			}
		}

		// A file cut before its image data or its palette, or too short for its size, throws where the cut is, as a file whose
		// chunks are read in full would.
		if (compressed.Length == 0)
			throw new InvalidDataException(cut ?? "The PNG file holds no image data.");

		if (header.ColorType == 3 && palette is null)
			throw new InvalidDataException(cut ?? "A palette PNG file holds no PLTE chunk.");

		ValidateEnoughData(header, compressed.Length, cut);

		compressed.Position = 0;

		using var inflater = new ZLibStream(compressed, CompressionMode.Decompress);

		try
		{
			RasterImage image = Build(header, palette, transparency, inflater, out bool dataEnded);

			if (dataEnded)
				cut ??= "The image data of the PNG file ends early.";

			return cut is null ? ImageDecodeResult.FromImage(image) : ImageDecodeResult.FromIncompleteImage(image, cut);
		}
		catch (Exception exception) when (exception is IOException or InvalidOperationException)
		{
			throw new InvalidDataException(cut ?? "The image data of the PNG file is damaged.", exception);
		}
	}

	/// <summary>Says how the data ends before the whole chunk that starts at a position, or gives <see langword="null"/>.</summary>
	private static string? FindCut(ReadOnlySpan<byte> data, int position)
	{
		if (data.Length - position < PngChunkOperations.ChunkOverhead)
			return "The PNG file ends before its IEND chunk.";

		uint length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);

		return length > data.Length - position - PngChunkOperations.ChunkOverhead ? "A PNG chunk is longer than the file." : null;
	}

	/// <summary>Adds the data of an IDAT chunk that the end of the file cuts short, and ignores any other cut chunk.</summary>
	private static void WriteCutImageData(ReadOnlySpan<byte> data, int position, MemoryStream compressed)
	{
		const int DataOffset = 8;

		if (data.Length - position <= DataOffset || !data.Slice(position + 4, 4).SequenceEqual("IDAT"u8))
			return;

		long length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);

		compressed.Write(data.Slice(position + DataOffset, (int)Math.Min(length, data.Length - position - DataOffset)));
	}

	/// <summary>Checks the signature and reads the IHDR chunk that must follow it.</summary>
	private static PngLayout ReadFileHeader(ReadOnlySpan<byte> data, ref int position)
	{
		if (!data.StartsWith(PngChunkOperations.Signature))
			throw new InvalidDataException("The bytes are no PNG file.");

		position = PngChunkOperations.SignatureLength;

		if (ReadChunk(data, ref position, out ReadOnlySpan<byte> headerChunk) != "IHDR")
			throw new InvalidDataException("The first chunk of a PNG file is not IHDR.");

		return ReadHeader(headerChunk);
	}

	/// <summary>Reads the chunk at a position, checks its checksum and moves the position past it.</summary>
	/// <returns>The four-letter type of the chunk.</returns>
	private static string ReadChunk(ReadOnlySpan<byte> data, ref int position, out ReadOnlySpan<byte> chunk)
	{
		if (FindCut(data, position) is { } cut)
			throw new InvalidDataException(cut);

		uint length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);

		ReadOnlySpan<byte> typeAndData = data.Slice(position + 4, 4 + (int)length);
		uint stored = BinaryPrimitives.ReadUInt32BigEndian(data[(position + 8 + (int)length)..]);

		if (PngChunkOperations.Checksum(typeAndData) != stored)
			throw new InvalidDataException("A PNG chunk fails its checksum.");

		position += PngChunkOperations.ChunkOverhead + (int)length;
		chunk = typeAndData[4..];

		return new string([(char)typeAndData[0], (char)typeAndData[1], (char)typeAndData[2], (char)typeAndData[3]]);
	}

	private static PngLayout ReadHeader(ReadOnlySpan<byte> chunk)
	{
		if (chunk.Length != HeaderLength)
			throw new InvalidDataException("The IHDR chunk of a PNG file is 13 bytes long.");

		uint width = BinaryPrimitives.ReadUInt32BigEndian(chunk);
		uint height = BinaryPrimitives.ReadUInt32BigEndian(chunk[4..]);

		int depth = chunk[8];
		int colorType = chunk[9];

		// The specification allows a side from 1 to 2^31 - 1, so a side that this decoder refuses as too large is still a legal one.
		if (width < 1 || width > int.MaxValue || height < 1 || height > int.MaxValue)
			throw new InvalidDataException($"The PNG image is {width} by {height} pixels, and a side runs from 1 to 2147483647.");

		bool valid = colorType switch
		{
			0 => depth is 1 or 2 or 4 or 8 or 16,
			2 or 4 or 6 => depth is 8 or 16,
			3 => depth is 1 or 2 or 4 or 8,
			_ => false,
		};

		if (!valid)
			throw new InvalidDataException($"A PNG image cannot have color type {colorType} at {depth} bits.");

		if (chunk[10] != 0 || chunk[11] != 0 || chunk[12] > 1)
			throw new InvalidDataException("The PNG file uses a compression, filter or interlace method that the specification does not define.");

		return new PngLayout(Width: (int)width, Height: (int)height, depth, colorType, Interlaced: chunk[12] == 1);
	}

	private static byte[] ReadPalette(ReadOnlySpan<byte> chunk, PngLayout header)
	{
		if (chunk.Length == 0 || chunk.Length % 3 != 0 || chunk.Length / 3 > MaxPaletteEntries)
			throw new InvalidDataException("The PLTE chunk of a PNG file holds from 1 to 256 colors.");

		if (header.ColorType == 3 && chunk.Length / 3 > 1 << header.Depth)
			throw new InvalidDataException("The palette of a PNG file is larger than its bit depth allows.");

		return chunk.ToArray();
	}

	/// <summary>
	/// Refuses an image whose size needs more raw data than the compressed data can honestly hold, before any pixel
	/// is allocated.
	/// </summary>
	private static void ValidateEnoughData(PngLayout header, long compressedLength, string? cut)
	{
		long expected = 0;

		foreach ((int width, int height) in Passes(header))
		{
			if (width > 0 && height > 0)
				expected += height * (1L + ((((long)width * header.BitsPerPixel) + 7) / 8));
		}

		if (expected > (compressedLength * MaxDeflateRatio) + 1024)
			throw new InvalidDataException(cut ?? "The PNG file holds less data than its size needs.");
	}

	/// <summary>
	/// Reads the scanlines one at a time from the inflater and unfilters each into the pixels, so the raw data
	/// is never held whole. When the data ends early, the scanlines that it holds are kept, and
	/// <paramref name="dataEnded"/> is set.
	/// </summary>
	private static RasterImage Build(PngLayout header, byte[]? palette, byte[]? transparency, Stream inflater, out bool dataEnded)
	{
		byte[] pixels = new byte[header.Width * header.Height * 4];
		var colors = new PngPixelReader(header, palette, transparency);

		dataEnded = false;

		int pass = 0;

		foreach ((int passWidth, int passHeight) in Passes(header))
		{
			if (passWidth > 0 && passHeight > 0)
			{
				int rowLength = (int)((((long)passWidth * header.BitsPerPixel) + 7) / 8);

				byte[] scanline = new byte[1 + rowLength];
				byte[] previous = new byte[rowLength];

				for (int row = 0; row < passHeight; row++)
				{
					if (!TryReadExactly(inflater, scanline))
					{
						dataEnded = true;
						FillMissing(header, transparency, pixels);

						return new RasterImage(header.Width, header.Height, pixels);
					}

					Span<byte> line = scanline.AsSpan(1);
					Unfilter(filter: scanline[0], line, previous, bytesPerPixel: Math.Max(1, header.BitsPerPixel / 8));
					int y = header.Interlaced ? s_passRowStart[pass] + (row * s_passRowStep[pass]) : row;

					for (int column = 0; column < passWidth; column++)
					{
						int x = header.Interlaced ? s_passColumnStart[pass] + (column * s_passColumnStep[pass]) : column;
						colors.Read(line, column, pixels.AsSpan(((y * header.Width) + x) * 4, 4));
					}

					line.CopyTo(previous);
				}
			}

			pass++;
		}

		return new RasterImage(header.Width, header.Height, pixels);
	}

	/// <summary>Reads a whole scanline, or gives <see langword="false"/> when the image data ends first.</summary>
	private static bool TryReadExactly(Stream inflater, byte[] scanline)
	{
		try
		{
			inflater.ReadExactly(scanline);
			return true;
		}
		catch (EndOfStreamException)
		{
			return false;
		}
	}

	/// <summary>
	/// Makes the missing pixels of an image without alpha opaque black, which leaves the decoded pixels as they are because each
	/// of them is opaque already.
	/// </summary>
	private static void FillMissing(PngLayout header, byte[]? transparency, byte[] pixels)
	{
		if (header.ColorType is 4 or 6 || transparency is not null)
			return;

		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = 255;
	}

	/// <summary>Lists the width and height of each pass: one for a plain image, seven for an Adam7 image.</summary>
	private static IEnumerable<(int Width, int Height)> Passes(PngLayout header)
	{
		if (!header.Interlaced)
		{
			yield return (header.Width, header.Height);
			yield break;
		}

		for (int pass = 0; pass < 7; pass++)
		{
			int width = (header.Width - s_passColumnStart[pass] + s_passColumnStep[pass] - 1) / s_passColumnStep[pass];
			int height = (header.Height - s_passRowStart[pass] + s_passRowStep[pass] - 1) / s_passRowStep[pass];

			yield return (width, height);
		}
	}

	private static void Unfilter(byte filter, Span<byte> line, ReadOnlySpan<byte> previous, int bytesPerPixel)
	{
		switch (filter)
		{
			case 0:
				break;

			case 1:
				for (int i = bytesPerPixel; i < line.Length; i++)
					line[i] += line[i - bytesPerPixel];

				break;

			case 2:
				for (int i = 0; i < line.Length; i++)
					line[i] += previous[i];

				break;

			case 3:
				for (int i = 0; i < line.Length; i++)
				{
					int left = i >= bytesPerPixel ? line[i - bytesPerPixel] : 0;
					line[i] += (byte)((left + previous[i]) >> 1);
				}

				break;

			case 4:
				for (int i = 0; i < line.Length; i++)
				{
					int left = i >= bytesPerPixel ? line[i - bytesPerPixel] : 0;
					int upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;

					line[i] += (byte)PngChunkOperations.Paeth(left, previous[i], upLeft);
				}

				break;

			default:
				throw new InvalidDataException($"The PNG file uses the filter type {filter}, which the specification does not define.");
		}
	}
}
