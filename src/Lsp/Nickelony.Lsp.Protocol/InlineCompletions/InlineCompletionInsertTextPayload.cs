namespace Nickelony.Lsp.Protocol;

/// <summary>
/// The text of an inline completion item, which the protocol sends as a plain string or as a snippet.
/// </summary>
/// <param name="Value">
/// The text, with the snippet syntax of the protocol when <paramref name="IsSnippet"/> is set.
/// </param>
/// <param name="IsSnippet">Whether <paramref name="Value"/> is a snippet, which a string value never is.</param>
public sealed record InlineCompletionInsertTextPayload(string Value, bool IsSnippet);
