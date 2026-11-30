namespace Nickelony.Toolkit.Imaging;

/// <summary>Reads and writes the image of one file format.</summary>
/// <remarks>
/// A codec exists for a raster format, whose file holds one image. A document format that holds layers has a
/// reader only, because a file with its flattened image alone would be a lossy export that passes for the format.
/// </remarks>
public interface IImageCodec : IImageReader
{
	/// <summary>Writes the pixels of an image as a file of this format.</summary>
	/// <param name="image">The image to write.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	byte[] Encode(RasterImage image);
}
