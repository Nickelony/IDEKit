namespace Nickelony.Lsp.Protocol;

/// <summary>Describes an annotation on a diagnostic, using the LSP <c>DiagnosticTag</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined range stays
/// representable as an unnamed enum value.
/// The enum can grow as a later protocol version adds a tag, so a host that switches over it keeps a default branch.
/// </remarks>
public enum DiagnosticTag
{
	/// <summary>Unused or unnecessary code, usually drawn faded out; the wire value is <c>1</c>.</summary>
	Unnecessary = 1,
	/// <summary>Deprecated or obsolete code, usually drawn struck through; the wire value is <c>2</c>.</summary>
	Deprecated = 2,
}
