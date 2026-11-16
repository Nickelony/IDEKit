using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;

/// <summary>
/// Identifies one occurrence of the symbol at the caret, with the way the occurrence uses the symbol.
/// </summary>
/// <param name="Range">
/// The span of the occurrence in the text of the request, whose offsets are zero-based UTF-16 code units.
/// </param>
/// <param name="Kind">How the occurrence uses the symbol.</param>
public readonly record struct DocumentHighlight(TextRange Range, DocumentHighlightKind Kind);
