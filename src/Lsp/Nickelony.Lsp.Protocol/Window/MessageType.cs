namespace Nickelony.Lsp.Protocol;

/// <summary>Describes the message severity of a window message, using the LSP <c>MessageType</c> mapping.</summary>
/// <remarks>
/// The numeric values match the protocol values. A value outside the defined range stays representable as an unnamed enum value, and a missing
/// severity is treated like <see cref="Log"/>.
/// </remarks>
public enum MessageType
{
	Error = 1,

	Warning = 2,

	Information = 3,

	Log = 4,

	/// <summary>A debug message, below a log message, which the protocol defines from version 3.18.</summary>
	Debug = 5,
}
