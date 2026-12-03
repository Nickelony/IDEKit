using System.Text;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.CodeKit.Text.Identifiers;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>
/// Converts the selected text, or the word at the caret, to title case, camelCase, snake_case or kebab-case.
/// </summary>
/// <remarks>
/// A phrase is a run of letters and digits that underscores, hyphens,
/// spaces and tabs may join, so <c>my_var name</c> is one phrase. The conversion splits
/// a phrase into words with <see cref="IdentifierOperations.FindWordParts"/>, sets the case of each word
/// and joins the words in the style of the target. Underscores, hyphens and whitespace that start or end a phrase stay,
/// and so does every other character, which also ends a phrase.
/// </remarks>
internal static class CaseConversionPlanner
{
	internal static LineEditPlan? Plan(ITextSnapshot snapshot, EditorSelection selection, LineEditKind kind)
	{
		TextRange range = selection.Selection;
		bool atCaret = range.Length == 0;

		if (atCaret)
			range = CaretWordProbe.FindWordAt(snapshot, selection.CaretOffset);

		if (range.Length == 0)
			return null;

		string text = snapshot.GetText(range.Offset, range.Length);
		string converted = Convert(text, kind);

		if (string.Equals(text, converted, StringComparison.Ordinal))
			return null;

		TextIncrementalEdit[] edits = [new TextIncrementalEdit(range, converted)];

		// The caret keeps its place among the letters and digits, so a conversion in the middle of a word leaves it there.
		if (atCaret)
		{
			return new LineEditPlan(
				edits,
				LineEditPlanner.CaretAt(range.Offset + FindEquivalentOffset(text, selection.CaretOffset - range.Offset, converted))
			);
		}

		int caret = selection.CaretOffset == range.Offset ? range.Offset : range.Offset + converted.Length;

		return new LineEditPlan(edits, new EditorSelection(caret, new TextRange(range.Offset, converted.Length)));
	}

	internal static string Convert(string text, LineEditKind kind)
	{
		var result = new StringBuilder(text.Length);
		int index = 0;

		while (index < text.Length)
		{
			if (!char.IsLetterOrDigit(text[index]))
			{
				result.Append(text[index]);
				index++;

				continue;
			}

			int last = FindPhraseEnd(text, index);

			AppendPhrase(result, text[index..(last + 1)], kind);
			index = last + 1;
		}

		return result.ToString();
	}

	// The index of the last letter or digit of the phrase that starts at the index; the joiners after it belong to the text around the phrase.
	private static int FindPhraseEnd(string text, int start)
	{
		int last = start;

		for (int index = start; index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] is '_' or '-' or ' ' or '\t'); index++)
		{
			if (char.IsLetterOrDigit(text[index]))
				last = index;
		}

		return last;
	}

	private static void AppendPhrase(StringBuilder result, string phrase, LineEditKind kind)
	{
		IReadOnlyList<TextRange> words = IdentifierOperations.FindWordParts(phrase);

		for (int index = 0; index < words.Count; index++)
		{
			if (index > 0)
				result.Append(GetJoiner(kind));

			bool capitalized = kind == LineEditKind.ConvertToTitleCase || (kind == LineEditKind.ConvertToCamelCase && index > 0);

			AppendWord(result, phrase.AsSpan(words[index].Offset, words[index].Length), capitalized);
		}
	}

	private static void AppendWord(StringBuilder result, ReadOnlySpan<char> word, bool capitalized)
	{
		for (int index = 0; index < word.Length; index++)
			result.Append(capitalized && index == 0 ? char.ToUpperInvariant(word[index]) : char.ToLowerInvariant(word[index]));
	}

	private static string GetJoiner(LineEditKind kind)
	{
		return kind switch
		{
			LineEditKind.ConvertToTitleCase => " ",
			LineEditKind.ConvertToSnakeCase => "_",
			LineEditKind.ConvertToKebabCase => "-",
			_ => string.Empty,
		};
	}

	// The offset in the converted text that follows as many letters and digits as the offset in the original text does.
	private static int FindEquivalentOffset(string original, int offset, string converted)
	{
		int remaining = 0;

		for (int index = 0; index < offset; index++)
		{
			if (char.IsLetterOrDigit(original[index]))
				remaining++;
		}

		if (remaining == 0)
			return 0;

		for (int index = 0; index < converted.Length; index++)
		{
			if (char.IsLetterOrDigit(converted[index]) && --remaining == 0)
				return index + 1;
		}

		return converted.Length;
	}
}
