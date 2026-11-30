using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Tga;

/// <summary>The fields of the 18-byte header of a TGA file, and the questions that the decoder and the detection ask of them.</summary>
/// <param name="IdLength">The bytes of the identification field that follows the header.</param>
/// <param name="ColorMapType">0 for no color map and 1 for one.</param>
/// <param name="ImageType">The type of the image: 1, 2 and 3 are uncompressed color-mapped, true-color and grayscale, and 9, 10 and 11 their run-length coded forms.</param>
/// <param name="ColorMapFirst">The index of the first color map entry that the file stores.</param>
/// <param name="ColorMapLength">The number of color map entries.</param>
/// <param name="ColorMapEntryBits">The bits of one color map entry.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="PixelDepth">The bits of one pixel.</param>
/// <param name="Descriptor">The alpha bits in the low four bits, and the origin in bits 4 and 5.</param>
internal readonly record struct TgaHeader(
	int IdLength,
	int ColorMapType,
	int ImageType,
	int ColorMapFirst,
	int ColorMapLength,
	int ColorMapEntryBits,
	int Width,
	int Height,
	int PixelDepth,
	int Descriptor
)
{
	internal const int Length = 18;

	/// <summary>Whether the image is run-length coded.</summary>
	internal bool IsRunLength => ImageType >= 9;

	/// <summary>Whether the pixels are indexes into the color map.</summary>
	internal bool IsColorMapped => ImageType is 1 or 9;

	/// <summary>Whether the pixels are one gray value, with an alpha value at 16 bits.</summary>
	internal bool IsGray => ImageType is 3 or 11;

	/// <summary>The bits of a pixel that the descriptor says are alpha; a pixel with none is opaque whatever its bytes hold.</summary>
	internal int AlphaBits => Descriptor & 0x0F;

	/// <summary>Whether the first pixel stored is in the top row.</summary>
	internal bool StartsAtTop => (Descriptor & 0x20) != 0;

	/// <summary>Whether the first pixel stored is in the rightmost column.</summary>
	internal bool StartsAtRight => (Descriptor & 0x10) != 0;

	/// <summary>The bytes that one stored pixel takes.</summary>
	internal int BytesPerPixel => (PixelDepth + 7) / 8;

	/// <summary>Reads the header from the first 18 bytes of a file.</summary>
	internal static TgaHeader Read(ReadOnlySpan<byte> data) =>
		new(
			IdLength: data[0],
			ColorMapType: data[1],
			ImageType: data[2],
			ColorMapFirst: BinaryPrimitives.ReadUInt16LittleEndian(data[3..]),
			ColorMapLength: BinaryPrimitives.ReadUInt16LittleEndian(data[5..]),
			ColorMapEntryBits: data[7],
			Width: BinaryPrimitives.ReadUInt16LittleEndian(data[12..]),
			Height: BinaryPrimitives.ReadUInt16LittleEndian(data[14..]),
			PixelDepth: data[16],
			Descriptor: data[17]
		);

	/// <summary>
	/// Tells whether the fields make sense for a TGA file, which is the only evidence a file has, because the format
	/// has no signature at its start: a color map that is none or one, an image type that exists, a size above zero and a depth that
	/// a pixel can have.
	/// </summary>
	internal bool LooksValid()
	{
		if (ColorMapType > 1 || ImageType is not (1 or 2 or 3 or 9 or 10 or 11))
			return false;

		// A map that the file stores may start at any entry, and a true-color file may state a map of no entry, so only a map that
		// an image reads is asked to hold entries of a width a color can have.
		if (ColorMapType == 1 && ColorMapLength > 0 && ColorMapEntryBits is 0 or > 32)
			return false;

		if (IsColorMapped && (ColorMapType != 1 || ColorMapLength == 0))
			return false;

		return Width != 0 && Height != 0 && PixelDepth is 8 or 15 or 16 or 24 or 32;
	}
}
