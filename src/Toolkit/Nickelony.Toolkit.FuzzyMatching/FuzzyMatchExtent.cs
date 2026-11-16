namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// The span from the first to the last matched character of the label and of the description of a match.
/// </summary>
/// <remarks>
/// A host that ranks many matches reads the extent to break a tie without the ranges,
/// which <see cref="FuzzyMatcher.TryMatch"/> allocates. A part the query did not match has a range of length <c>0</c>,
/// and the <see langword="default"/> value holds two such ranges.
/// </remarks>
public readonly record struct FuzzyMatchExtent
{
	/// <summary>
	/// Creates an extent from the spans of the matched characters of the label and of the description.
	/// </summary>
	/// <param name="label">The span of the matched characters of the label.</param>
	/// <param name="description">The span of the matched characters of the description.</param>
	public FuzzyMatchExtent(MatchRange label, MatchRange description)
	{
		Label = label;
		Description = description;
	}

	/// <summary>
	/// The span of the matched characters of the label, which includes the characters between two matched runs.
	/// </summary>
	public MatchRange Label { get; }

	/// <summary>
	/// The span of the matched characters of the description, which includes the characters between two matched runs.
	/// </summary>
	public MatchRange Description { get; }
}
