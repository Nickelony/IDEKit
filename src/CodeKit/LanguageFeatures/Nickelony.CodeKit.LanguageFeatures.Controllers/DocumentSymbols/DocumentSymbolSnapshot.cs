using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>The symbols of one answer, with the line map of the text they describe.</summary>
/// <param name="Symbols">
/// The symbols the provider answered, in provider order; their offsets address the text of <paramref name="LineMap"/>.
/// </param>
/// <param name="LineMap">
/// The line map of the text that the request carried, which turns a symbol offset into a line and a line into its text.
/// </param>
public sealed record DocumentSymbolSnapshot(IReadOnlyList<DocumentSymbol> Symbols, TextLineMap LineMap)
{
	/// <summary>The snapshot of a document that has no symbols yet.</summary>
	public static DocumentSymbolSnapshot Empty { get; } = new([], TextLineMap.Build(string.Empty));
}
