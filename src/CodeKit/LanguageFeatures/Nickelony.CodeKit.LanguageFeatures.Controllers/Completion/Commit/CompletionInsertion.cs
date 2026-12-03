using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;

/// <summary>
/// The text a completion item inserts, where the caret lands inside it, and the tabstops of a snippet.
/// </summary>
/// <param name="Text">The text to insert, with a snippet already expanded.</param>
/// <param name="CaretOffsetInText">
/// The offset inside <paramref name="Text"/> where the caret lands, or <see langword="null"/> to place the caret
/// after the inserted text.
/// </param>
/// <remarks>
/// A host that rewrites the text of a snippet keeps the tabstop navigation of the commit by returning the rewritten
/// text with <see cref="Placeholders"/> remapped to it.
/// </remarks>
public readonly record struct CompletionInsertion(string Text, int? CaretOffsetInText)
{
	/// <summary>
	/// The tabstops of a snippet as ranges into <see cref="Text"/>, or <see langword="null"/> for an insertion
	/// that is plain text.
	/// </summary>
	/// <remarks>
	/// The ranges describe the text of this insertion, not the text it was resolved from, so an insertion whose text
	/// changed carries ranges remapped to the new text. The record compares the list by reference.
	/// </remarks>
	public IReadOnlyList<SnippetPlaceholder>? Placeholders { get; init; }
}
