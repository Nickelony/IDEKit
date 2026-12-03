using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Swaps the two characters or the two words around a caret.</summary>
/// <remarks>
/// Both swaps stay on the caret's line and leave the caret after the swapped pair. A surrogate pair counts
/// as one character.
/// </remarks>
internal static class TranspositionPlanner
{
	/// <summary>
	/// Swaps the characters before and after the caret, or the last two characters of the line when the caret
	/// is at its end.
	/// </summary>
	internal static LineEditPlan? TransposeCharacters(ITextSnapshot snapshot, int caret)
	{
		ITextLine line = snapshot.GetLineByOffset(caret);
		int middle = caret == line.EndOffset ? FindUnitStart(snapshot, caret, line.Offset) : caret;

		if (middle <= line.Offset || middle >= line.EndOffset || IsSplitPair(snapshot, middle))
			return null;

		int start = FindUnitStart(snapshot, middle, line.Offset);
		int end = middle + (char.IsHighSurrogate(snapshot.GetCharAt(middle)) && middle + 1 < line.EndOffset ? 2 : 1);

		string left = snapshot.GetText(start, middle - start);
		string right = snapshot.GetText(middle, end - middle);

		if (string.Equals(left, right, StringComparison.Ordinal))
			return null;

		return new LineEditPlan([new TextIncrementalEdit(TextRange.FromBounds(start, end), right + left)], LineEditPlanner.CaretAt(end));
	}

	/// <summary>
	/// Swaps the word at the caret, or the word before it, with the next word, and the last two words
	/// when no word follows.
	/// </summary>
	internal static LineEditPlan? TransposeWords(ITextSnapshot snapshot, int caret)
	{
		List<TextRange> words = FindWords(snapshot, snapshot.GetLineByOffset(caret));

		if (words.Count < 2)
			return null;

		// The first word is the last one that starts before the caret: the word that holds the caret, or the nearest word before it.
		int index = Math.Max(words.FindLastIndex(word => word.Offset < caret), 0);

		if (index == words.Count - 1)
			index--;

		TextRange first = words[index];
		TextRange second = words[index + 1];

		string firstText = snapshot.GetText(first.Offset, first.Length);
		string secondText = snapshot.GetText(second.Offset, second.Length);

		if (string.Equals(firstText, secondText, StringComparison.Ordinal))
			return null;

		return new LineEditPlan(
			[new TextIncrementalEdit(first, secondText), new TextIncrementalEdit(second, firstText)],
			LineEditPlanner.CaretAt(second.EndOffset)
		);
	}

	private static List<TextRange> FindWords(ITextSnapshot snapshot, ITextLine line)
	{
		var words = new List<TextRange>();
		int start = -1;

		for (int offset = line.Offset; offset <= line.EndOffset; offset++)
		{
			bool inWord = offset < line.EndOffset && CaretWordProbe.IsWordCharacter(snapshot.GetCharAt(offset));

			if (inWord && start < 0)
			{
				start = offset;
			}
			else if (!inWord && start >= 0)
			{
				words.Add(TextRange.FromBounds(start, offset));
				start = -1;
			}
		}

		return words;
	}

	private static int FindUnitStart(ITextSnapshot snapshot, int offset, int lineStart)
	{
		if (offset <= lineStart)
			return offset;

		bool pair =
			offset - 2 >= lineStart && char.IsLowSurrogate(snapshot.GetCharAt(offset - 1)) && char.IsHighSurrogate(snapshot.GetCharAt(offset - 2));

		return pair ? offset - 2 : offset - 1;
	}

	private static bool IsSplitPair(ITextSnapshot snapshot, int offset) =>
		char.IsHighSurrogate(snapshot.GetCharAt(offset - 1)) && char.IsLowSurrogate(snapshot.GetCharAt(offset));
}
