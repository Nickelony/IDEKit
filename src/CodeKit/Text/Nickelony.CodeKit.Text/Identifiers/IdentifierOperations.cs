using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Text.Identifiers;

/// <summary>
/// Provides identifier-extraction utilities for editor features such as completion, hover, and definition navigation.
/// </summary>
public static class IdentifierOperations
{
	/// <summary>Returns the word that ends at the specified offset, using the default identifier rule.</summary>
	/// <param name="text">The text to inspect.</param>
	/// <param name="offset">The zero-based offset the word ends at. Values outside the text are clamped.</param>
	/// <returns>
	/// The contiguous sequence of letters, digits, or underscores ending at the offset, or an empty string
	/// when no such characters immediately precede it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <example>
	/// <code>
	/// string text = "if CONST_";
	/// string word = IdentifierOperations.GetWordEndingAt(text, text.Length); // "CONST_"
	/// </code>
	/// </example>
	public static string GetWordEndingAt(string text, int offset) => GetWordEndingAt(text, offset, IdentifierCharacterPolicy.Default);

	/// <summary>
	/// Returns the word that ends at the specified offset, using the supplied token-character policy.
	/// </summary>
	/// <returns>
	/// The contiguous sequence of characters accepted by the policy's part-character rule ending at the offset,
	/// or an empty string when no such characters immediately precede it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="text"/> or <paramref name="policy"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The offset is clamped to the text bounds, and the result is the word text of the span
	/// <see cref="FindTokenRange"/> reports with <see cref="IdentifierRangeMode.EndingAtOffset"/> for the same policy,
	/// because both share one boundary walk. When no word ends at the offset, this method returns an empty string
	/// while <see cref="FindTokenRange"/> reports no token.
	/// </remarks>
	/// <example>
	/// JavaScript allows <c>$</c> within identifiers:
	/// <code>
	/// string text = "let $el = 1";
	/// var policy = IdentifierCharacterPolicy.Create(static c => char.IsLetterOrDigit(c) || c is '_' or '$');
	/// string word = IdentifierOperations.GetWordEndingAt(text, 7, policy); // "$el"
	/// </code>
	/// </example>
	public static string GetWordEndingAt(string text, int offset, IdentifierCharacterPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(policy);

		if (string.IsNullOrEmpty(text))
			return string.Empty;

		int clampedOffset = Math.Clamp(offset, 0, text.Length);

		if (clampedOffset == 0)
			return string.Empty;

		// Share the boundary walk with FindTokenRange(EndingAtOffset) so both primitives always
		// resolve the same word rule and clamp out-of-range offsets the same way.
		var source = new IdentifierBoundaryWalker.StringSource(text);
		int start = IdentifierBoundaryWalker.FindPrecedingRunStart(source, clampedOffset, policy.PartCharacterPredicate);

		return text[start..clampedOffset];
	}

	/// <summary>Tries to locate an identifier or token span using the specified offset as a probe.</summary>
	/// <returns>The resolved token span, or <see langword="null"/> when the probe does not identify a token.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="snapshot"/> or <paramref name="policy"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The offset is clamped to the document bounds.
	/// <see cref="IdentifierRangeMode.Touching"/> and <see cref="IdentifierRangeMode.AtOffset"/>
	/// take the maximal run of part-character-rule characters around the clamped offset, so a narrower start rule
	/// still resolves a continuation character into its token. <see cref="IdentifierRangeMode"/> states what each mode
	/// does when the probe is not a token character.
	/// </remarks>
	public static TextRange? FindTokenRange(
		ITextSnapshot snapshot,
		int offset,
		IdentifierCharacterPolicy policy,
		IdentifierRangeMode mode = IdentifierRangeMode.Touching
	)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(policy);

		if (snapshot.TextLength == 0)
			return null;

		int clampedOffset = Math.Clamp(offset, 0, snapshot.TextLength);

		Func<char, bool> isPartCharacter = policy.PartCharacterPredicate;

		if (mode == IdentifierRangeMode.EndingAtOffset)
		{
			if (clampedOffset == 0)
				return null;

			int probe = clampedOffset - 1;

			// The word being typed must be adjacent to the caret. A token that ends in a
			// continuation character still resolves to its full run.
			if (!isPartCharacter(snapshot.GetCharAt(probe)))
				return null;

			int start = IdentifierBoundaryWalker.FindPrecedingRunStart(snapshot, probe, isPartCharacter);

			return TextRange.FromBounds(start, clampedOffset);
		}

		TextRange? containing = FindTouching(snapshot, clampedOffset, policy, prefersPreceding: mode != IdentifierRangeMode.AtOffset);

		if (containing is not null || mode != IdentifierRangeMode.Nearest)
			return containing;

