using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;

/// <summary>Resolves the text a completion item inserts and the caret position inside it.</summary>
public static class CompletionInsertionResolver
{
	/// <summary>Resolves the insertion of an item.</summary>
	/// <param name="item">The item that is committed.</param>
	/// <param name="snippetExpander">
	/// Expands the text of a snippet item, or <see langword="null"/> for <see cref="SnippetExpander.Default"/>.
	/// </param>
	/// <returns>The text to insert, the caret offset inside it, and the tabstops of a snippet.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The edit payload supersedes the plain insertion text, as the LSP
	/// text-edit semantics require, so an item that carries one inserts its replacement text. A snippet is expanded
	/// and the caret lands after the text of its final tabstop when it has one. An item that inserts
	/// plain text has no <see cref="CompletionInsertion.Placeholders"/>, and the expander
	/// is not consulted; its caret offset is the <see cref="CompletionTextEdit.CaretOffsetInNewText"/> of the item's
	/// edit, or <see langword="null"/> when the edit names none. A snippet whose expander returns
	/// <see langword="default"/>, which the contract forbids, inserts its text as plain text.
	/// </remarks>
	public static CompletionInsertion Resolve(CompletionItem item, ISnippetExpander? snippetExpander = null)
	{
		ArgumentNullException.ThrowIfNull(item);

		string text = item.TextEdit?.NewText ?? item.InsertText;

		if (item.InsertTextFormat != CompletionInsertTextFormat.Snippet)
			return new CompletionInsertion(text, item.TextEdit?.CaretOffsetInNewText);

		SnippetExpansion expansion = (snippetExpander ?? SnippetExpander.Default).Expand(text);

		// A default expansion is no valid result of an expander. The commit runs on the UI thread, so a throw would lose it, and the text goes in as
		// it came.
		return expansion.Placeholders is null ? new CompletionInsertion(text, CaretOffsetInText: null) : Resolve(expansion);
	}

	/// <summary>Resolves the insertion of an expanded snippet.</summary>
	/// <param name="expansion">The expansion of the snippet that is committed.</param>
	/// <returns>
	/// The expanded text, the caret offset after the text of its final tabstop or no caret offset
	/// when it has none, and the placeholders of <paramref name="expansion"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// The placeholders of <paramref name="expansion"/> are <see langword="null"/>.
	/// </exception>
	public static CompletionInsertion Resolve(SnippetExpansion expansion)
	{
		ArgumentNullException.ThrowIfNull(expansion.Placeholders);

		foreach (SnippetPlaceholder placeholder in expansion.Placeholders)
		{
			if (placeholder.Index == 0)
				return new CompletionInsertion(expansion.Text, placeholder.Range.EndOffset) { Placeholders = expansion.Placeholders };
		}

		return new CompletionInsertion(expansion.Text, CaretOffsetInText: null) { Placeholders = expansion.Placeholders };
	}
}
