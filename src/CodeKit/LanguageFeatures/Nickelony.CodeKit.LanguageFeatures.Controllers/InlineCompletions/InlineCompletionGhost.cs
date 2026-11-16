namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;

/// <summary>The faded text an editor shows after the caret for the current suggestion.</summary>
/// <param name="Offset">The offset of the caret, which the text follows.</param>
/// <param name="Text">
/// The part of the suggestion that the document does not hold yet, which leaves out the end that the text
/// after the caret already holds, because the suggestion replaces it.
/// </param>
/// <param name="Index">The zero-based position of the suggestion among the ones on offer.</param>
/// <param name="Count">The number of suggestions on offer, which the user steps through.</param>
/// <remarks>
/// The text can span several lines, and an editor may show only its first line.
/// </remarks>
public readonly record struct InlineCompletionGhost(int Offset, string Text, int Index, int Count);
