namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// A matched candidate as <see cref="FuzzyCandidateComparer{T}"/> reads it: its texts and how the query matched them.
/// </summary>
public readonly record struct FuzzyCandidate
{
	/// <summary>Creates a candidate from its texts and the score, kind and extent that a match gave them.</summary>
	/// <param name="label">The primary text of the candidate.</param>
	/// <param name="description">The secondary text of the candidate, or <see langword="null"/> for none.</param>
	/// <param name="score">The score of the match; <c>0</c> for a candidate the query did not match.</param>
	/// <param name="kind">The kind of the match.</param>
	/// <param name="extent">The span of the matched characters of each part.</param>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public FuzzyCandidate(string label, string? description, int score, FuzzyMatchKind kind, FuzzyMatchExtent extent)
	{
		ArgumentNullException.ThrowIfNull(label);

		Label = label;
		Description = description;
		Score = score;
		Kind = kind;
		Extent = extent;
	}

	/// <summary>Creates a candidate whose score, kind and extent come from <paramref name="match"/>.</summary>
	/// <param name="label">The primary text of the candidate.</param>
	/// <param name="description">The secondary text of the candidate, or <see langword="null"/> for none.</param>
	/// <param name="match">The match that <see cref="IFuzzyMatcher.TryMatch"/> returned for the two texts.</param>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public FuzzyCandidate(string label, string? description, FuzzyMatch match)
		: this(label, description, score: match.Score, kind: match.Kind, extent: ExtentOf(match)) { }

	/// <summary>The primary text of the candidate.</summary>
	public string Label { get; }

	/// <summary>The secondary text of the candidate, or <see langword="null"/> for none.</summary>
	public string? Description { get; }

	/// <summary>The score of the match; <c>0</c> for a candidate the query did not match.</summary>
	public int Score { get; }

	/// <summary>The kind of the match.</summary>
	public FuzzyMatchKind Kind { get; }

	/// <summary>The span of the matched characters of the label and of the description.</summary>
	public FuzzyMatchExtent Extent { get; }

	private static FuzzyMatchExtent ExtentOf(FuzzyMatch match) => new(SpanOf(match.LabelRanges), SpanOf(match.DescriptionRanges));

	private static MatchRange SpanOf(IReadOnlyList<MatchRange> ranges) =>
		ranges.Count == 0 ? default : new MatchRange(ranges[0].Offset, ranges[^1].EndOffset - ranges[0].Offset);
}
