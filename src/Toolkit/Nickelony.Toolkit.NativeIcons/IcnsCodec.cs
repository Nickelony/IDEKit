using System.Buffers.Binary;
using System.Text;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Converts an <see cref="IconImageSet"/> to and from the bytes of an ICNS file, the icon format of macOS.
/// </summary>
/// <remarks>
/// <para>
/// The encoder writes one PNG entry for each type that matches a pixel size: <c>icp4</c> to <c>icp6</c> and <c>ic07</c>
/// to <c>ic10</c> for the plain sizes, and <c>ic11</c> to <c>ic14</c> for the same pixels as the retina variants
/// of the half sizes. The sizes are the ones in <see cref="SupportedSizes"/>.
/// </para>
/// <para>
/// The decoder reads those PNG entries,
/// the run-length coded RGB entries with their masks (<c>is32</c>, <c>il32</c>, <c>ih32</c>, <c>it32</c>)
/// and the <c>ARGB</c> entries (<c>ic04</c>, <c>ic05</c>), and converts the older ones to PNG. It reports the entries
/// it cannot read in <see cref="IcnsDecodeResult.SkippedTypes"/>, and ignores the table of contents
/// and the descriptive entries.
/// </para>
/// </remarks>
public static class IcnsCodec
{
	private const int HeaderLength = 8;

	/// <summary>The pixel sizes an ICNS file holds as PNG images, smallest first.</summary>
	public static IReadOnlyList<int> SupportedSizes { get; } = IcnsTypeTable.PngSizes;

	/// <summary>Reads the images of an ICNS file.</summary>
	/// <param name="icnsBytes">The complete content of the file.</param>
	/// <returns>The images, one for each pixel size, and the types of the entries that could not be read.</returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no ICNS file, an entry points outside them, or the file holds no readable image.
	/// </exception>
	public static IcnsDecodeResult Decode(ReadOnlySpan<byte> icnsBytes)
	{
		if (icnsBytes.Length < HeaderLength || !icnsBytes.StartsWith("icns"u8))
			throw new InvalidDataException("The bytes are no ICNS file.");

		long total = BinaryPrimitives.ReadUInt32BigEndian(icnsBytes[4..]);

		if (total < HeaderLength || total > icnsBytes.Length)
			throw new InvalidDataException("The ICNS file is shorter than its header says.");

		List<(string Type, byte[] Data)> entries = [];

		for (int offset = HeaderLength; offset < total; )
		{
			if (total - offset < HeaderLength)
				throw new InvalidDataException("An entry of the ICNS file is shorter than its header.");

			long length = BinaryPrimitives.ReadUInt32BigEndian(icnsBytes[(offset + 4)..]);

			if (length < HeaderLength || offset + length > total)
				throw new InvalidDataException("An entry of the ICNS file points outside the file.");

			entries.Add(
				(Encoding.Latin1.GetString(icnsBytes.Slice(offset, 4)), icnsBytes.Slice(offset + HeaderLength, (int)length - HeaderLength).ToArray())
			);

			offset += (int)length;
		}

		SortedDictionary<int, IconImage> bySize = [];
		List<string> skipped = [];

		HashSet<int> pngSizes = [];

		foreach ((string type, byte[] entryData) in entries)
		{
			if (ReadEntry(type, entryData, entries, skipped) is not { } image)
				continue;

			// An image the file holds as PNG wins over the same size in a run-length entry, and the first of two equals stays.
			bool isPng = IcnsTypeTable.PngTypes.Any(entry => entry.Type == type);

			if (!bySize.ContainsKey(image.Width) || (isPng && !pngSizes.Contains(image.Width)))
				bySize[image.Width] = image;

			if (isPng)
				pngSizes.Add(image.Width);
		}

		return bySize.Count == 0
			? throw new InvalidDataException("The ICNS file holds no image that this package reads.")
			: new IcnsDecodeResult(new IconImageSet(bySize.Values), skipped);
	}

