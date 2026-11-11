namespace Nickelony.Toolkit.Icons.Host;

/// <summary>Converts the pixel layouts that the operating systems hand out into the straight alpha of a <see cref="RasterImage"/>.</summary>
internal static class PixelOperations
{
	/// <summary>Turns one pixel with premultiplied color into one with straight alpha.</summary>
	/// <param name="premultiplied">The red, green, blue and alpha bytes, where the color is already scaled by the alpha.</param>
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
