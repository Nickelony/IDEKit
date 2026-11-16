using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.InlineCompletions;

/// <summary>Represents one suggestion for the text that follows the caret.</summary>
/// <remarks>
/// <para>
/// Accepting the suggestion replaces <see cref="Range"/> with <see cref="InsertText"/>. The text of the range
/// before the caret must be a prefix of the insert text, because an editor shows only what follows the caret,
/// so a controller drops a suggestion that does not start with it.
/// </para>
/// <para>
/// Instances use reference equality.
/// </para>
/// </remarks>
public sealed class InlineCompletionItem
{
	/// <param name="insertText">The text that replaces <paramref name="range"/>.</param>
	/// <param name="range">
	/// The range the suggestion replaces, in the offsets of the text of the request,
	/// or <see langword="null"/> to insert at the caret.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="insertText"/> is empty.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="insertText"/> is <see langword="null"/>.</exception>
	public InlineCompletionItem(string insertText, TextRange? range = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(insertText);

		InsertText = insertText;
		Range = range;
	}

	/// <summary>The text that replaces <see cref="Range"/>.</summary>
	public string InsertText { get; }

	/// <summary>The range the suggestion replaces, or <see langword="null"/> when it inserts at the caret.</summary>
	public TextRange? Range { get; }

	/// <summary>
	/// Whether <see cref="InsertText"/> is a snippet, which a controller expands to the text of its default values.
	/// </summary>
	public bool IsSnippet { get; init; }
}
