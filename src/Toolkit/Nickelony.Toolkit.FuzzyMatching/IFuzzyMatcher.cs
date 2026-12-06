namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Scores candidates against one query, so a host can rank by a matcher of its own.</summary>
/// <remarks>
/// <para>
/// An implementation is immutable for the query it was built for and safe to call from several threads, because a quick
/// pick scores on a pool thread. <see cref="FuzzyMatcher"/> is the implementation that this package ships.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IFuzzyMatcher
{
	/// <summary>Whether the query holds no characters to match, which no candidate matches.</summary>
	bool IsEmpty { get; }

	/// <summary>
	/// Scores a candidate and reports the kind and the extent of the match without building the ranges.
	/// </summary>
	/// <param name="label">The primary text of the candidate.</param>
	/// <param name="description">The secondary text of the candidate, or <see langword="null"/> for none.</param>
	/// <param name="kind">
	/// The kind of the match, or <see cref="FuzzyMatchKind.None"/> when the query does not match the candidate.
	/// </param>
	/// <param name="extent">
	/// The span of the matched characters of each part, or <see langword="default"/> when the query does not match.
	/// </param>
	/// <returns>A positive score when the query matches the candidate, and <c>0</c> when it does not.</returns>
	int Score(string label, string? description, out FuzzyMatchKind kind, out FuzzyMatchExtent extent);

	/// <summary>Matches a candidate and reports the characters to highlight.</summary>
	/// <param name="label">The primary text of the candidate.</param>
	/// <param name="description">The secondary text of the candidate, or <see langword="null"/> for none.</param>
	/// <param name="match">
	/// The match when the method returns <see langword="true"/>; otherwise, <see langword="default"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the query matches the candidate; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The score, the kind and the extent of the match equal those that <see cref="Score"/> reports
	/// for the same candidate.
	/// </remarks>
	bool TryMatch(string label, string? description, out FuzzyMatch match);
}
