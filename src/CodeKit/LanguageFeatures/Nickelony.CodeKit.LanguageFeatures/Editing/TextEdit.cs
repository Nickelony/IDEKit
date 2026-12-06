using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Replaces one range of a document with new text.</summary>
/// <remarks>
/// This is the language-server edit shape: a line and character range with its replacement text. The range uses
/// the line/character unit model documented on <see cref="TextPosition"/>: zero-based positions whose line counts line
/// breaks and whose character counts UTF-16 code units within the line. Every range of the edits of one document
/// addresses the text that the edits were computed for, none of them is applied before another, and overlapping edits
/// reject the batch (see <see cref="TextEditConversion"/>).
/// </remarks>
public sealed record TextEdit
{
	/// <param name="range">The range to replace.</param>
	/// <param name="newText">The replacement text.</param>
	/// <exception cref="ArgumentNullException"><paramref name="newText"/> is <see langword="null"/>.</exception>
	public TextEdit(TextPositionRange range, string newText)
	{
		ArgumentNullException.ThrowIfNull(newText);

		Range = range;
		NewText = newText;
	}

	/// <summary>The line and character range that the edit replaces.</summary>
	public TextPositionRange Range { get; }

	/// <summary>The text that replaces <see cref="Range"/>; an empty string deletes the range.</summary>
	public string NewText { get; }

	/// <summary>
	/// The annotation that says why the server makes the edit, or <see langword="null"/> when the edit has none.
	/// </summary>
	/// <remarks>
	/// The edit compares its annotation by value with the rest of its members.
	/// </remarks>
	public ChangeAnnotation? Annotation { get; init; }
}
