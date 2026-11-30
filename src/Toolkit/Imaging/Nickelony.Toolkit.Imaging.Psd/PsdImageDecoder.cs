using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Psd;

/// <summary>Decodes the flattened image of a PSD or PSB file to 8-bit RGBA pixels.</summary>
/// <remarks>
/// <para>
/// A Photoshop document holds its layers and, after them, a flattened copy of the whole image, which this decoder reads: the
/// color modes grayscale, RGB and CMYK at 8, 16 and 32 bits to a channel, stored raw or with PackBits. It never blends layers.
/// </para>
/// <para>
/// Photoshop writes a real flattened copy only while Maximize Compatibility is on. The version info resource says whether the
/// copy is real, and a file whose copy is not ends as <see cref="ImageDecodeOutcome.NoFlattenedImage"/>. A file with no version
/// info resource, as other programs write it, is taken to hold a real copy.
/// </para>
/// </remarks>
internal static class PsdImageDecoder
{
	internal const int HeaderLength = 26;

	private const int VersionInfoResource = 1057;

	// The most sample bytes that one byte of PackBits data can stand for: a run of 128 takes two bytes.
	private const int MaxRunBytesPerByte = 64;

	// An image of this many pixels or fewer is read whatever its coded bytes, because its pixels are a harmless allocation.
	private const int HarmlessPixels = 1 << 20;

	private const int ModeGray = 1;
	private const int ModeRgb = 3;
	private const int ModeCmyk = 4;

	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode.</param>
	/// <exception cref="InvalidDataException">The file is damaged.</exception>
	internal static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		if (!PsdDecoder.CanDecode(data))
			return ImageDecodeResult.Declined(ImageDecodeOutcome.Unrecognized, "The data does not start with the signature of a PSD or PSB file.");

		if (data.Length < HeaderLength)
			throw new InvalidDataException("The header of the PSD file is truncated.");

		bool large = BinaryPrimitives.ReadUInt16BigEndian(data[4..]) == 2;

		int channels = BinaryPrimitives.ReadUInt16BigEndian(data[12..]);
		uint height = BinaryPrimitives.ReadUInt32BigEndian(data[14..]);
		uint width = BinaryPrimitives.ReadUInt32BigEndian(data[18..]);
		int depth = BinaryPrimitives.ReadUInt16BigEndian(data[22..]);
		int mode = BinaryPrimitives.ReadUInt16BigEndian(data[24..]);

		if (channels is < 1 or > 56 || width == 0 || height == 0)
			throw new InvalidDataException("The PSD file states no channel, no pixel or more channels than the format allows.");

		if (depth is not (1 or 8 or 16 or 32) || mode is not (0 or 1 or 2 or 3 or 4 or 7 or 8 or 9))
			throw new InvalidDataException($"The PSD file states {depth} bits to a channel and the color mode {mode}, which the format does not define.");

		int clampedWidth = (int)Math.Min(width, int.MaxValue);
		int clampedHeight = (int)Math.Min(height, int.MaxValue);

