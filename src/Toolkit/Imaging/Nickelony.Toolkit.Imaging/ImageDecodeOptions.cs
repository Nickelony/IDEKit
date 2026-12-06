namespace Nickelony.Toolkit.Imaging;

/// <summary>The bounds and choices of one decode of an image file.</summary>
/// <remarks>
/// A decoder reads the header first and refuses an image beyond the bounds before it allocates any pixel, so a few
/// kilobytes of data cannot allocate hundreds of megabytes. A host that reads larger textures sets its own
/// <see cref="MaxPixels"/>, which never lifts the limit of <see cref="RasterImage.MaxSize"/> on each side.
/// </remarks>
public sealed record ImageDecodeOptions
{
	private readonly int _maxPixels = 4096 * 4096;

	/// <summary>The options that every decode uses unless the caller gives its own.</summary>
	public static ImageDecodeOptions Default { get; } = new();

	/// <summary>
	/// The most pixels, as width times height, that the image may have; defaults to 16,777,216, an image 4096 pixels
	/// wide and 4096 high.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
	public int MaxPixels
	{
		get => _maxPixels;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxPixels = value;
		}
	}
}
