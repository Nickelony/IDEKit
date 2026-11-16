namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// Finds the words or characters that differ between the text of the lines a hunk replaces and the text
/// that replaces them.
/// </summary>
/// <remarks>
/// Both texts are cut into tokens and matched like lines are, so a token that the two sides share stays
/// unchanged wherever its line sits. A hunk of more tokens than <see cref="MaxTokenCount"/> on a side is not searched,
/// because the cost grows with the size of the change.
/// </remarks>
internal static class InlineChangeScanner
{
	/// <summary>The most tokens of one side that the search accepts.</summary>
	internal const int MaxTokenCount = 4096;

	private readonly record struct Token(int Start, int Length)
	{
		internal int End => Start + Length;
	}

	// A run of unmatched tokens on both sides: the token ranges [FirstStart, FirstEnd) of the original and [SecondStart, SecondEnd) of the modified.
	private readonly record struct TokenChange(int FirstStart, int FirstEnd, int SecondStart, int SecondEnd);

	// Returns the changed runs, with offsets relative to the start of each text. `completed` is false when the deadline passed before the
	// search finished.
	internal static List<InlineChange> Find(
		string original,
		string modified,
		InlineDiffMode mode,
		LineComparisonMode comparison,
		long deadline,
		out bool completed
	)
	{
		completed = true;

		bool dropWhitespace = comparison == LineComparisonMode.IgnoreAllWhitespace;

		List<Token> originalTokens = Tokenize(original, mode, dropWhitespace);
		List<Token> modifiedTokens = Tokenize(modified, mode, dropWhitespace);

		if (originalTokens.Count > MaxTokenCount || modifiedTokens.Count > MaxTokenCount)
			return [];

		var keys = new Dictionary<string, int>(StringComparer.Ordinal);

		int[] originalKeys = KeysOf(original, originalTokens, keys);
		int[] modifiedKeys = KeysOf(modified, modifiedTokens, keys);

		var matches = new List<(int First, int Second)>();
		completed = SequenceMatcher.TryMatch(first: originalKeys, second: modifiedKeys, deadline, matches);

		List<TokenChange> changes = CollectChanges(matches, originalTokens.Count, modifiedTokens.Count);
		changes = JoinAcrossWhitespace(changes, original, originalTokens);

		var result = new List<InlineChange>(changes.Count);

		foreach (TokenChange change in changes)
		{
			result.Add(
				new InlineChange(
					SpanOf(tokens: originalTokens, start: change.FirstStart, end: change.FirstEnd, textLength: original.Length),
					SpanOf(tokens: modifiedTokens, start: change.SecondStart, end: change.SecondEnd, textLength: modified.Length)
				)
			);
		}

		return result;
	}

	private static List<Token> Tokenize(string text, InlineDiffMode mode, bool dropWhitespace)
	{
		var tokens = new List<Token>();
		int index = 0;

		while (index < text.Length)
		{
			char character = text[index];
			int length;

			if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
				length = 2;
			else if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
				length = 2;
			else if (mode == InlineDiffMode.Character || character == '\r' || character == '\n' || !IsRunCharacter(character))
				length = 1;
			else
				length = RunLength(text, index);

			if (!dropWhitespace || !char.IsWhiteSpace(character))
				tokens.Add(new Token(index, length));

			index += length;
		}

		return tokens;
	}

	// A word is a run of letters, digits and underscores, and a run of whitespace other than a line terminator is one token too.
	private static bool IsRunCharacter(char character) => char.IsLetterOrDigit(character) || character == '_' || IsInlineWhitespace(character);

	private static bool IsInlineWhitespace(char character) => char.IsWhiteSpace(character) && character != '\r' && character != '\n';

	private static int RunLength(string text, int start)
	{
		bool whitespace = IsInlineWhitespace(text[start]);
		int end = start + 1;

		while (end < text.Length && !char.IsSurrogate(text[end]) && (whitespace ? IsInlineWhitespace(text[end]) : IsWordCharacter(text[end])))
			end++;

		return end - start;
	}

	private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

	private static int[] KeysOf(string text, List<Token> tokens, Dictionary<string, int> keys)
	{
		int[] result = new int[tokens.Count];

		for (int index = 0; index < result.Length; index++)
		{
			string token = text.Substring(tokens[index].Start, tokens[index].Length);

			if (!keys.TryGetValue(token, out int key))
			{
				key = keys.Count;
				keys.Add(token, key);
			}

			result[index] = key;
		}

		return result;
	}

	private static List<TokenChange> CollectChanges(List<(int First, int Second)> matches, int firstCount, int secondCount)
	{
		var changes = new List<TokenChange>();

		int first = 0;
		int second = 0;

		foreach ((int matchedFirst, int matchedSecond) in matches)
		{
			if (matchedFirst > first || matchedSecond > second)
				changes.Add(new TokenChange(FirstStart: first, FirstEnd: matchedFirst, SecondStart: second, SecondEnd: matchedSecond));

			first = matchedFirst + 1;
			second = matchedSecond + 1;
		}

		if (first < firstCount || second < secondCount)
			changes.Add(new TokenChange(FirstStart: first, FirstEnd: firstCount, SecondStart: second, SecondEnd: secondCount));

		return changes;
	}

	// Two changes that only a single space separates read as one change, so a replaced phrase is one highlight and not a row of words.
	private static List<TokenChange> JoinAcrossWhitespace(List<TokenChange> changes, string original, List<Token> originalTokens)
	{
		if (changes.Count < 2)
			return changes;

		var joined = new List<TokenChange> { changes[0] };

		for (int index = 1; index < changes.Count; index++)
		{
			TokenChange previous = joined[^1];
			TokenChange next = changes[index];

			bool singleMatch = next.FirstStart - previous.FirstEnd == 1 && next.SecondStart - previous.SecondEnd == 1;

			if (singleMatch && IsInlineWhitespaceToken(original, originalTokens[previous.FirstEnd]))
			{
				joined[^1] = new TokenChange(
					FirstStart: previous.FirstStart,
					FirstEnd: next.FirstEnd,
					SecondStart: previous.SecondStart,
					SecondEnd: next.SecondEnd
				);
			}
			else
			{
				joined.Add(next);
			}
		}

		return joined;
	}

	private static bool IsInlineWhitespaceToken(string text, Token token) => IsInlineWhitespace(text[token.Start]);

	// An empty change sits where the missing text would go: before the next token, or at the end of the text.
	private static CharacterSpan SpanOf(List<Token> tokens, int start, int end, int textLength)
	{
		if (end > start)
			return new CharacterSpan(tokens[start].Start, tokens[end - 1].End - tokens[start].Start);

		int position = start < tokens.Count ? tokens[start].Start : textLength;

		return new CharacterSpan(position, 0);
	}
}
