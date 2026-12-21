using Nickelony.Toolkit.Imaging;

namespace Nickelony.Toolkit.Testing;

/// <summary>Reads the image of a decode that a test expects to succeed, or to keep the part of a file that is cut short.</summary>
internal static class ImageDecodeResultTestExtensions
{
	/// <summary>Gives the image, and fails the test with the outcome and its message when the decode did not succeed.</summary>
	internal static RasterImage GetImage(this ImageDecodeResult result) =>
		result.Succeeded ? result.Image : throw new AssertFailedException($"The decode did not succeed: {result.Outcome}. {result.Message}");

	/// <summary>
	/// Decodes a file that is cut short, checks that the decoder keeps its part as an incomplete image and that the list helper
	/// throws with the same message, and gives the image.
	/// </summary>
	internal static RasterImage DecodeIncomplete(this IImageDecoder decoder, byte[] data, string label = "")
	{
		ImageDecodeResult result = decoder.Decode(data, ImageDecodeOptions.Default);

		Assert.AreEqual(ImageDecodeOutcome.Incomplete, result.Outcome, $"{label}: {result.Message}");
		Assert.IsFalse(result.Succeeded, label);
		Assert.IsTrue(result.HasImage, label);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message), label);
		Assert.AreEqual((result.Image.Width, result.Image.Height), (result.Width, result.Height), label);

		InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => ImageDecoderOperations.Decode([decoder], data), label);

		Assert.AreEqual(result.Message, thrown.Message, label);

		return result.Image;
	}
}
