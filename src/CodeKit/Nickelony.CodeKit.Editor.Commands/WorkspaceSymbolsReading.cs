namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the query command that searches the symbols of the workspace answers.</summary>
/// <param name="Query">The text that was searched for.</param>
/// <param name="Total">The number of symbols the search found inside the workspace folders.</param>
/// <param name="Truncated">Whether <paramref name="Symbols"/> holds fewer than <paramref name="Total"/>.</param>
/// <param name="Symbols">The symbols in the order the language servers ranked them, up to the requested count.</param>
internal sealed record WorkspaceSymbolsReading(string Query, int Total, bool Truncated, IReadOnlyList<WorkspaceSymbolReading> Symbols);
