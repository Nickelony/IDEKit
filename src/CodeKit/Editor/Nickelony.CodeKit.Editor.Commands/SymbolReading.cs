using System.ComponentModel;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// One symbol of a document as the command that lists the symbols reports it, with the symbols nested in it.
/// </summary>
/// <param name="Name">The name of the symbol.</param>
/// <param name="Kind">What the symbol declares, as the identifier of its <see cref="DocumentSymbolKind"/>.</param>
/// <param name="Detail">
/// A short line the provider gives beside the name, such as a signature, or <see langword="null"/> for none.
/// </param>
/// <param name="Range">
/// The zero-based range of the whole declaration, or <see langword="null"/> when the provider gives none.
/// </param>
/// <param name="SelectionRange">
/// The zero-based range of the name, or <see langword="null"/> when the provider gives none.
/// </param>
/// <param name="Children">The symbols declared inside this one.</param>
internal sealed record SymbolReading(
	string Name,
	[Description(SymbolReading.KindDescription)] DocumentSymbolKind Kind,
	string? Detail,
	TextPositionRange? Range,
	TextPositionRange? SelectionRange,
	IReadOnlyList<SymbolReading> Children
)
{
	// The kind serializes as a string without a list of its values, so the schema of an answer says what the string holds.
	internal const string KindDescription =
		"The kind of the symbol, as a string: a well-known name such as Function, Class, Variable or Section, Generic for a kind that the language server does not define, or an identifier that the host or the server names beyond them.";
}
