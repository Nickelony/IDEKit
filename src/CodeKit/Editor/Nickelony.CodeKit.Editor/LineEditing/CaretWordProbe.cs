using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Finds the word at a caret, for the commands that act on that word when nothing is selected.</summary>
internal static class CaretWordProbe
{
	/// <summary>A word is a run of letters, digits and underscores.</summary>
	internal static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

	/// <summary>
	/// Finds the word that contains the offset or touches it on either side, or an empty range at the offset
	/// when none does.
	/// </summary>
	internal static TextRange FindWordAt(ITextSnapshot snapshot, int offset)
	{
		int start = offset;
		int end = offset;

		while (start > 0 && IsWordCharacter(snapshot.GetCharAt(start - 1)))
			start--;

		while (end < snapshot.TextLength && IsWordCharacter(snapshot.GetCharAt(end)))
			end++;

		return TextRange.FromBounds(start, end);
	}
}
