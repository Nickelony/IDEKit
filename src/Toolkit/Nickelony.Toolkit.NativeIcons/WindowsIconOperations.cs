namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Chooses how the images of an icon are stored for a Windows target.</summary>
internal static class WindowsIconOperations
{
	/// <summary>
	/// Reads every image, and stores each image below the largest ICO size as a bitmap and the largest size as PNG.
	/// </summary>
	/// <exception cref="InvalidDataException">
	/// An image holds damaged data, so it cannot be read, or a stated size differs from its data.
	/// </exception>
	/// <remarks>
	/// Windows versions before Vista read only the bitmap form, and the shell reads a PNG image of 256
	/// pixels from Vista on, so the smaller sizes keep the form that every reader handles and only the largest size,
	/// where a bitmap is big, is compressed. An image that already has its form is read as well, so a damaged source
	/// image fails the target as it does an ICNS file, and never reaches a file.
	/// </remarks>
	internal static IconImageSet Prepare(IconImageSet icon)
	{
		List<IconImage> prepared = [];

		foreach (IconImage image in icon)
		{
			RasterImage pixels = Read(image);
			bool large = image.Width >= IconFileCodec.MaxImageSize || image.Height >= IconFileCodec.MaxImageSize;

			if (large == image.IsPng)
				prepared.Add(image);
			else
				prepared.Add(large ? IconImage.FromPng(pixels) : IconImage.FromBitmap(pixels));
		}

		return new IconImageSet(prepared);
	}

	private static RasterImage Read(IconImage image)
	{
		try
		{
			return image.Decode();
		}
		catch (InvalidDataException exception)
		{
			throw new InvalidDataException($"The image of {image.Width} by {image.Height} pixels cannot be read: {exception.Message}", exception);
		}
	}
}
