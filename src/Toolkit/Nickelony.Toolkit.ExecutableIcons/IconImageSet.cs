using System.Collections;

namespace Nickelony.Toolkit.ExecutableIcons;

/// <summary>The images of one icon, in the order the icon stores them.</summary>
public sealed class IconImageSet : IReadOnlyList<IconImage>
{
	private readonly IconImage[] _images;

	/// <summary>Creates a set of the given images.</summary>
	/// <param name="images">The images; at least one, and none <see langword="null"/>.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="images"/> is empty, holds a <see langword="null"/> image, or holds more than <see cref="MaxCount"/> images.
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

	/// <summary>Finds the image to show at a size: the smallest image that is at least that large, otherwise, the largest image.</summary>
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
