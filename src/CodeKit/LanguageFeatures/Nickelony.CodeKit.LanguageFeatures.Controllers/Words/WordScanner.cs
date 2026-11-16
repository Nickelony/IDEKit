using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Words;

/// <summary>
/// Finds the words of a text, by the pattern that a host supplies or by the characters of an identifier.
/// </summary>
/// <remarks>
/// A pattern that runs past its match timeout ends the scan, and the words found by then stand, so a runaway pattern
/// costs a request its answer and never the editor its thread.
/// </remarks>
internal static class WordScanner
{
	private const int CancellationCheckInterval = 1024;

	/// <summary>Finds every word of a text, in text order.</summary>
	/// <param name="text">The text to scan.</param>
	/// <param name="pattern">
	/// The pattern of a word, or <see langword="null"/> for the letters, digits and underscores of an identifier.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the scan.</param>
	internal static List<TextRange> FindWords(string text, Regex? pattern, CancellationToken cancellationToken)
	{
		List<TextRange> words = [];

		if (pattern is null)
		{
			FindIdentifiers(text, words, cancellationToken);
			return words;
		}

		try
		{
			int checkedWords = 0;

			foreach (ValueMatch match in pattern.EnumerateMatches(text))
			{
				if (++checkedWords % CancellationCheckInterval == 0)
					cancellationToken.ThrowIfCancellationRequested();

				if (match.Length > 0)
					words.Add(new TextRange(match.Index, match.Length));
			}
		}
		catch (RegexMatchTimeoutException)
		{
			// The words found before the timeout stand.
		}

		return words;
	}

	/// <summary>Finds the word that holds an offset or ends at it.</summary>
	/// <param name="text">The text that holds the offset.</param>
	/// <param name="offset">The offset, within the text.</param>
	/// <param name="pattern">
	/// The pattern of a word, or <see langword="null"/> for the letters, digits and underscores of an identifier.
	/// </param>
	/// <returns>The range of the word, or <see langword="null"/> when no word touches the offset.</returns>
	/// <remarks>
	/// A word with a pattern lies in one line, so only the line of the offset is scanned.
	/// </remarks>
	internal static TextRange? FindWordAt(string text, int offset, Regex? pattern)
	{
		if (pattern is null)
		{
			int start = offset;

			while (start > 0 && IsIdentifierCharacter(text[start - 1]))
				start--;

			int end = offset;

			while (end < text.Length && IsIdentifierCharacter(text[end]))
				end++;

			return end > start ? new TextRange(start, end - start) : null;
		}

		int lineStart = offset;

		while (lineStart > 0 && text[lineStart - 1] is not ('\n' or '\r'))
			lineStart--;

		int lineEnd = offset;

		while (lineEnd < text.Length && text[lineEnd] is not ('\n' or '\r'))
			lineEnd++;

		try
		{
			foreach (ValueMatch match in pattern.EnumerateMatches(text.AsSpan(lineStart, lineEnd - lineStart)))
			{
				int matchStart = lineStart + match.Index;

				if (match.Length > 0 && matchStart <= offset && offset <= matchStart + match.Length)
					return new TextRange(matchStart, match.Length);

				if (matchStart > offset)
					break;
			}
		}
		catch (RegexMatchTimeoutException)
		{
			// A pattern that ran out of time finds no word at the offset.
		}

		return null;
	}

	private static void FindIdentifiers(string text, List<TextRange> words, CancellationToken cancellationToken)
	{
		int index = 0;

		while (index < text.Length)
		{
			if (!IsIdentifierCharacter(text[index]))
			{
				index++;
				continue;
			}

			int start = index;

			while (index < text.Length && IsIdentifierCharacter(text[index]))
				index++;

			words.Add(new TextRange(start, index - start));

			if (words.Count % CancellationCheckInterval == 0)
				cancellationToken.ThrowIfCancellationRequested();
		}
	}

	private static bool IsIdentifierCharacter(char character) => IdentifierCharacterPolicy.Default.IsPartCharacter(character);
}
