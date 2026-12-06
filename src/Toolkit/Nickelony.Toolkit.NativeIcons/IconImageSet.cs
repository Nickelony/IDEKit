using System.Collections;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>The images of one icon, in the order the icon stores them.</summary>
public sealed class IconImageSet : IReadOnlyList<IconImage>
{
	private readonly IconImage[] _images;

	/// <summary>Creates a set of the given images.</summary>
	/// <param name="images">The images; at least one, and none <see langword="null"/>.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="images"/> is empty, holds a <see langword="null"/> image,
	/// or holds more than <see cref="MaxCount"/> images.
	/// </exception>
	public IconImageSet(IEnumerable<IconImage> images)
	{
		ArgumentNullException.ThrowIfNull(images);

		_images = [.. images];

		if (_images.Length is 0 or > ushort.MaxValue)
			throw new ArgumentException($"An icon holds from 1 to {MaxCount} images.", nameof(images));

		if (Array.IndexOf(_images, null) >= 0)
			throw new ArgumentException("An icon holds no null image.", nameof(images));
	}

	/// <summary>The most images one icon holds, which is the bound of the 16-bit count in an ICO file.</summary>
	public static int MaxCount => ushort.MaxValue;

	/// <inheritdoc/>
	public int Count => _images.Length;

	/// <inheritdoc/>
	public IconImage this[int index] => _images[index];

	/// <summary>
	/// Finds the image to show at a size: the smallest image that is at least that large, otherwise, the largest image.
	/// </summary>
	/// <param name="size">The edge of the square the image is shown in, in pixels.</param>
	/// <returns>The image; of several of the same size, the one with the greatest color depth.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is less than 1.</exception>
	public IconImage FindBestFit(int size)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);

		IconImage best = _images[0];

		for (int i = 1; i < _images.Length; i++)
		{
			if (IsBetter(_images[i], best, size))
				best = _images[i];
		}

		return best;
	}

	/// <summary>Builds an icon with one square image for each size, from the images of this icon.</summary>
	/// <param name="sizes">The edges of the images to produce, in pixels.</param>
	/// <param name="allowUpscaling">
	/// Whether a size above the largest square image may be produced by enlarging that image;
	/// the default is <see langword="false"/>, which reports such a size as missing.
	/// </param>
	/// <returns>The new icon, the sizes that could not be produced and the sizes that were enlarged.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="sizes"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="sizes"/> is empty.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// A size is outside the range from 1 to <see cref="RasterImage.MaxSize"/>.
	/// </exception>
	/// <exception cref="InvalidDataException">An image that has to be scaled holds damaged data.</exception>
	/// <remarks>
	/// A size takes the image
	/// of exactly that size when this icon has one, with its stored bytes unchanged. Otherwise, it takes the smallest
	/// larger square image, scaled down with <see cref="RasterImage.Resize"/>, which keeps the detail
	/// of a small image that was drawn by hand. A non-square image feeds no size. Of several images of one size,
	/// the deepest one is used. A size that this method produces by scaling is stored as PNG;
	/// <see cref="ApplicationIconWriter"/> stores the sizes below 256 of a Windows target as bitmaps.
	/// </remarks>
	public IconResizeResult ResizeTo(IEnumerable<int> sizes, bool allowUpscaling = false)
	{
		ArgumentNullException.ThrowIfNull(sizes);

		int[] wanted = [.. sizes];

		if (wanted.Length == 0)
			throw new ArgumentException("At least one size is needed.", nameof(sizes));

		foreach (int size in wanted)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(size, 1, nameof(sizes));
			ArgumentOutOfRangeException.ThrowIfGreaterThan(size, RasterImage.MaxSize, nameof(sizes));
		}

		return IconSizeResolver.Resolve(this, wanted, allowUpscaling);
	}

	/// <inheritdoc/>
	public IEnumerator<IconImage> GetEnumerator() => ((IEnumerable<IconImage>)_images).GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	private static bool IsBetter(IconImage candidate, IconImage current, int size)
	{
		int candidateEdge = Math.Max(candidate.Width, candidate.Height);
		int currentEdge = Math.Max(current.Width, current.Height);

		bool candidateFits = candidateEdge >= size;
		bool currentFits = currentEdge >= size;

		if (candidateFits != currentFits)
			return candidateFits;

		if (candidateEdge != currentEdge)
			return candidateFits ? candidateEdge < currentEdge : candidateEdge > currentEdge;

		return candidate.BitsPerPixel > current.BitsPerPixel;
	}
}
