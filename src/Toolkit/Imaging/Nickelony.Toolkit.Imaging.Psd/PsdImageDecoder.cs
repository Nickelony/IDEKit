using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Psd;

/// <summary>Decodes the flattened image of a PSD or PSB file to 8-bit RGBA pixels.</summary>
/// <remarks>
/// <para>
/// A Photoshop document holds its layers and, after them, a flattened copy of the whole image, which this decoder reads: the
/// color modes grayscale and RGB at 8, 16 and 32 bits to a channel and CMYK at 8 and 16, stored raw or with PackBits. It never
/// blends layers.
/// </para>
/// <para>
/// The first channel after the color ones is the alpha only when the file states a negative layer count, which is how Photoshop
/// marks that the channel holds the transparency of the merged image. Otherwise the extra channels are saved selections or spot
/// channels and the image is opaque. The merged colors of a file with transparency are matted against white, and the decoder
/// unblends them. No file that Photoshop wrote has checked this reading; the fixtures of the tests are written by hand.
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

		ReadOnlySpan<byte> layers = ReadSection(data, ref position, large);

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

		bool hasTransparency = channels > colorChannels && HasMergedTransparency(layers, large);

		return ImageDecodeResult.FromImage(Compose(layout, mode, hasTransparency, ref rows));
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
	/// Tells whether the first channel after the color ones holds the transparency of the merged image, which the file states with
	/// a negative layer count. A positive count, and a file with no layers, mean that the extra channels are saved selections or
	/// spot channels. The count sits at the start of the layer info or, at 16 and 32 bits, where the layer info is empty, at the
	/// start of the tagged block <c>Lr16</c> or <c>Lr32</c>. Only these bytes are looked at, so a malformed layer section reads
	/// as no transparency and the pixels stay opaque.
	/// </summary>
	private static bool HasMergedTransparency(ReadOnlySpan<byte> section, bool large)
	{
		int lengthBytes = large ? 8 : 4;

		if (section.Length < lengthBytes)
			return false;

		ulong infoLength = large ? BinaryPrimitives.ReadUInt64BigEndian(section) : BinaryPrimitives.ReadUInt32BigEndian(section);

		ReadOnlySpan<byte> rest = section[lengthBytes..];

		if (infoLength > (ulong)rest.Length)
			return false;

		if (infoLength > 0)
			return IsNegativeCount(rest);

		// The layer info is empty, so a document of 16 or 32 bits keeps its layers in a tagged block after the global layer mask.
		if (rest.Length < 4)
			return false;

		int maskLength = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(rest), (uint)rest.Length - 4);

		rest = rest[(4 + maskLength)..];

		while (rest.Length >= 12 && (rest[..4].SequenceEqual("8BIM"u8) || rest[..4].SequenceEqual("8B64"u8)))
		{
			ReadOnlySpan<byte> key = rest.Slice(4, 4);
			bool wide = large && IsWideKey(key);
			int headerLength = 8 + (wide ? 8 : 4);

			if (rest.Length < headerLength)
				return false;

			ulong length = wide ? BinaryPrimitives.ReadUInt64BigEndian(rest[8..]) : BinaryPrimitives.ReadUInt32BigEndian(rest[8..]);

			if (length > (ulong)(rest.Length - headerLength))
				return false;

			if (key.SequenceEqual("Lr16"u8) || key.SequenceEqual("Lr32"u8))
				return IsNegativeCount(rest.Slice(headerLength, (int)length));

			// The data of a block is rounded up to an even length.
			rest = rest[(int)Math.Min((ulong)rest.Length, (ulong)headerLength + length + (length & 1))..];
		}

		return false;
	}

	private static bool IsNegativeCount(ReadOnlySpan<byte> layerInfo) => layerInfo.Length >= 2 && BinaryPrimitives.ReadInt16BigEndian(layerInfo) < 0;

	/// <summary>Tells whether a tagged block of a PSB file stores its length in eight bytes, which the blocks of layers and masks do.</summary>
	private static bool IsWideKey(ReadOnlySpan<byte> key) =>
		key.SequenceEqual("LMsk"u8) || key.SequenceEqual("Lr16"u8) || key.SequenceEqual("Lr32"u8) || key.SequenceEqual("Layr"u8)
		|| key.SequenceEqual("Mt16"u8) || key.SequenceEqual("Mt32"u8) || key.SequenceEqual("Mtrn"u8) || key.SequenceEqual("Alph"u8)
		|| key.SequenceEqual("FMsk"u8) || key.SequenceEqual("lnk2"u8) || key.SequenceEqual("FEid"u8) || key.SequenceEqual("FXid"u8)
		|| key.SequenceEqual("PxSD"u8);

	/// <summary>
	/// Tells whether four bytes begin an image resource block. Photoshop writes <c>8BIM</c>, and the programs of its family write
	/// <c>MeSa</c>, <c>AgHg</c>, <c>PHUT</c> and <c>DCSR</c> for blocks of the same layout, so the walk skips such a block and
	/// still finds a version info that follows it. Any other four bytes end the walk, and the file is then taken to hold a real
	/// flattened copy.
	/// </summary>
	private static bool IsResourceSignature(ReadOnlySpan<byte> signature) =>
		signature.SequenceEqual("8BIM"u8) || signature.SequenceEqual("MeSa"u8) || signature.SequenceEqual("AgHg"u8)
		|| signature.SequenceEqual("PHUT"u8) || signature.SequenceEqual("DCSR"u8);

	/// <summary>
	/// Reads the image resources for the version info block, which states whether the flattened copy is real, and tells
	/// whether the file says that it is not.
	/// </summary>
	private static bool HasNoRealFlattenedCopy(ReadOnlySpan<byte> resources)
	{
		int position = 0;

		while (resources.Length - position >= 12 && IsResourceSignature(resources.Slice(position, 4)))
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

	/// <summary>
	/// Reads the rows and turns them into RGBA pixels, at the precision that the file stores until the last step. The first
	/// channel after the color ones is the alpha only when <paramref name="hasTransparency"/> says that it holds the
	/// transparency of the merged image, and then the colors are unblended from the white that Photoshop mattes them against.
	/// </summary>
	private static RasterImage Compose(PsdLayout layout, int mode, bool hasTransparency, ref PsdRowReader rows)
	{
		int width = layout.Width;
		int height = layout.Height;

		int colorChannels = mode switch { ModeGray => 1, ModeRgb => 3, _ => 4 };
		bool linear = layout.BytesPerSample == 4;

		byte[] pixels = new byte[width * height * 4];
		float[][] channels = [.. Enumerable.Range(0, colorChannels).Select(_ => new float[width])];
		float[] alpha = new float[width];

		for (int y = 0; y < height; y++)
		{
			for (int channel = 0; channel < colorChannels; channel++)
				rows.ReadRow(channel, y, channels[channel]);

			if (hasTransparency)
				rows.ReadRow(colorChannels, y, alpha);
			else
				Array.Fill(alpha, 1f);

			for (int x = 0; x < width; x++)
			{
				float red;
				float green;
				float blue;

				// The matte is blended into each stored channel, so it is undone on each channel before the inks are multiplied.
				if (hasTransparency)
				{
					for (int channel = 0; channel < colorChannels; channel++)
						channels[channel][x] = Unblend(channels[channel][x], alpha[x]);
				}

				switch (mode)
				{
					case ModeGray:
						red = green = blue = channels[0][x];
						break;

					case ModeRgb:
						red = channels[0][x];
						green = channels[1][x];
						blue = channels[2][x];
						break;

					default:
						// The inks are stored inverted, so red is the stored cyan scaled by the stored black, and likewise the others.
						red = channels[0][x] * channels[3][x];
						green = channels[1][x] * channels[3][x];
						blue = channels[2][x] * channels[3][x];
						break;
				}

				float a = alpha[x];

				int at = ((y * width) + x) * 4;

				pixels[at] = ToByte(red, linear);
				pixels[at + 1] = ToByte(green, linear);
				pixels[at + 2] = ToByte(blue, linear);
				pixels[at + 3] = ToByte(a, encodeSrgb: false);
			}
		}

		return new RasterImage(width, height, pixels);
	}

	/// <summary>
	/// Undoes the matte against white: the stored color is the color blended with white by the alpha, so the color is the stored
	/// value minus the white that shows through, divided by the alpha. A pixel with no alpha has no color.
	/// </summary>
	private static float Unblend(float color, float alpha) => alpha <= 0f ? 0f : Math.Clamp((color - (1f - alpha)) / alpha, 0f, 1f);

	private static byte ToByte(float value, bool encodeSrgb)
	{
		float clamped = Math.Clamp(value, 0f, 1f);

		if (encodeSrgb)
			clamped = clamped <= 0.0031308f ? 12.92f * clamped : (1.055f * MathF.Pow(clamped, 1f / 2.4f)) - 0.055f;

		return (byte)((clamped * 255f) + 0.5f);
	}
}
