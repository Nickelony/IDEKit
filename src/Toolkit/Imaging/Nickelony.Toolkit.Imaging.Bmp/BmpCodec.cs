using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp;

/// <summary>
/// Converts a <see cref="RasterImage"/> to and from the bytes of a BMP file, or of a bare device-independent
/// bitmap, in managed code on any platform.
/// </summary>
/// <remarks>
/// <para>
/// A device-independent bitmap (DIB) is a BMP file without its 14-byte file header: the header, the palette and the
/// pixel rows that the clipboard format <c>CF_DIB</c> and the images of an icon store. The members with <c>Dib</c> in
/// their name read and write that form.
/// </para>
/// <para>
/// The decoder reads the headers of 12, 40, 52, 56, 108 and 124 bytes at the depths 1, 4, 8, 16, 24 and 32, bottom-up or
/// top-down, with bit field masks and the run-length coding RLE4 and RLE8. It reads the alpha channel that an alpha mask
/// states. A 32-bit bitmap with no masks has a fourth byte that some writers fill with alpha and the rest leave zero, so
/// the decoder reads it as alpha where some byte is above zero, and takes the bitmap as opaque otherwise. It ignores the
/// color management fields of the later headers, so it takes the values as sRGB. A pixel that RLE coding never writes is
/// transparent. It refuses the JPEG and PNG compressions.
/// </para>
/// <para>
/// The encoder writes 24 bits per pixel for an image with no transparent pixel, and 32 bits per pixel under a version 4
/// header with an alpha mask otherwise.
/// </para>
/// <para>
/// The members are static, and <see cref="Instance"/> is the same codec as an <see cref="IImageCodec"/>, for the
/// list that <see cref="ImageReaderOperations"/> tries.
/// </para>
/// </remarks>
public sealed class BmpCodec : IImageCodec
{
	private BmpCodec() { }

	/// <summary>The codec as an <see cref="IImageCodec"/>, for a host that lists the formats it reads.</summary>
	public static IImageCodec Instance { get; } = new BmpCodec();

	/// <summary>The fewest bytes from the start of a file that <see cref="CanRead"/> needs: the file header and the size of the bitmap header.</summary>
	public static int MinHeaderLength => 18;

	/// <summary>Tests whether the data starts with the signature of a BMP file and the size of a bitmap header that this codec reads.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns><see langword="true"/> when the data looks like a BMP file.</returns>
	public static bool CanRead(ReadOnlySpan<byte> data) =>
		data.Length >= MinHeaderLength
		&& data[0] == (byte)'B'
		&& data[1] == (byte)'M'
		&& BinaryPrimitives.ReadUInt32LittleEndian(data[14..]) is 12 or 40 or 52 or 56 or 108 or 124;

	/// <summary>Reads the pixels of a BMP file whose image has at most <see cref="RasterImage.DefaultMaxPixels"/> pixels.</summary>
	/// <param name="bmpBytes">The complete content of the file.</param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no BMP file, the file is truncated or damaged, it uses a form that this codec does not read, or the
	/// image is larger than <see cref="RasterImage.MaxSize"/> or has more than <see cref="RasterImage.DefaultMaxPixels"/> pixels.
	/// </exception>
	public static RasterImage Decode(ReadOnlySpan<byte> bmpBytes) => BmpDecoder.DecodeFile(bmpBytes, RasterImage.DefaultMaxPixels);

	/// <summary>Reads the pixels of a BMP file whose image has at most the given number of pixels.</summary>
	/// <param name="bmpBytes">The complete content of the file.</param>
	/// <param name="maxPixels">
	/// The most pixels, as width times height, that the image may have. The decoder reads the header and refuses
	/// a larger image before it allocates any pixel.
	/// </param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is less than 1.</exception>
	/// <exception cref="InvalidDataException">
	/// The bytes are no BMP file, the file is truncated or damaged, it uses a form that this codec does not read, or the
	/// image is larger than <see cref="RasterImage.MaxSize"/> or has more than <paramref name="maxPixels"/> pixels.
	/// </exception>
	public static RasterImage Decode(ReadOnlySpan<byte> bmpBytes, int maxPixels)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxPixels, 1);
		return BmpDecoder.DecodeFile(bmpBytes, maxPixels);
	}

	/// <summary>Reads the pixels of a bitmap that has no file header, within <see cref="RasterImage.DefaultMaxPixels"/> pixels.</summary>
	/// <param name="dib">The bitmap, starting at its header. Bytes after the pixel data are ignored.</param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="InvalidDataException">
	/// The bitmap is truncated or damaged, it uses a form that this codec does not read, or the image is larger than
	/// <see cref="RasterImage.MaxSize"/> or has more than <see cref="RasterImage.DefaultMaxPixels"/> pixels.
	/// </exception>
	public static RasterImage DecodeDib(ReadOnlySpan<byte> dib) => BmpDecoder.DecodeDib(dib, RasterImage.DefaultMaxPixels, out _);

	/// <summary>Reads the pixels of a bitmap that has no file header, and says where its data ends.</summary>
	/// <param name="dib">The bitmap, starting at its header.</param>
	/// <param name="maxPixels">The most pixels, as width times height, that the image may have.</param>
	/// <param name="length">
	/// Receives the number of bytes from the start of <paramref name="dib"/> to the end of the pixel data, so a caller
	/// that stores more after the bitmap, such as the mask of an icon image, finds it there.
	/// </param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is less than 1.</exception>
	/// <exception cref="InvalidDataException">
	/// The bitmap is truncated or damaged, it uses a form that this codec does not read, or the image is larger than
	/// <see cref="RasterImage.MaxSize"/> or has more than <paramref name="maxPixels"/> pixels.
	/// </exception>
	public static RasterImage DecodeDib(ReadOnlySpan<byte> dib, int maxPixels, out int length)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxPixels, 1);
		return BmpDecoder.DecodeDib(dib, maxPixels, out length);
	}

	/// <summary>Writes the pixels of an image as a BMP file.</summary>
	/// <param name="image">The image to write.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static byte[] Encode(RasterImage image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return BmpWriter.Encode(image, withFileHeader: true);
	}

	/// <summary>Writes the pixels of an image as a bitmap with no file header.</summary>
	/// <param name="image">The image to write.</param>
	/// <returns>The header and the pixel rows, which is the content of a <c>CF_DIB</c> clipboard format.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static byte[] EncodeDib(RasterImage image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return BmpWriter.Encode(image, withFileHeader: false);
	}

	/// <inheritdoc/>
	int IImageReader.MinHeaderLength => MinHeaderLength;

	/// <inheritdoc/>
	bool IImageReader.CanRead(ReadOnlySpan<byte> data) => CanRead(data);

	/// <inheritdoc/>
	RasterImage IImageReader.Decode(ReadOnlySpan<byte> data, int maxPixels) => Decode(data, maxPixels);

	/// <inheritdoc/>
	byte[] IImageCodec.Encode(RasterImage image) => Encode(image);
}
