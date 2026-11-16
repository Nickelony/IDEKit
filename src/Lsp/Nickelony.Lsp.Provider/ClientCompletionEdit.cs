using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The edit that a client command of a completion item stands for, which the commit applies in place of the item's
/// own edit.
/// </summary>
/// <remarks>
/// The range addresses the text that the completion request was made for. The commit extends the range over the word
/// typed since the request, as it does for the edit of any item, and keeps the text as written, so the server's
/// indentation stays.
/// </remarks>
public sealed record ClientCompletionEdit
{
	/// <summary>The range of the document that the edit replaces.</summary>
	public required TextPositionRange Range { get; init; }

	/// <summary>The text that replaces the range.</summary>
	public required string NewText { get; init; }

	/// <summary>
	/// Whether <see cref="NewText"/> uses the snippet syntax of the protocol, so the commit expands it.
	/// </summary>
	public bool IsSnippet { get; init; }

	/// <summary>
	/// The offset of the caret in the document that the edit produces, or <see langword="null"/> to leave the caret
	/// after the text.
	/// </summary>
	/// <remarks>
	/// The offset counts from the start of the document, not from the start of the range. A snippet places
	/// the caret itself, so the offset does not apply when <see cref="IsSnippet"/> is <see langword="true"/>.
	/// </remarks>
	public int? ResultingCaretOffset { get; init; }
}
