using System.Buffers;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// Matches a query against the words of a text as the command palette of VS Code does: as a prefix, as word starts,
/// or as a substring.
/// </summary>
/// <remarks>
/// The query matches as a prefix of the text, as a run of word starts or as a contiguous substring,
/// whichever holds first. All three forms ignore case. The search for word starts backtracks,
/// so a step budget bounds it, and a text that exhausts the budget has no word-start
/// match while the substring form can still match it. A query longer than 512 characters skips the word-start form,
/// because that search recurses once per query character. Such a query matches only as a prefix or a substring. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FuzzyMatchingGuide.md#match-words">fuzzy matching guide</see>
/// describes the three forms.
/// </remarks>
public static class WordMatcher
{
	private const int StepBudget = 50_000;

	// The search for word starts recurses once per matched query character, so a longer query skips it.
	private const int MaxWordStartQueryCharacters = 512;

	// A query and a text up to this length are lowercased into stack buffers, so a miss allocates nothing.
	private const int MaxStackCharacters = 256;

	/// <summary>
	/// Matches a query against a text in the first form that holds, and reports the matched characters.
	/// </summary>
	/// <param name="query">The text to look for; an empty query matches nothing.</param>
	/// <param name="text">The text to look in.</param>
	/// <param name="ranges">
	/// The matched characters of <paramref name="text"/>, ascending,
	/// when the method returns <see langword="true"/>; otherwise, empty.
	/// </param>
	/// <returns><see langword="true"/> when the query matches the text; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="query"/> or <paramref name="text"/> is <see langword="null"/>.
	/// </exception>
	public static bool TryMatch(string query, string text, out IReadOnlyList<MatchRange> ranges)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentNullException.ThrowIfNull(text);

		ranges = [];

		// Every form consumes one text character per query character, so a longer query cannot match.
		if (query.Length == 0 || text.Length < query.Length)
			return false;

		if (text.StartsWith(query, StringComparison.OrdinalIgnoreCase))
		{
			ranges = [new MatchRange(0, query.Length)];
			return true;
		}

		char[]? rentedQuery = null;
		char[]? rentedText = null;

		try
		{
			Span<char> queryBuffer =
				query.Length <= MaxStackCharacters ? stackalloc char[query.Length] : (rentedQuery = ArrayPool<char>.Shared.Rent(query.Length));

			Span<char> textBuffer =
				text.Length <= MaxStackCharacters ? stackalloc char[text.Length] : (rentedText = ArrayPool<char>.Shared.Rent(text.Length));

			ReadOnlySpan<char> lowerQuery = queryBuffer[..query.AsSpan().ToLowerInvariant(queryBuffer)];
			ReadOnlySpan<char> lowerText = textBuffer[..text.AsSpan().ToLowerInvariant(textBuffer)];

			if (query.Length <= MaxWordStartQueryCharacters)
			{
				Span<int> positions = stackalloc int[query.Length];

				if (TryMatchWordStarts(lowerQuery, lowerText, positions))
				{
					ranges = MatchRangeConversion.ToRanges(positions);
					return true;
				}
			}

			int index = lowerText.IndexOf(lowerQuery, StringComparison.Ordinal);

			if (index < 0)
				return false;

			ranges = [new MatchRange(index, query.Length)];
			return true;
		}
		finally
		{
			if (rentedQuery is not null)
				ArrayPool<char>.Shared.Return(rentedQuery);

			if (rentedText is not null)
				ArrayPool<char>.Shared.Return(rentedText);
		}
	}

	// On success the first query-length entries of positions hold the matched text index of each query character.
	private static bool TryMatchWordStarts(ReadOnlySpan<char> query, ReadOnlySpan<char> text, Span<int> positions)
	{
		int budget = StepBudget;

		for (int start = 0; start < text.Length; start = NextWord(text, start + 1))
		{
			if (MatchFrom(query, text, queryIndex: 0, textIndex: start, positions, ref budget))
				return true;

			if (budget < 0)
				break;
		}

		return false;
	}

	private static bool MatchFrom(
		ReadOnlySpan<char> query,
		ReadOnlySpan<char> text,
		int queryIndex,
		int textIndex,
		Span<int> positions,
		ref int budget
	)
	{
		if (queryIndex == query.Length)
			return true;

		if (textIndex == text.Length || --budget < 0 || query[queryIndex] != text[textIndex])
			return false;

		positions[queryIndex] = textIndex;

		if (MatchFrom(query, text, queryIndex: queryIndex + 1, textIndex: textIndex + 1, positions, ref budget))
			return true;

		for (int next = NextWord(text, textIndex + 1); next < text.Length; next = NextWord(text, next + 1))
		{
			if (MatchFrom(query, text, queryIndex: queryIndex + 1, textIndex: next, positions, ref budget))
				return true;
		}

		return false;
	}

	// The start of the next word at or after a position: a space or tab, or the character after one.
	private static int NextWord(ReadOnlySpan<char> text, int start)
	{
		for (int index = start; index < text.Length; index++)
		{
			if (IsBlank(text[index]) || (index > 0 && IsBlank(text[index - 1])))
				return index;
		}

		return text.Length;
	}

	private static bool IsBlank(char character) => character is ' ' or '\t';
}
