namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the query command that lists the symbols of a document answers.</summary>
/// <param name="Path">The local path of the document, or its URI when it is not a file.</param>
/// <param name="Total">The number of symbols the provider listed, counting the nested ones.</param>
/// <param name="Truncated">Whether <paramref name="Symbols"/> holds fewer than <paramref name="Total"/>.</param>
/// <param name="Symbols">
/// The top-level symbols in document order, each with the symbols nested in it, up to the requested count in all.
/// </param>
internal sealed record DocumentSymbolsReading(string Path, int Total, bool Truncated, IReadOnlyList<SymbolReading> Symbols);
