using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The edit that the profile builds from the command of a completion item, with the format of its text.
/// </summary>
/// <param name="Edit">The edit, whose range is a range of the text that the request was made for.</param>
/// <param name="Format">The format of the edit's text.</param>
internal readonly record struct CompletionClientEdit(CompletionTextEdit Edit, CompletionInsertTextFormat Format);
