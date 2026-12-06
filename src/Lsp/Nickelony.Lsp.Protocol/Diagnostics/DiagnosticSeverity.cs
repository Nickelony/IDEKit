namespace Nickelony.Lsp.Protocol;

/// <summary>Describes the severity of a diagnostic, using the LSP <c>DiagnosticSeverity</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined range stays
/// representable as an unnamed enum value, and hosts decide how to present unknown or missing severities.
/// The enum can grow as a later protocol version adds a severity, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum DiagnosticSeverity
{
	/// <summary>A problem that must be fixed, the highest severity; the wire value is <c>1</c>.</summary>
	Error = 1,

	/// <summary>A problem that probably should be fixed; the wire value is <c>2</c>.</summary>
	Warning = 2,

	/// <summary>A message that points at something worth knowing; the wire value is <c>3</c>.</summary>
	Information = 3,

	/// <summary>A hint, the lowest severity; the wire value is <c>4</c>.</summary>
	Hint = 4,
}