		if (width > RasterImage.MaxSize || height > RasterImage.MaxSize || (long)width * height > options.MaxPixels)
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.TooLarge,
				$"The PSD image is {width} by {height} pixels, and a decode reads at most {options.MaxPixels} pixels with sides of at most {RasterImage.MaxSize}.",
				clampedWidth,
				clampedHeight
			);
		}

		int colorChannels = mode switch { ModeGray => 1, ModeRgb => 3, ModeCmyk => 4, _ => 0 };

		if (colorChannels == 0 || depth == 1 || (mode == ModeCmyk && depth == 32))
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.Unsupported,
				$"A PSD image in the color mode {mode} at {depth} bits to a channel is not read; the modes read are grayscale, RGB and CMYK.",
				clampedWidth,
				clampedHeight
			);
		}

		if (channels < colorChannels)
			throw new InvalidDataException("The PSD file holds fewer channels than its color mode needs.");

		int position = HeaderLength;

		SkipSection(data, ref position, wide: false);

		ReadOnlySpan<byte> resources = ReadSection(data, ref position, wide: false);

		SkipSection(data, ref position, large);

		if (HasNoRealFlattenedCopy(resources))
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.NoFlattenedImage,
				"The PSD file holds no flattened image. Save it again in Photoshop with Maximize Compatibility on.",
				clampedWidth,
				clampedHeight
			);
		}

		if (data.Length - position < 2)
			throw new InvalidDataException("The PSD file holds no image data section.");

		int compression = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);

		position += 2;

		if (compression is not (0 or 1))
		{
			return ImageDecodeResult.Declined(
				ImageDecodeOutcome.Unsupported,
				$"The image data of the PSD file uses the compression {compression}, which this decoder does not read; the forms read are raw and PackBits.",
				clampedWidth,
				clampedHeight
			);
		}

		var layout = new PsdLayout((int)width, (int)height, channels, depth / 8, large);
		var rows = new PsdRowReader(layout, data[position..], packBits: compression == 1, harmlessPixels: HarmlessPixels, maxRunBytesPerByte: MaxRunBytesPerByte);

		return ImageDecodeResult.FromImage(Compose(layout, mode, ref rows));
	}

	/// <summary>Reads the length of a section and moves the position past the section.</summary>
	private static void SkipSection(ReadOnlySpan<byte> data, ref int position, bool wide) => _ = ReadSection(data, ref position, wide);

	/// <summary>Reads the length of a section, checks it against the bytes left, and gives the content.</summary>
	private static ReadOnlySpan<byte> ReadSection(ReadOnlySpan<byte> data, ref int position, bool wide)
	{
		int lengthBytes = wide ? 8 : 4;

		if (data.Length - position < lengthBytes)
			throw new InvalidDataException("A section of the PSD file is cut short before its length.");

		ulong length = wide ? BinaryPrimitives.ReadUInt64BigEndian(data[position..]) : BinaryPrimitives.ReadUInt32BigEndian(data[position..]);

		position += lengthBytes;

		if (length > (ulong)(data.Length - position))
			throw new InvalidDataException("A section of the PSD file is longer than the file.");

		ReadOnlySpan<byte> section = data.Slice(position, (int)length);

		position += (int)length;

		return section;
	}

	/// <summary>
	/// Reads the image resources for the version info block, which states whether the flattened copy is real, and tells
	/// whether the file says that it is not.
	/// </summary>
	private static bool HasNoRealFlattenedCopy(ReadOnlySpan<byte> resources)
	{
		int position = 0;

		while (resources.Length - position >= 12 && resources.Slice(position, 4).SequenceEqual("8BIM"u8))
		{
			int id = BinaryPrimitives.ReadUInt16BigEndian(resources[(position + 4)..]);
			int nameLength = resources[position + 6];

			// The Pascal name takes a length byte and its characters, padded so that the whole is of an even length.
			int dataStart = position + 6 + (((1 + nameLength) + 1) & ~1);

			if (resources.Length - dataStart < 4)
				throw new InvalidDataException("An image resource of the PSD file is cut short.");

			uint size = BinaryPrimitives.ReadUInt32BigEndian(resources[dataStart..]);

			dataStart += 4;

			if (size > (uint)(resources.Length - dataStart))
				throw new InvalidDataException("An image resource of the PSD file is longer than its section.");

			// The version info is a version, a flag that says whether the merged data is real, and two names.
			if (id == VersionInfoResource && size >= 5)
				return resources[dataStart + 4] == 0;

			position = dataStart + (int)size + ((int)size & 1);
		}

		return false;
	}

	/// <summary>Reads the color channels and the first extra channel of the rows, and turns them into RGBA pixels.</summary>
	private static RasterImage Compose(PsdLayout layout, int mode, ref PsdRowReader rows)
	{
		int width = layout.Width;
		int height = layout.Height;

		int colorChannels = mode switch { ModeGray => 1, ModeRgb => 3, _ => 4 };

		byte[] pixels = new byte[width * height * 4];
		byte[] black = mode == ModeCmyk ? new byte[width * height] : [];

		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = 255;

		byte[] row = new byte[width];

		for (int channel = 0; channel < colorChannels; channel++)
		{
			for (int y = 0; y < height; y++)
			{
				rows.ReadRow(channel, y, row, isColor: true);

				for (int x = 0; x < width; x++)
				{
					int at = ((y * width) + x) * 4;

					if (mode == ModeGray)
					{
						pixels[at] = pixels[at + 1] = pixels[at + 2] = row[x];
					}
					else if (channel == 3)
					{
						black[(y * width) + x] = row[x];
					}
					else
					{
						pixels[at + channel] = row[x];
					}
				}
			}
		}

		if (mode == ModeCmyk)
			ApplyBlack(pixels, black);

		// The first channel after the color ones is read as the alpha of the image.
		if (layout.Channels > colorChannels)
		{
			for (int y = 0; y < height; y++)
			{
				rows.ReadRow(colorChannels, y, row, isColor: false);

				for (int x = 0; x < width; x++)
					pixels[((((y * width) + x) * 4)) + 3] = row[x];
			}
		}

		return new RasterImage(width, height, pixels);
	}

	/// <summary>
	/// Turns the inverted CMYK values that the file stores into RGB without a color profile: red is the stored cyan scaled by
	/// the stored black, and likewise green and blue.
	/// </summary>
	private static void ApplyBlack(byte[] pixels, byte[] black)
	{
		for (int i = 0; i < black.Length; i++)
		{
			for (int channel = 0; channel < 3; channel++)
				pixels[(i * 4) + channel] = (byte)(((pixels[(i * 4) + channel] * black[i]) + 127) / 255);
		}
	}
}
