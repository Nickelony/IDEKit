using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Roslyn;

/// <summary>The edit that the Roslyn language server writes after a typed character.</summary>
/// <param name="Range">The range to replace, counted the way the server counts lines.</param>
/// <param name="NewText">
/// The replacement text, with the snippet syntax of the protocol when <paramref name="IsSnippet"/> is set.
/// </param>
/// <param name="IsSnippet">Whether <paramref name="NewText"/> is a snippet.</param>
internal sealed record AutoInsertEdit(TextPositionRange Range, string NewText, bool IsSnippet);
