namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// Describes the best approximate occurrence of a query in a text: its edit distance and the characters it covers.
/// </summary>
/// <remarks>
/// <see cref="ApproximateMatcher.Find"/> returns one for every text, because the best
/// occurrence always exists. A host decides whether it counts as a match by comparing <see cref="Distance"/>
/// with a threshold of its own. The <see langword="default"/> value is distance 0 with an empty range at offset 0,
/// the result for an empty query, so unlike <c>default(<see cref="FuzzyMatch"/>)</c> it is not a "no match" value.
/// </remarks>
public readonly record struct ApproximateMatch
{
	/// <summary>
	/// Creates an occurrence that costs <paramref name="distance"/> and covers <paramref name="range"/>.
	/// </summary>
	/// <param name="distance">The cost of the occurrence, which is not negative.</param>
	/// <param name="range">The characters of the text that the occurrence covers.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="distance"/> is negative.</exception>
	public ApproximateMatch(int distance, MatchRange range)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(distance);

		Distance = distance;
		Range = range;
	}

	/// <summary>
	/// The cost of the occurrence, where <c>0</c> is an exact occurrence that starts at the start of the text
	/// or after whitespace; a lower distance is a better match.
	/// </summary>
	public int Distance { get; }

	/// <summary>
	/// The characters of the text that the occurrence covers, empty when it covers none, as for a query that resembles
	/// nothing in the text.
	/// </summary>
	public MatchRange Range { get; }
}