	/// <summary>Writes the images as an ICNS file.</summary>
	/// <param name="images">
	/// The images to write; each is square, with an edge from <see cref="SupportedSizes"/>.
	/// </param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="images"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// An image is not square, or has an edge outside <see cref="SupportedSizes"/>.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// An image holds damaged data, or its PNG data has another size than the image states.
	/// </exception>
	/// <remarks>
	/// A stored PNG is copied unchanged and a bitmap is converted to PNG. Of several images of one size,
	/// the deepest is written.
	/// </remarks>
	public static byte[] Encode(IconImageSet images)
	{
		ArgumentNullException.ThrowIfNull(images);

		SortedDictionary<int, IconImage> bySize = [];

		foreach (IconImage image in images)
		{
			if (image.Width != image.Height || !SupportedSizes.Contains(image.Width))
			{
				throw new ArgumentException(
					$"An ICNS file holds square images of {string.Join(", ", SupportedSizes)} pixels, and one image is {image.Width} by {image.Height}.",
					nameof(images)
				);
			}

			if (!bySize.TryGetValue(image.Width, out IconImage? kept) || image.BitsPerPixel > kept.BitsPerPixel)
				bySize[image.Width] = image;
		}

		using var output = new MemoryStream();
		Span<byte> number = stackalloc byte[4];

		output.Write("icns"u8);
		output.Write(number);

		foreach ((int size, IconImage image) in bySize)
		{
			byte[] png = PngBytes(image, size);

			foreach ((string type, int typeSize) in IcnsTypeTable.PngTypes)
			{
				if (typeSize != size)
					continue;

				output.Write(Encoding.Latin1.GetBytes(type));
				BinaryPrimitives.WriteUInt32BigEndian(number, (uint)(png.Length + HeaderLength));

				output.Write(number);
				output.Write(png);
			}
		}

		byte[] bytes = output.ToArray();
		BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), (uint)bytes.Length);

		return bytes;
	}

	private static byte[] PngBytes(IconImage image, int size)
	{
		try
		{
			if (!image.IsPng)
				return PngCodec.Encode(image.Decode());

			(int width, int height) = PngCodec.ReadSize(image.Data.Span);

			if (width != size || height != size)
				throw new InvalidDataException($"its PNG data is {width} by {height} pixels");

			_ = PngCodec.Decode(image.Data.Span, new ImageDecodeOptions { MaxPixels = size * size }).GetImageOrThrow();

			return image.Data.ToArray();
		}
		catch (InvalidDataException exception)
		{
			throw new InvalidDataException($"The image of {size} pixels holds damaged data: {exception.Message}", exception);
		}
	}

	/// <summary>
	/// Reads the image of one entry, or adds its type to the skipped ones when the entry holds an image
	/// that cannot be read.
	/// </summary>
	private static IconImage? ReadEntry(string type, byte[] data, List<(string Type, byte[] Data)> entries, List<string> skipped)
	{
		try
		{
			if (IcnsTypeTable.PngTypes.FirstOrDefault(entry => entry.Type == type) is { Type: not null } png)
			{
				(int width, int height) = PngCodec.ReadSize(data);

				if (width != png.Size || height != png.Size)
					return Skip(type, skipped);

				_ = PngCodec.Decode(data, new ImageDecodeOptions { MaxPixels = png.Size * png.Size }).GetImageOrThrow();

				return new IconImage(width: png.Size, height: png.Size, bitsPerPixel: 32, data);
			}

			if (IcnsTypeTable.RgbTypes.FirstOrDefault(entry => entry.Type == type) is { Type: not null } rgb)
			{
				byte[] mask = entries.FirstOrDefault(entry => entry.Type == rgb.Mask).Data ?? [];
				return IconImage.FromPng(IcnsRunLengthDecoder.DecodeRgb(data, rgb.Size, mask));
			}

			if (IcnsTypeTable.ArgbTypes.FirstOrDefault(entry => entry.Type == type) is { Type: not null } argb)
				return IconImage.FromPng(IcnsRunLengthDecoder.DecodeArgb(data, argb.Size));
		}
		catch (InvalidDataException)
		{
			// The entry holds a JPEG 2000 image or damaged data, and the file reports its type as one it could not read.
			return Skip(type, skipped);
		}

		return IcnsTypeTable.UnreadableImageTypes.Contains(type) ? Skip(type, skipped) : null;
	}

	private static IconImage? Skip(string type, List<string> skipped)
	{
		if (!skipped.Contains(type))
			skipped.Add(type);

		return null;
	}
}
