namespace Nickelony.Lsp.Protocol;

/// <summary>Describes how an occurrence of a symbol uses it, using the LSP <c>DocumentHighlightKind</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined
/// range stays representable as an unnamed enum value, so a host that maps the kind onto its own vocabulary
/// chooses its own fallback.
/// The enum can grow as a later protocol version adds a kind, so a host that switches over it keeps a default branch.
/// </remarks>
public enum DocumentHighlightKind
{
	/// <summary>A textual occurrence, such as a mention in a comment; the wire value is <c>1</c>.</summary>
	Text = 1,

	/// <summary>An occurrence that reads the symbol; the wire value is <c>2</c>.</summary>
	Read = 2,

	/// <summary>An occurrence that writes the symbol; the wire value is <c>3</c>.</summary>
	Write = 3,
}
