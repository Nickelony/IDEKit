using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Tga.Tests;

/// <summary>
/// Builds TGA files of every image type, depth and origin from a known picture, with their own packer of run-length packets
/// that crosses rows, so the decoder meets each layout without borrowing the encoder under test.
/// </summary>
internal static class TgaTestHelpers
{
	internal const int Width = 5;
	internal const int Height = 3;

	internal static readonly byte[] FooterSignature = "TRUEVISION-XFILE.\0"u8.ToArray();

	/// <summary>The colors of the palette of a color-mapped picture, each as red, green, blue and alpha.</summary>
	internal static readonly byte[][] Palette =
	[
		[10, 20, 30, 255],
		[200, 100, 50, 128],
		[0, 255, 0, 255],
		[255, 0, 255, 0],
		[1, 2, 3, 255],
		[250, 240, 230, 255],
	];

	/// <summary>The picture of a true-color or grayscale file, at a column and row counted from the top left.</summary>
	internal static byte[] Pixel(int x, int y) => [(byte)((x * 50) + (y * 3)), (byte)((y * 80) + x), (byte)(255 - (x * 40) - y), (byte)(255 - (x * 20) - (y * 7))];

	internal static byte Expand5(int value) => (byte)((value << 3) | (value >> 2));

	/// <summary>
	/// The picture that a file of the given kind must decode to, where the depth and the alpha bits decide what it can keep. A 32-bit
	/// file with no alpha bits keeps its fourth byte as alpha when it has no footer, because the decoder guesses for such a file.
	/// </summary>
	internal static byte[] Expected(TgaKind kind, int x, int y, bool footer)
	{
		byte[] pixel = Pixel(x, y);

		if (kind.ColorMapped)
		{
			byte[] color = Palette[((x * 2) + y) % Palette.Length];

			if (kind.MapBits is 15 or 16)
				return [Expand5(color[0] >> 3), Expand5(color[1] >> 3), Expand5(color[2] >> 3), 255];

			return [color[0], color[1], color[2], kind.MapBits == 32 && kind.AlphaBits > 0 ? color[3] : (byte)255];
		}

		if (kind.Gray)
			return [pixel[0], pixel[0], pixel[0], kind.Depth == 16 && kind.AlphaBits > 0 ? pixel[3] : (byte)255];

		return kind.Depth switch
		{
			15 or 16 => [Expand5(pixel[0] >> 3), Expand5(pixel[1] >> 3), Expand5(pixel[2] >> 3), kind.AlphaBits == 0 || pixel[3] >= 128 ? (byte)255 : (byte)0],
			24 => [pixel[0], pixel[1], pixel[2], 255],
			_ => [pixel[0], pixel[1], pixel[2], kind.AlphaBits == 0 && footer ? (byte)255 : pixel[3]],
		};
	}

	/// <summary>Builds a file of a kind from the picture, in the origin and the run-length form it names.</summary>
	internal static byte[] Build(TgaKind kind, bool top, bool right, bool runLength, bool footer, int idLength = 0, int firstEntry = 0)
	{
		int bytesPerPixel = (kind.Depth + 7) / 8;
		List<byte> pixelBytes = [];

		for (int row = 0; row < Height; row++)
		{
			for (int column = 0; column < Width; column++)
			{
				int x = right ? Width - 1 - column : column;
				int y = top ? row : Height - 1 - row;

				pixelBytes.AddRange(Store(kind, x, y, firstEntry));
			}
		}

		byte[] file = Header(kind, top, right, runLength, idLength, firstEntry);

		if (kind.ColorMapped || kind.MapPresent)
			file = [.. file, .. ColorMap(kind, firstEntry)];

		byte[] data = runLength ? Pack(pixelBytes, bytesPerPixel) : [.. pixelBytes];

		file = [.. file, .. data];

		return footer ? [.. file, .. new byte[8], .. FooterSignature] : file;
	}

