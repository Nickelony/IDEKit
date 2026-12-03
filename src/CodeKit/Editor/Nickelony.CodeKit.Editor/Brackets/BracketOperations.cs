using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Brackets;

/// <summary>Finds the brackets of a text, pairs them, and looks them up by offset.</summary>
/// <remarks>
/// A bracket inside a string literal or a comment is not a bracket, because the scan reads the text through the comment
/// syntax it is given.
/// </remarks>
public static class BracketOperations
{
	/// <summary>
	/// The round, square and curly brackets, which <see cref="Scan(ReadOnlySpan{char}, CommentSyntax)"/> finds.
	/// </summary>
	public static IReadOnlyList<BracketPair> StandardPairs { get; } =
		Array.AsReadOnly([BracketPair.Parentheses, BracketPair.SquareBrackets, BracketPair.Braces]);

	/// <summary>Finds and pairs the round, square and curly brackets of the text.</summary>
	/// <param name="text">The text to scan.</param>
	/// <param name="syntax">
	/// The comment syntax whose strings and comments are skipped; a <see langword="default"/> syntax skips nothing.
	/// </param>
	/// <returns>The brackets in text order.</returns>
	/// <remarks>
	/// Every kind of bracket nests with the others, so the depth counts all the brackets around one. A closing bracket
	/// that finds an opening bracket of its kind further up the stack leaves the brackets above it unmatched.
	/// A closing bracket that finds none is unmatched, and so is an opening bracket that nothing closes;
	/// an unmatched bracket has a <see cref="BracketToken.PartnerOffset"/> of <c>-1</c>.
	/// </remarks>
	public static IReadOnlyList<BracketToken> Scan(ReadOnlySpan<char> text, CommentSyntax syntax) => Scan(text, syntax, StandardPairs);

	/// <summary>Finds and pairs the brackets of the given kinds in the text.</summary>
	/// <param name="text">The text to scan.</param>
	/// <param name="syntax">
	/// The comment syntax whose strings and comments are skipped; a <see langword="default"/> syntax skips nothing.
	/// </param>
	/// <param name="pairs">The kinds of bracket to find, each with distinct characters.</param>
	/// <returns>The brackets in text order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pairs"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A pair opens and closes with one character, or two pairs share a character.
	/// </exception>
	/// <inheritdoc cref="Scan(ReadOnlySpan{char}, CommentSyntax)" path="/remarks"/>
	public static IReadOnlyList<BracketToken> Scan(ReadOnlySpan<char> text, CommentSyntax syntax, IReadOnlyList<BracketPair> pairs)
	{
		ArgumentNullException.ThrowIfNull(pairs);

		ValidatePairs(pairs);

		var tokens = new List<BracketToken>();
		var open = new List<(int TokenIndex, int PairIndex)>();
		var scanner = new CommentScanner(text, syntax);

		while (scanner.MoveNext())
		{
			if (!scanner.IsInCode)
				continue;

			int offset = scanner.CurrentIndex;
			char character = text[offset];
			int pairIndex = IndexOfPair(pairs, character, out bool isOpening);

			if (pairIndex < 0)
				continue;

			if (isOpening)
			{
				open.Add((tokens.Count, pairIndex));
				tokens.Add(new BracketToken(offset, character, IsOpening: true, Depth: open.Count - 1, PartnerOffset: -1));
			}
			else
			{
				tokens.Add(Close(tokens, open, pairIndex, offset, character));
			}
		}

		return tokens;
	}

	/// <summary>Returns the index of the first bracket at or after an offset.</summary>
	/// <param name="tokens">The brackets of a text, in text order.</param>
	/// <param name="offset">The zero-based offset to search from.</param>
	/// <returns>
	/// The index of the bracket, or the number of brackets when none lies at or after <paramref name="offset"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="tokens"/> is <see langword="null"/>.</exception>
	public static int FindFirstAtOrAfter(IReadOnlyList<BracketToken> tokens, int offset)
	{
		ArgumentNullException.ThrowIfNull(tokens);

		int low = 0;
		int high = tokens.Count;

		while (low < high)
		{
			int middle = low + ((high - low) / 2);

			if (tokens[middle].Offset < offset)
				low = middle + 1;
			else
				high = middle;
		}

		return low;
	}

	/// <summary>
	/// Finds the bracket that a caret touches, preferring the one after the caret
	/// unless only the one before it has a partner.
	/// </summary>
	/// <param name="tokens">The brackets of a text, in text order.</param>
	/// <param name="caretOffset">The zero-based offset of the caret.</param>
	/// <returns>
	/// The bracket right after or right before the caret, or <see langword="null"/> when the caret touches none.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="tokens"/> is <see langword="null"/>.</exception>
	public static BracketToken? FindAtCaret(IReadOnlyList<BracketToken> tokens, int caretOffset)
	{
		ArgumentNullException.ThrowIfNull(tokens);

		int index = FindFirstAtOrAfter(tokens, caretOffset - 1);

		BracketToken? before = null;
		BracketToken? after = null;

		for (; index < tokens.Count && tokens[index].Offset <= caretOffset; index++)
		{
			if (tokens[index].Offset == caretOffset)
				after = tokens[index];
			else
				before = tokens[index];
		}

		// An unmatched bracket after the caret gives way to a matched one before it, because the caret then rests against a pair.
		return after is { IsMatched: false } && before is { IsMatched: true } ? before : after ?? before;
	}

	private static BracketToken Close(
		List<BracketToken> tokens,
		List<(int TokenIndex, int PairIndex)> open,
		int pairIndex,
		int offset,
		char character
	)
	{
		// An opening bracket of the same kind further up the stack is the partner; the brackets above it stay unmatched.
		for (int position = open.Count - 1; position >= 0; position--)
		{
			if (open[position].PairIndex != pairIndex)
				continue;

			BracketToken opener = tokens[open[position].TokenIndex];

			tokens[open[position].TokenIndex] = opener with { PartnerOffset = offset };
			open.RemoveRange(position, open.Count - position);

			return new BracketToken(offset, character, IsOpening: false, Depth: opener.Depth, PartnerOffset: opener.Offset);
		}

		return new BracketToken(offset, character, IsOpening: false, Depth: open.Count, PartnerOffset: -1);
	}

	private static int IndexOfPair(IReadOnlyList<BracketPair> pairs, char character, out bool isOpening)
	{
		for (int index = 0; index < pairs.Count; index++)
		{
			if (pairs[index].Open == character)
			{
				isOpening = true;
				return index;
			}

			if (pairs[index].Close == character)
			{
				isOpening = false;
				return index;
			}
		}

		isOpening = false;

		return -1;
	}

	private static void ValidatePairs(IReadOnlyList<BracketPair> pairs)
	{
		var seen = new HashSet<char>();

		foreach (BracketPair pair in pairs)
		{
			if (pair.Open == pair.Close)
				throw new ArgumentException("A pair must open and close with different characters.", nameof(pairs));

			if (!seen.Add(pair.Open) || !seen.Add(pair.Close))
				throw new ArgumentException("Two pairs must not share a character.", nameof(pairs));
		}
	}
}
