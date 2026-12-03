using Nickelony.Toolkit.Imaging;

namespace Nickelony.Toolkit.Testing;

/// <summary>Reads the image of a decode that a test expects to succeed.</summary>
internal static class ImageDecodeResultTestExtensions
{
	/// <summary>Gives the image, and fails the test with the outcome and its message when the decode gave none.</summary>
	internal static RasterImage GetImage(this ImageDecodeResult result) =>
		result.Image ?? throw new AssertFailedException($"The decode gave no image: {result.Outcome}. {result.Message}");
}