	/// <summary>
	/// Builds a 32-bit true-color file of one row from pixels stored as blue, green, red, alpha, with the given alpha bits in the
	/// descriptor and, when <paramref name="attributesType"/> is not negative, the footer and an extension area that carries it.
	/// </summary>
	internal static byte[] BuildRow(byte[] bgra, int alphaBits, int attributesType = -1, int extensionLength = 495, int extensionOffsetShift = 0)
	{
		byte[] header = new byte[18];

		header[2] = 2;
		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), (ushort)(bgra.Length / 4));
		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), 1);
		header[16] = 32;
		header[17] = (byte)(alphaBits | 0x20);

		byte[] file = [.. header, .. bgra];

		if (attributesType < 0)
			return file;

		byte[] extension = new byte[495];

		BinaryPrimitives.WriteUInt16LittleEndian(extension, (ushort)extensionLength);
		extension[494] = (byte)attributesType;

		byte[] footer = new byte[8];

		BinaryPrimitives.WriteUInt32LittleEndian(footer, (uint)(file.Length + extensionOffsetShift));

		return [.. file, .. extension, .. footer, .. FooterSignature];
	}

	/// <summary>The offset of the first byte after the pixel data of a file built with <see cref="Build"/>, without its footer.</summary>
	internal static int DataEnd(byte[] file, bool footer) => file.Length - (footer ? 26 : 0);

	/// <summary>The offset of the pixel data of a file: after the header, the identification field and the color map.</summary>
	internal static int PixelStart(byte[] file) =>
		18 + file[0] + (file[1] == 1 ? BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(5)) * ((file[7] + 7) / 8) : 0);

	/// <summary>
	/// Checks that the image of a cut file holds the pixels of the whole file up to a point in the order of the file, and black
	/// pixels of one alpha after it, and gives the number of pixels that it kept.
	/// </summary>
	internal static int CountKeptPixels(RasterImage cut, RasterImage whole, byte[] file, string label)
	{
		bool top = (file[17] & 0x20) != 0;
		bool right = (file[17] & 0x10) != 0;

		int count = cut.Width * cut.Height;
		int kept = 0;

		int? emptyAlpha = null;

		for (int i = 0; i < count; i++)
		{
			int x = right ? cut.Width - 1 - (i % cut.Width) : i % cut.Width;
			int y = top ? i / cut.Width : cut.Height - 1 - (i / cut.Width);

			ReadOnlySpan<byte> pixel = cut.Pixels.Span.Slice(((y * cut.Width) + x) * 4, 4);

			if (kept == i && pixel.SequenceEqual(whole.Pixels.Span.Slice(((y * cut.Width) + x) * 4, 4)))
			{
				kept++;
				continue;
			}

			Assert.AreSequenceEqual(new byte[] { 0, 0, 0 }, pixel[..3].ToArray(), $"{label}: pixel {i} in the order of the file");

			emptyAlpha ??= pixel[3];
			Assert.AreEqual(emptyAlpha, pixel[3], $"{label}: the alpha of pixel {i} in the order of the file");
		}

		Assert.IsTrue(emptyAlpha is null or 0 or 255, $"{label}: a missing pixel has the alpha {emptyAlpha}");

		return kept;
	}

	private static byte[] Header(TgaKind kind, bool top, bool right, bool runLength, int idLength, int firstEntry)
	{
		byte[] header = new byte[18 + idLength];

		header[0] = (byte)idLength;
		header[1] = (byte)(kind.ColorMapped || kind.MapPresent ? 1 : 0);
		header[2] = (byte)((kind.ColorMapped ? 1 : kind.Gray ? 3 : 2) + (runLength ? 8 : 0));

		if (kind.ColorMapped || kind.MapPresent)
		{
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(3), (ushort)firstEntry);
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(5), (ushort)Palette.Length);

			header[7] = (byte)kind.MapBits;
		}

		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), Width);
		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), Height);

		header[16] = (byte)kind.Depth;
		header[17] = (byte)(kind.AlphaBits | (top ? 0x20 : 0) | (right ? 0x10 : 0));

		for (int i = 0; i < idLength; i++)
			header[18 + i] = (byte)(0xAA + i);

		return header;
	}

	private static byte[] ColorMap(TgaKind kind, int firstEntry)
	{
		List<byte> map = [];

		foreach (byte[] color in Palette)
		{
			switch (kind.MapBits)
			{
				case 24:
					map.AddRange([color[2], color[1], color[0]]);
					break;

				case 32:
					map.AddRange([color[2], color[1], color[0], color[3]]);
					break;

				default:
					int value = ((color[0] >> 3) << 10) | ((color[1] >> 3) << 5) | (color[2] >> 3) | (kind.AlphaBits > 0 ? 0x8000 : 0);
					map.AddRange([(byte)value, (byte)(value >> 8)]);
					break;
			}
		}

		return [.. map];
	}

	private static byte[] Store(TgaKind kind, int x, int y, int firstEntry)
	{
		byte[] pixel = Pixel(x, y);

		if (kind.ColorMapped)
			return [(byte)((((x * 2) + y) % Palette.Length) + firstEntry)];

		if (kind.Gray)
			return kind.Depth == 16 ? [pixel[0], pixel[3]] : [pixel[0]];

		switch (kind.Depth)
		{
			case 15 or 16:
				int value = ((pixel[0] >> 3) << 10) | ((pixel[1] >> 3) << 5) | (pixel[2] >> 3) | (kind.AlphaBits > 0 && pixel[3] >= 128 ? 0x8000 : 0);
				return [(byte)value, (byte)(value >> 8)];

			case 24:
				return [pixel[2], pixel[1], pixel[0]];

			default:
				return [pixel[2], pixel[1], pixel[0], pixel[3]];
		}
	}

	/// <summary>
	/// Packs the pixels into packets without regard to the rows: a run for three or more equal pixels in a row, and otherwise a
	/// raw packet whose length cycles through 1, 3 and 2 pixels, so every packet kind meets every position.
	/// </summary>
	internal static byte[] Pack(List<byte> pixelBytes, int bytesPerPixel)
	{
		int count = pixelBytes.Count / bytesPerPixel;
		List<byte> output = [];

		int[] rawLengths = [1, 3, 2];
		int cycle = 0;
		int index = 0;

		bool Same(int a, int b) => pixelBytes.GetRange(a * bytesPerPixel, bytesPerPixel).SequenceEqual(pixelBytes.GetRange(b * bytesPerPixel, bytesPerPixel));

		while (index < count)
		{
			int run = 1;

			while (index + run < count && run < 128 && Same(index, index + run))
				run++;

			if (run >= 3)
			{
				output.Add((byte)(0x80 | (run - 1)));
				output.AddRange(pixelBytes.GetRange(index * bytesPerPixel, bytesPerPixel));

				index += run;
				continue;
			}

			int raw = Math.Min(rawLengths[cycle++ % rawLengths.Length], count - index);

			output.Add((byte)(raw - 1));
			output.AddRange(pixelBytes.GetRange(index * bytesPerPixel, raw * bytesPerPixel));

			index += raw;
		}

		return [.. output];
	}
}
