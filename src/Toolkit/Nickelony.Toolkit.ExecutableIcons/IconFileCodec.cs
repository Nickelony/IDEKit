using System.Buffers.Binary;

namespace Nickelony.Toolkit.ExecutableIcons;

/// <summary>Converts an <see cref="IconImageSet"/> to and from the bytes of an ICO file.</summary>
public static class IconFileCodec
{
	private const int HeaderLength = 6;
	private const int EntryLength = 16;

	private const ushort IconType = 1;

	/// <summary>Reads the images of an ICO file.</summary>
	/// <param name="icoBytes">The complete content of the file.</param>
	/// <returns>The images, in the order of the file.</returns>
	/// <exception cref="InvalidDataException">The bytes are no ICO file, or an entry points outside them.</exception>
	public static IconImageSet Decode(ReadOnlySpan<byte> icoBytes)
	{
		if (icoBytes.Length < HeaderLength)
			throw new InvalidDataException("The icon file is shorter than its header.");

		if (BinaryPrimitives.ReadUInt16LittleEndian(icoBytes) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(icoBytes[2..]) != IconType)
			throw new InvalidDataException("The bytes are no icon file.");

		int count = BinaryPrimitives.ReadUInt16LittleEndian(icoBytes[4..]);

		if (count == 0 || icoBytes.Length < HeaderLength + (count * EntryLength))
			throw new InvalidDataException("The icon file lists no image or is shorter than its directory.");

		var images = new List<IconImage>(count);

		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> entry = icoBytes.Slice(HeaderLength + (i * EntryLength), EntryLength);

			int length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]));
			int offset = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]));

			if (offset < 0 || length <= 0 || offset > icoBytes.Length - length)
				throw new InvalidDataException($"Image {i} of the icon file points outside the file.");

			images.Add(IconImageFactory.Create(widthByte: entry[0], heightByte: entry[1], bitCount: BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]), data: icoBytes.Slice(offset, length).ToArray()));
		}

		return new IconImageSet(images);
	}

	/// <summary>Writes the images as an ICO file.</summary>
	/// <param name="images">The images to write.</param>
	/// <returns>The complete content of the file.</returns>
	public static byte[] Encode(IconImageSet images)
	{
		ArgumentNullException.ThrowIfNull(images);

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

			entry[0] = (byte)(image.Width == IconImage.MaxSize ? 0 : image.Width);
			entry[1] = (byte)(image.Height == IconImage.MaxSize ? 0 : image.Height);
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
}
