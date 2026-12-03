namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Orders matched candidates best first, by the rules of VS Code's Quick Open.</summary>
/// <typeparam name="T">The type of the items to order.</typeparam>
/// <remarks>
/// <para>
/// A better kind orders first, then a higher score, then the tie-breaker
/// of the host. After those, the first of these rules that tells two candidates apart decides:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A more compact match of the label, for candidates of the <see cref="FuzzyMatchKind.Label"/> kind.
/// </description>
/// </item>
/// <item>
/// <description>
/// A shorter label, for candidates of the <see cref="FuzzyMatchKind.Label"/> kind or a higher one.
/// </description>
/// </item>
/// <item><description>A match in the label, before a match in the description alone.</description></item>
/// <item>
/// <description>
/// A shorter distance between the first and the last matched character, when both candidates have a match.
/// </description>
/// </item>
/// <item><description>A shorter text, which is the label and the description together.</description></item>
/// <item><description>The label that sorts first, ignoring case.</description></item>
/// </list>
/// <para>
/// Two candidates that no rule tells apart compare equal, so a stable sort keeps the order of the host.
/// </para>
/// <para>
/// The comparer holds only its two arguments, so it is thread-safe when the selector and the tie-breaker are.
/// </para>
/// </remarks>
public sealed class FuzzyCandidateComparer<T> : IComparer<T>
{
	private readonly Func<T, FuzzyCandidate> _selector;
	private readonly IComparer<T>? _tieBreaker;

	/// <summary>
	/// Creates a comparer that orders items by the candidate that <paramref name="selector"/> reads from each one.
	/// </summary>
	/// <param name="selector">Reads the candidate of an item.</param>
	/// <param name="tieBreaker">
	/// Orders two items of equal kind and score before the remaining rules, as the recency of an item
	/// does in a quick pick, or <see langword="null"/> for none.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
	public FuzzyCandidateComparer(Func<T, FuzzyCandidate> selector, IComparer<T>? tieBreaker = null)
	{
		ArgumentNullException.ThrowIfNull(selector);

		_selector = selector;
		_tieBreaker = tieBreaker;
	}

	/// <inheritdoc/>
	public int Compare(T? left, T? right)
	{
		if (left is null || right is null)
			return (left is null ? 0 : 1) - (right is null ? 0 : 1);

		FuzzyCandidate first = _selector(left);
		FuzzyCandidate second = _selector(right);

		if (first.Kind != second.Kind)
			return second.Kind.CompareTo(first.Kind);

		if (first.Score != second.Score)
			return second.Score.CompareTo(first.Score);

		int byTieBreaker = _tieBreaker?.Compare(left, right) ?? 0;

		return byTieBreaker != 0 ? byTieBreaker : CompareByRule(first, second);
	}

	private static int CompareByRule(FuzzyCandidate left, FuzzyCandidate right)
	{
		MatchRange leftLabel = left.Extent.Label;
		MatchRange rightLabel = right.Extent.Label;

		if (left.Kind >= FuzzyMatchKind.Label)
		{
			if (left.Kind == FuzzyMatchKind.Label)
			{
				int byCompactness = CompareByMatchLength(leftLabel, rightLabel);

				if (byCompactness != 0)
					return byCompactness;
			}

			int byLabelLength = left.Label.Length.CompareTo(right.Label.Length);

			if (byLabelLength != 0)
				return byLabelLength;
		}

		bool leftMatchesLabel = leftLabel.Length > 0;
		bool rightMatchesLabel = rightLabel.Length > 0;

		if (leftMatchesLabel != rightMatchesLabel)
			return leftMatchesLabel ? -1 : 1;

		int leftDistance = MatchDistance(left);
		int rightDistance = MatchDistance(right);

		if (leftDistance != 0 && rightDistance != 0 && leftDistance != rightDistance)
			return leftDistance.CompareTo(rightDistance);

		int byTextLength = TextLength(left).CompareTo(TextLength(right));

		return byTextLength != 0 ? byTextLength : string.Compare(left.Label, right.Label, StringComparison.OrdinalIgnoreCase);
	}

	private static int TextLength(FuzzyCandidate candidate) => candidate.Label.Length + (candidate.Description?.Length ?? 0);

	// A shorter span from the first to the last matched character is a more compact match, and a candidate without a span ranks after one with.
	private static int CompareByMatchLength(MatchRange left, MatchRange right)
	{
		if (left.Length == 0 && right.Length == 0)
			return 0;

		if (right.Length == 0)
			return -1;

		if (left.Length == 0)
			return 1;

		return left.Length.CompareTo(right.Length);
	}

	// How far apart the first and the last matched characters are across the description and the label.
	private static int MatchDistance(FuzzyCandidate candidate)
	{
		MatchRange label = candidate.Extent.Label;
		MatchRange description = candidate.Extent.Description;

		int start = -1;
		int end = -1;

		if (description.Length > 0)
			start = description.Offset;
		else if (label.Length > 0)
			start = label.Offset;

		if (label.Length > 0)
		{
			end = label.EndOffset;

			if (description.Length > 0 && candidate.Description is { } text)
				end += text.Length;
		}
		else if (description.Length > 0)
		{
			end = description.EndOffset;
		}

		return end - start;
	}
}
