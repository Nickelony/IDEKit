namespace Nickelony.Toolkit.TextDiff;

/// <summary>A replacement of one run of characters, as a diff produces it to stage or revert a hunk.</summary>
/// <param name="Start">The zero-based offset of the first replaced character.</param>
/// <param name="Length">The number of replaced characters; zero for an insertion.</param>
/// <param name="NewText">The text that takes the place of the run.</param>
public readonly record struct DiffEdit(int Start, int Length, string NewText)
{
	/// <summary>Returns <paramref name="text"/> with the run replaced.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="Start"/> or <see cref="Length"/> is negative, or the run ends after the end of
	/// <paramref name="text"/>.
	/// </exception>
	public string ApplyTo(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentOutOfRangeException.ThrowIfLessThan(Start, 0);
		ArgumentOutOfRangeException.ThrowIfNegative(Length);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(Start + Length, text.Length, nameof(Length));

		return string.Concat(text.AsSpan(0, Start), NewText, text.AsSpan(Start + Length));
	}
}
