namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Turns a decode that gave no image into the exception that the readers of an icon throw.</summary>
internal static class ImageDecodeResultExtensions
{
	/// <summary>Gives the image of a decode that succeeded.</summary>
	/// <exception cref="InvalidDataException">
	/// The decode gave no whole image, because the data is of another format, in a form that is not read, too large, or cut short.
	/// </exception>
	internal static RasterImage GetImageOrThrow(this ImageDecodeResult result) =>
		result.Succeeded ? result.Image : throw new InvalidDataException(result.Message ?? $"The image data could not be read: {result.Outcome}.");
}