		return FindNearest(snapshot, clampedOffset, policy);
	}

	/// <summary>Splits a text into its words at hump and separator boundaries.</summary>
	/// <param name="text">The text to split, such as an identifier or a phrase.</param>
	/// <returns>
	/// The range of each word in <paramref name="text"/>, in order, or an empty list when the text holds no letter
	/// or digit.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A word is a run of letters and digits; every other character, such as an underscore, a hyphen or a space,
	/// separates words and belongs to none. A run splits before an upper case letter that follows a lower case letter
	/// or a digit, and before the last capital of a run of capitals that a lower case letter follows. The rule reads
	/// UTF-16 code units, so a letter outside the Basic Multilingual Plane separates words.
	/// </remarks>
	/// <example>
	/// <code>
	/// IdentifierOperations.FindWordParts("HTMLParser");  // "HTML", "Parser"
	/// IdentifierOperations.FindWordParts("foo2Bar_baz"); // "foo2", "Bar", "baz"
	/// </code>
	/// </example>
	public static IReadOnlyList<TextRange> FindWordParts(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		List<TextRange> parts = [];
		int start = -1;

		for (int index = 0; index < text.Length; index++)
		{
			if (!char.IsLetterOrDigit(text[index]))
			{
				if (start >= 0)
					parts.Add(TextRange.FromBounds(start, index));

				start = -1;
				continue;
			}

			if (start < 0)
			{
				start = index;
			}
			else if (BeginsHump(text, index))
			{
				parts.Add(TextRange.FromBounds(start, index));
				start = index;
			}
		}

		if (start >= 0)
			parts.Add(TextRange.FromBounds(start, text.Length));

		return parts;
	}

	// An upper case letter starts a word after a lower case letter or a digit, and inside a run of capitals before the capital that begins a lower case word.
	private static bool BeginsHump(string text, int index)
	{
		if (!char.IsUpper(text[index]))
			return false;

		char previous = text[index - 1];

		if (char.IsLower(previous) || char.IsDigit(previous))
			return true;

		return char.IsUpper(previous) && index + 1 < text.Length && char.IsLower(text[index + 1]);
	}

	private static TextRange? FindTouching(ITextSnapshot snapshot, int clampedOffset, IdentifierCharacterPolicy policy, bool prefersPreceding)
	{
		Func<char, bool> isPartCharacter = policy.PartCharacterPredicate;

		int containingProbe = Math.Min(clampedOffset, snapshot.TextLength - 1);

		if (!isPartCharacter(snapshot.GetCharAt(containingProbe)))
		{
			if (!prefersPreceding)
				return null;

			// A probe outside a token prefers the immediately preceding token, but only when that
			// token starts with a start character.
			int precedingProbe = IdentifierBoundaryWalker.FindPrecedingRunStart(snapshot, containingProbe, isPartCharacter);

			if (precedingProbe == containingProbe || !policy.IsStartCharacter(snapshot.GetCharAt(precedingProbe)))
				return null;

			containingProbe = precedingProbe;
		}

		if (
			!IdentifierBoundaryWalker.TryExpandRun(
				source: snapshot,
				seedIndex: containingProbe,
				isPartCharacter,
				start: out int wordStart,
				end: out int wordEnd
			)
		)
		{
			return null;
		}

		return TextRange.FromBounds(wordStart, wordEnd);
	}

	/// <summary>
	/// Finds the token closest to an offset that touches none, looking along the line of the offset only.
	/// </summary>
	private static TextRange? FindNearest(ITextSnapshot snapshot, int offset, IdentifierCharacterPolicy policy)
	{
		Func<char, bool> isPartCharacter = policy.PartCharacterPredicate;

		TextRange? before = null;
		TextRange? after = null;

		for (int index = offset - 1; index >= 0 && !LineTerminatorOperations.IsTerminator(snapshot.GetCharAt(index)); index--)
		{
			if (!isPartCharacter(snapshot.GetCharAt(index)))
				continue;

			int start = IdentifierBoundaryWalker.FindPrecedingRunStart(snapshot, index + 1, isPartCharacter);

			if (policy.IsStartCharacter(snapshot.GetCharAt(start)))
			{
				before = TextRange.FromBounds(start, index + 1);
				break;
			}

			index = start;
		}

		for (int index = offset; index < snapshot.TextLength && !LineTerminatorOperations.IsTerminator(snapshot.GetCharAt(index)); index++)
		{
			if (!isPartCharacter(snapshot.GetCharAt(index)))
				continue;

			IdentifierBoundaryWalker.TryExpandRun(source: snapshot, seedIndex: index, isPartCharacter, out int start, out int end);

			if (policy.IsStartCharacter(snapshot.GetCharAt(start)))
			{
				after = TextRange.FromBounds(start, end);
				break;
			}

			index = end - 1;
		}

		if (before is not { } preceding)
			return after;

		if (after is not { } following)
			return preceding;

		return following.Offset - offset < offset - preceding.EndOffset ? following : preceding;
	}
}
