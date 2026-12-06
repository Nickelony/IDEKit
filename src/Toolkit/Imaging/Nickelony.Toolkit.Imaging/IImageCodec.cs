namespace Nickelony.Toolkit.Imaging;

/// <summary>Decodes and encodes the image of one file format.</summary>
/// <remarks>
/// A codec exists for a raster format, whose file holds one image. A document format that holds layers has a
/// decoder only, because a file with its flattened image alone would be a lossy export that passes for the format.
/// Members added after 1.0 arrive as default interface members, so a codec that the host wrote keeps compiling.
/// </remarks>
public interface IImageCodec : IImageDecoder
{
	/// <summary>Encodes the pixels of an image as a file of this format.</summary>
	/// <param name="image">The image to encode.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	byte[] Encode(RasterImage image);
}
