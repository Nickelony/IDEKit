namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Describes the lines whose colors an <see cref="ILineColorSource"/> changed.</summary>
public sealed class LineColorsChangedEventArgs : EventArgs
{
	/// <param name="firstLineIndex">The zero-based index of the first line that changed.</param>
	/// <param name="lastLineIndex">
	/// The zero-based index of the last line that changed, which is not before the first.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="firstLineIndex"/> is negative,
	/// or <paramref name="lastLineIndex"/> is before <paramref name="firstLineIndex"/>.
	/// </exception>
	public LineColorsChangedEventArgs(int firstLineIndex, int lastLineIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(firstLineIndex);
		ArgumentOutOfRangeException.ThrowIfLessThan(lastLineIndex, firstLineIndex);

		FirstLineIndex = firstLineIndex;
		LastLineIndex = lastLineIndex;
	}

	/// <summary>The zero-based index of the first line that changed.</summary>
	public int FirstLineIndex { get; }

	/// <summary>The zero-based index of the last line that changed.</summary>
	public int LastLineIndex { get; }
}
