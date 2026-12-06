namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Describes an annotation on a symbol in a document-symbol, workspace-symbol, or call or type hierarchy entry,
/// using the LSP <c>SymbolTag</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined range stays
/// representable as an unnamed enum value.
/// </remarks>
public enum SymbolTag
{
	/// <summary>The symbol is deprecated; the wire value is <c>1</c>.</summary>
	Deprecated = 1,
}
