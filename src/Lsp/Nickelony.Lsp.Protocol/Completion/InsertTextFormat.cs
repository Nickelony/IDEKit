namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Describes the format of a completion item's insertion text, using the LSP <c>InsertTextFormat</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined
/// range stays representable as an unnamed enum value; hosts that cannot act on an unknown format treat
/// it like <see cref="PlainText"/>.
/// The enum can grow as a later protocol version adds a format, so a host that switches over it keeps a default branch.
/// </remarks>
public enum InsertTextFormat
{
	/// <summary>The text is inserted as it is, with no placeholders; the wire value is <c>1</c>.</summary>
	PlainText = 1,

	/// <summary>The insertion text is a snippet with placeholders, tabstops, and escapes; the wire value is <c>2</c>.</summary>
	Snippet = 2,
}
