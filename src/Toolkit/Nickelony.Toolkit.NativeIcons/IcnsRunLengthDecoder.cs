namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Decodes the run-length coded image entries of an ICNS file that predate the PNG entries.</summary>
/// <remarks>
/// A plane holds one channel of a square image. A control byte below 128
/// is followed by that many plus one literal bytes, and a control byte from 128 is followed by one byte that repeats
/// that many minus 125 times.
/// </remarks>
internal static class IcnsRunLengthDecoder
{
	private const int RgbHeaderLength = 4;

	/// <summary>
	/// Decodes the red, green and blue planes of an <c>is32</c>, <c>il32</c>, <c>ih32</c> or <c>it32</c> entry.
	/// </summary>
	/// <param name="data">The entry data; the <c>it32</c> entry starts with four extra bytes.</param>
	/// <param name="size">The edge of the image in pixels.</param>
	/// <param name="mask">
	/// The 8-bit alpha plane of the matching mask entry, or an empty span for an opaque image.
	/// </param>
	/// <exception cref="InvalidDataException">
	/// A plane is truncated, overruns its size, or the mask has another size.
	/// </exception>
	internal static RasterImage DecodeRgb(ReadOnlySpan<byte> data, int size, ReadOnlySpan<byte> mask)
	{
		int count = size * size;

		if (!mask.IsEmpty && mask.Length != count)
			throw new InvalidDataException("The mask of the icon entry does not match its size.");

		int offset = size == 128 && data.Length >= RgbHeaderLength ? RgbHeaderLength : 0;

		byte[] pixels = new byte[count * 4];
		byte[] plane = new byte[count];

		for (int channel = 0; channel < 3; channel++)
		{
			offset = Expand(data, offset, plane);

			for (int i = 0; i < count; i++)
				pixels[(i * 4) + channel] = plane[i];
		}

		for (int i = 0; i < count; i++)
			pixels[(i * 4) + 3] = mask.IsEmpty ? (byte)255 : mask[i];

		return new RasterImage(size, size, pixels);
	}

	/// <summary>Decodes the alpha, red, green and blue planes of an <c>ic04</c> or <c>ic05</c> entry.</summary>
	/// <exception cref="InvalidDataException">
	/// The entry lacks its <c>ARGB</c> marker, or a plane is truncated or overruns its size.
	/// </exception>
	internal static RasterImage DecodeArgb(ReadOnlySpan<byte> data, int size)
	{
		if (!data.StartsWith("ARGB"u8))
			throw new InvalidDataException("The ARGB icon entry lacks its marker.");

		int count = size * size;
		int offset = 4;

		byte[] pixels = new byte[count * 4];
		byte[] plane = new byte[count];

		// The planes run alpha, red, green, blue, and the pixels hold red, green, blue, alpha.
		foreach (int channel in new[] { 3, 0, 1, 2 })
		{
			offset = Expand(data, offset, plane);

			for (int i = 0; i < count; i++)
				pixels[(i * 4) + channel] = plane[i];
		}

		return new RasterImage(size, size, pixels);
	}

	/// <summary>Fills a plane from the run-length coded bytes at an offset.</summary>
	/// <returns>The offset behind the coded bytes of the plane.</returns>
	private static int Expand(ReadOnlySpan<byte> data, int offset, Span<byte> plane)
	{
		int written = 0;

		while (written < plane.Length)
		{
			if (offset >= data.Length)
				throw new InvalidDataException("A plane of the icon entry ends early.");

			byte control = data[offset++];

			if (control < 0x80)
			{
				int length = control + 1;

				if (offset + length > data.Length || written + length > plane.Length)
					throw new InvalidDataException("A literal run of the icon entry overruns its plane.");

				data.Slice(offset, length).CopyTo(plane[written..]);

				offset += length;
				written += length;
			}
			else
			{
				int length = control - 125;

				if (offset >= data.Length || written + length > plane.Length)
					throw new InvalidDataException("A repeat run of the icon entry overruns its plane.");

				plane.Slice(written, length).Fill(data[offset++]);
				written += length;
			}
		}

		return offset;
	}
}
