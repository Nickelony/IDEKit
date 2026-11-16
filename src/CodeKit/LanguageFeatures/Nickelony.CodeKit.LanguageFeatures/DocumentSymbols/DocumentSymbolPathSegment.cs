namespace Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

/// <summary>
/// One level of the symbol path of an offset: the symbol that contains it, and every symbol of that level.
/// </summary>
/// <param name="Symbol">The symbol of this level that contains the offset.</param>
/// <param name="Siblings">
/// The symbols of this level in provider order, <paramref name="Symbol"/> included, which a breadcrumb offers
/// as alternatives.
/// </param>
public readonly record struct DocumentSymbolPathSegment(DocumentSymbol Symbol, IReadOnlyList<DocumentSymbol> Siblings);
