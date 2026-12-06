namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Describes an additional annotation the server attached to a completion item, using the LSP
/// <c>CompletionItemTag</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined range stays
/// representable as an unnamed enum value; a host that does not recognize a tag ignores it.
/// The enum can grow as a later protocol version adds a tag, so a host that switches over it keeps a default branch.
/// </remarks>
public enum CompletionItemTag
{
	/// <summary>The item is deprecated, usually drawn struck through; the wire value is <c>1</c>.</summary>
	Deprecated = 1,
}
