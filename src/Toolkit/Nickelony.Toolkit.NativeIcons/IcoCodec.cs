using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Converts an <see cref="IconImageSet"/> to and from the bytes of an ICO file.</summary>
/// <remarks>
/// A directory entry states a size of at most <see cref="MaxImageSize"/> pixels in one byte, so a file holds
/// no larger image.
/// </remarks>
public static class IcoCodec
{
	private const int HeaderLength = 6;
	private const int EntryLength = 16;

	private const ushort IconType = 1;

	/// <summary>The most pixels an image of an ICO file or of a group icon resource is wide or high.</summary>
	public static int MaxImageSize => 256;

	/// <summary>Reads the images of an ICO file.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <returns>The images, in the order of the file.</returns>
	/// <exception cref="InvalidDataException">The bytes are no ICO file, or an entry points outside them.</exception>
	public static IconImageSet Decode(ReadOnlySpan<byte> data)
	{
		if (data.Length < HeaderLength)
			throw new InvalidDataException("The icon file is shorter than its header.");

		if (BinaryPrimitives.ReadUInt16LittleEndian(data) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(data[2..]) != IconType)
			throw new InvalidDataException("The bytes are no icon file.");

		int count = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);

		if (count == 0 || data.Length < HeaderLength + (count * EntryLength))
			throw new InvalidDataException("The icon file lists no image or is shorter than its directory.");

		var images = new List<IconImage>(count);

		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> entry = data.Slice(HeaderLength + (i * EntryLength), EntryLength);

			uint length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
			uint offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);

			if (length == 0 || offset > data.Length || length > data.Length - offset)
				throw new InvalidDataException($"Image {i} of the icon file points outside the file.");

			images.Add(
				IconImageFactory.Create(
					widthByte: entry[0],
					heightByte: entry[1],
					bitCount: BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]),
					data: data.Slice((int)offset, (int)length).ToArray()
				)
			);
		}

		return new IconImageSet(images);
	}

	/// <summary>Writes the images as an ICO file.</summary>
	/// <param name="images">The images to write.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="images"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// An image is wider or higher than <see cref="MaxImageSize"/> pixels.
	/// </exception>
	/// <remarks>
	/// Each image is stored as given, in the form it has, so a set from <see cref="IconImageSet.ResizeTo"/> writes PNG
	/// at every size it scaled, and an image of exactly a requested size keeps its stored form.
	/// <see cref="ApplicationIconWriter"/> stores the sizes below 256 as bitmaps.
	/// </remarks>
	public static byte[] Encode(IconImageSet images)
	{
		ArgumentNullException.ThrowIfNull(images);

		ValidateFits(images);

		int dataOffset = HeaderLength + (images.Count * EntryLength);
		int total = dataOffset;

		foreach (IconImage image in images)
			total += image.Data.Length;

		byte[] bytes = new byte[total];
		Span<byte> span = bytes;

		BinaryPrimitives.WriteUInt16LittleEndian(span[2..], IconType);
		BinaryPrimitives.WriteUInt16LittleEndian(span[4..], (ushort)images.Count);

		for (int i = 0; i < images.Count; i++)
		{
			IconImage image = images[i];
			Span<byte> entry = span.Slice(HeaderLength + (i * EntryLength), EntryLength);
			int bitCount = image.BitsPerPixel;

			entry[0] = (byte)(image.Width == MaxImageSize ? 0 : image.Width);
			entry[1] = (byte)(image.Height == MaxImageSize ? 0 : image.Height);
			entry[2] = (byte)(bitCount is > 0 and < 8 ? 1 << bitCount : 0);

			BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
			BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], (ushort)bitCount);

			BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)image.Data.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(entry[12..], (uint)dataOffset);

			image.Data.Span.CopyTo(span[dataOffset..]);
			dataOffset += image.Data.Length;
		}

		return bytes;
	}

	/// <summary>
	/// Refuses a set that holds an image larger than the directory of an ICO file or of a group icon resource
	/// can state.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// An image is wider or higher than <see cref="MaxImageSize"/> pixels.
	/// </exception>
	internal static void ValidateFits(IconImageSet images)
	{
		foreach (IconImage image in images)
		{
			if (image.Width > MaxImageSize || image.Height > MaxImageSize)
			{
				throw new ArgumentException(
					$"An icon holds images of at most {MaxImageSize} pixels, and one image is {image.Width} by {image.Height}.",
					nameof(images)
				);
			}
		}
	}
}
