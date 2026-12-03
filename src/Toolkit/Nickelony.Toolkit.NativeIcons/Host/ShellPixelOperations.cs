namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Converts the pixel layouts that the operating systems hand out into the straight alpha
/// of a <see cref="RasterImage"/>.
/// </summary>
internal static class ShellPixelOperations
{
	/// <summary>Cuts the top-left rectangle out of an image when every non-transparent pixel lies inside it.</summary>
	/// <returns>
	/// The rectangle, or the image itself when the rectangle does not fit inside it or a non-transparent pixel lies
	/// outside the rectangle.
	/// </returns>
	internal static RasterImage CropToTopLeft(RasterImage image, int width, int height)
	{
		if (width > image.Width || height > image.Height || (width == image.Width && height == image.Height))
			return image;

		ReadOnlySpan<byte> source = image.Pixels.Span;
		bool visible = false;

		for (int y = 0; y < image.Height; y++)
		{
			for (int x = 0; x < image.Width; x++)
			{
				if (source[(((y * image.Width) + x) * 4) + 3] == 0)
					continue;

				if (x >= width || y >= height)
					return image;

				visible = true;
			}
		}

		if (!visible)
			return image;

		byte[] cropped = new byte[width * height * 4];

		for (int y = 0; y < height; y++)
			source.Slice(y * image.Width * 4, width * 4).CopyTo(cropped.AsSpan(y * width * 4));

		return new RasterImage(width, height, cropped);
	}

	/// <summary>Turns one pixel with premultiplied color into one with straight alpha.</summary>
	/// <param name="premultiplied">
	/// The red, green, blue and alpha bytes, where the color is already scaled by the alpha.
	/// </param>
	/// <param name="straight">Receives the red, green, blue and alpha bytes with unscaled color.</param>
	internal static void Unpremultiply(ReadOnlySpan<byte> premultiplied, Span<byte> straight)
	{
		byte alpha = premultiplied[3];

		if (alpha == 0)
		{
			straight.Clear();
			return;
		}

		for (int channel = 0; channel < 3; channel++)
			straight[channel] = (byte)Math.Min(255, ((premultiplied[channel] * 255) + (alpha / 2)) / alpha);

		straight[3] = alpha;
	}
}
