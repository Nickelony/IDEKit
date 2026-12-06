namespace Nickelony.Lsp.Protocol;

/// <summary>Describes what an inlay hint tells, using the LSP <c>InlayHintKind</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined
/// range stays representable as an unnamed enum value, so a host that maps the kind onto its own vocabulary
/// chooses its own fallback.
/// The enum can grow as a later protocol version adds a kind, so a host that switches over it keeps a default branch.
/// </remarks>
public enum InlayHintKind
{
	/// <summary>A hint that shows the type of an expression; the wire value is <c>1</c>.</summary>
	Type = 1,

	/// <summary>A hint that shows the name of the parameter an argument is passed to; the wire value is <c>2</c>.</summary>
	Parameter = 2,
}
