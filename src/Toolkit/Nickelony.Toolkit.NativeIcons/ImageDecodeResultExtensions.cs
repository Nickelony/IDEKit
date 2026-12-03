namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Turns a decode that gave no image into the exception that the readers of an icon throw.</summary>
internal static class ImageDecodeResultExtensions
{
	/// <summary>Gives the image of a decode.</summary>
	/// <exception cref="InvalidDataException">The decode gave no image, because the data is of another format, in a form that is not read, or too large.</exception>
	internal static RasterImage GetImageOrThrow(this ImageDecodeResult result) =>
		result.Image ?? throw new InvalidDataException(result.Message ?? $"The image data could not be read: {result.Outcome}.");
}
