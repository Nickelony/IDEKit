namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Picks, for each requested size, the image of an icon to use: an exact one, a scaled-down larger one, or a scaled-up
/// smaller one.
/// </summary>
internal static class IconSizeResolver
{
	internal static IconResizeResult Resolve(IconImageSet source, IReadOnlyList<int> sizes, bool allowUpscaling)
	{
		// One square image for each edge, the deepest where several share one; a non-square image can feed no size.
		SortedDictionary<int, IconImage> byEdge = [];

		foreach (IconImage image in source)
		{
			if (image.Width == image.Height && (!byEdge.TryGetValue(image.Width, out IconImage? kept) || image.BitsPerPixel > kept.BitsPerPixel))
				byEdge[image.Width] = image;
		}

		Dictionary<int, RasterImage> decoded = [];

		List<IconImage> produced = [];

		List<int> missing = [];
		List<int> upscaled = [];

		foreach (int size in sizes.Distinct().Order())
		{
			if (byEdge.TryGetValue(size, out IconImage? exact))
			{
				produced.Add(exact);
				continue;
			}

			int larger = byEdge.Keys.FirstOrDefault(edge => edge > size);

			if (larger != 0)
			{
				produced.Add(IconImage.FromPng(Decode(byEdge[larger], decoded).Resize(width: size, height: size)));
				continue;
			}

			if (!allowUpscaling || byEdge.Count == 0)
			{
				missing.Add(size);
				continue;
			}

			int largest = byEdge.Keys.Max();

			produced.Add(IconImage.FromPng(Decode(byEdge[largest], decoded).Resize(width: size, height: size)));
			upscaled.Add(size);
		}

		return new IconResizeResult(produced.Count == 0 ? null : new IconImageSet(produced), missing, upscaled);
	}

	private static RasterImage Decode(IconImage image, Dictionary<int, RasterImage> cache)
	{
		if (!cache.TryGetValue(image.Width, out RasterImage? raster))
			cache[image.Width] = raster = image.Decode();

		return raster;
	}
}
