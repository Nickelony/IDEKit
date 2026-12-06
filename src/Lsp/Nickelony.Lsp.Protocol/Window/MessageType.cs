namespace Nickelony.Lsp.Protocol;

/// <summary>Describes the message severity of a window message, using the LSP <c>MessageType</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values. A value outside the defined range, including a member that a later
/// protocol version adds, stays representable as an unnamed enum value and is treated like <see cref="Log"/>, as is
/// a missing severity.
/// The enum can grow as a later protocol version adds a type, so a host that switches over it keeps a default branch.
/// </remarks>
public enum MessageType
{
	/// <summary>An error message, the highest severity; the wire value is <c>1</c>.</summary>
	Error = 1,

	/// <summary>A warning message; the wire value is <c>2</c>.</summary>
	Warning = 2,

	/// <summary>An informational message that needs no action; the wire value is <c>3</c>.</summary>
	Info = 3,

	/// <summary>A message that is only logged; the wire value is <c>4</c>.</summary>
	Log = 4,

	/// <summary>
	/// A debug message, below a log message, which the protocol defines from version 3.18; the wire value is <c>5</c>.
	/// </summary>
	Debug = 5,
}
