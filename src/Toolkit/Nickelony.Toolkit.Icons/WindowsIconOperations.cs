namespace Nickelony.Toolkit.Icons;

/// <summary>Chooses how the images of an icon are stored for a Windows target.</summary>
internal static class WindowsIconOperations
{
	/// <summary>Stores every image below the largest ICO size as a bitmap and the largest size as PNG.</summary>
	/// <exception cref="InvalidDataException">An image has to be converted and holds damaged data.</exception>
	/// <remarks>
	/// Windows versions before Vista read only the bitmap form, and the shell reads a PNG image of 256 pixels from Vista on, so the smaller sizes
	/// keep the form that every reader handles and only the largest size, where a bitmap is big, is compressed.
	/// </remarks>
	internal static IconImageSet Prepare(IconImageSet icon)
	{
		List<IconImage> prepared = [];

		foreach (IconImage image in icon)
		{
			bool large = image.Width >= IconFileCodec.MaxImageSize || image.Height >= IconFileCodec.MaxImageSize;

			if (large == image.IsPng)
				prepared.Add(image);
			else
				prepared.Add(large ? IconImage.FromPng(image.Decode()) : IconImage.FromBitmap(image.Decode()));
		}

		return new IconImageSet(prepared);
	}
}
