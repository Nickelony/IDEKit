namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// Describes how a query matched a candidate: its score, its kind and the matched characters of the label
/// and the description.
/// </summary>
/// <remarks>
/// A range covers a run of consecutive matched characters, so a host highlights a range
/// as one span. Both lists are empty when the query matched nothing in that part. The <see langword="default"/> value,
/// which <see cref="FuzzyMatcher.TryMatch"/> returns for no match, holds empty lists
/// and the kind <see cref="FuzzyMatchKind.None"/>. Record equality compares the two lists by reference.
/// </remarks>
public readonly record struct FuzzyMatch
{
	private readonly IReadOnlyList<MatchRange>? _labelRanges;
	private readonly IReadOnlyList<MatchRange>? _descriptionRanges;

	/// <summary>
	/// Creates a match from its score, its kind and the matched ranges of each part of the candidate.
	/// </summary>
	/// <param name="score">
	/// The rank of the match. A higher score is a better match, and the score of a match is always positive.
	/// </param>
	/// <param name="kind">Which part of the candidate the query matched.</param>
	/// <param name="labelRanges">The matched characters of the label, as ascending ranges that never touch.</param>
	/// <param name="descriptionRanges">
	/// The matched characters of the description, as ascending ranges that never touch.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="labelRanges"/> or <paramref name="descriptionRanges"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="score"/> is not positive, or <paramref name="kind"/> is <see cref="FuzzyMatchKind.None"/>
	/// or not a defined value.
	/// </exception>
	public FuzzyMatch(int score, FuzzyMatchKind kind, IReadOnlyList<MatchRange> labelRanges, IReadOnlyList<MatchRange> descriptionRanges)
	{
		ArgumentNullException.ThrowIfNull(labelRanges);
		ArgumentNullException.ThrowIfNull(descriptionRanges);

		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(score);

		if (kind == FuzzyMatchKind.None || !Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, "A match has a defined kind other than None.");

		Score = score;
		Kind = kind;

		_labelRanges = labelRanges;
		_descriptionRanges = descriptionRanges;
	}

	/// <summary>
	/// The rank of the match. A higher score is a better match, and the score of a match is always positive.
	/// </summary>
	public int Score { get; }

	/// <summary>Which part of the candidate the query matched, which ranks a match before its score does.</summary>
	public FuzzyMatchKind Kind { get; }

	/// <summary>The matched characters of the label, as ascending ranges that never touch.</summary>
	public IReadOnlyList<MatchRange> LabelRanges => _labelRanges ?? [];

	/// <summary>The matched characters of the description, as ascending ranges that never touch.</summary>
	public IReadOnlyList<MatchRange> DescriptionRanges => _descriptionRanges ?? [];
}
