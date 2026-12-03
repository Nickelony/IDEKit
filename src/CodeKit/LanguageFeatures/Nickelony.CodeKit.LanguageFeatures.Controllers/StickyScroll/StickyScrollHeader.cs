using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;

/// <summary>
/// The header line of one scope that a viewport is inside, which sticky scroll pins to the top of the view.
/// </summary>
/// <param name="Symbol">The symbol whose scope the header opens.</param>
/// <param name="LineIndex">The zero-based line on which the symbol starts.</param>
/// <param name="Text">The text of that line without its line terminator.</param>
public sealed record StickyScrollHeader(DocumentSymbol Symbol, int LineIndex, string Text);
