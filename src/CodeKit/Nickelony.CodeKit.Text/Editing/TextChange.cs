using System.Text;

namespace Nickelony.CodeKit.Text.Editing;

/// <summary>Describes one change that replaced a range of a text.</summary>
/// <param name="Offset">The offset of the replaced range in the text before the change.</param>
/// <param name="RemovedLength">The length of the replaced range.</param>
/// <param name="InsertedLength">The length of the text that replaced it.</param>
/// <param name="InsertsWordCharacters">
/// Whether the inserted text is not empty and holds only letters, digits and underscores, so a feature that follows a word through the change
/// can tell typing inside it from typing that splits it. A change whose inserted text is unknown states <see langword="false"/>.
/// </param>
public readonly record struct TextChange(int Offset, int RemovedLength, int InsertedLength, bool InsertsWordCharacters = false)
{
	/// <summary>Describes a change by the text it inserted.</summary>
	/// <param name="offset">The offset of the replaced range in the text before the change.</param>
	/// <param name="removedLength">The length of the replaced range.</param>
	/// <param name="insertedText">The text that replaced the range.</param>
	/// <returns>The change, which states whether <paramref name="insertedText"/> holds only word characters.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="insertedText"/> is <see langword="null"/>.</exception>
	public static TextChange FromInsertedText(int offset, int removedLength, string insertedText)
	{
		ArgumentNullException.ThrowIfNull(insertedText);

		return new TextChange(
			offset,
			removedLength,
			InsertedLength: insertedText.Length,
			InsertsWordCharacters: IsWord(insertedText)
		);
	}

	private static bool IsWord(string text)
	{
		if (text.Length == 0)
			return false;

		// A letter outside the basic plane is a surrogate pair in UTF-16, so the test reads whole code points.
		foreach (Rune rune in text.EnumerateRunes())
		{
			if (!Rune.IsLetterOrDigit(rune) && rune.Value != '_')
				return false;
		}

		return true;
	}
}
