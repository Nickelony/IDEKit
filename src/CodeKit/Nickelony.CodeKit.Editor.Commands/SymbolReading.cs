using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>One symbol of a document as the command that lists the symbols reports it, with the symbols nested in it.</summary>
/// <param name="Name">The name of the symbol.</param>
/// <param name="Kind">What the symbol declares.</param>
/// <param name="Detail">A short line the provider gives beside the name, such as a signature, or <see langword="null"/> for none.</param>
/// <param name="Range">The zero-based range of the whole declaration, or <see langword="null"/> when the provider gives none.</param>
/// <param name="SelectionRange">The zero-based range of the name, or <see langword="null"/> when the provider gives none.</param>
/// <param name="Children">The symbols declared inside this one.</param>
internal sealed record SymbolReading(
	string Name,
	DocumentSymbolKind Kind,
	string? Detail,
	TextPositionRange? Range,
	TextPositionRange? SelectionRange,
	IReadOnlyList<SymbolReading> Children
);
