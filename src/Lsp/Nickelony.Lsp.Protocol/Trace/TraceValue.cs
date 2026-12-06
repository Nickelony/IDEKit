using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Describes how much of its own work a server reports through <c>$/logTrace</c>, using the LSP
/// <c>TraceValue</c> mapping.
/// </summary>
/// <remarks>
/// The wire values are the strings <c>off</c>, <c>messages</c> and <c>verbose</c>. A string outside them reads
/// as <see cref="Off"/>.
/// The enum can grow as a later protocol version adds a value, so a host that switches over it keeps a default branch.
/// </remarks>
[JsonConverter(typeof(TraceValueJsonConverter))]
public enum TraceValue
{
	/// <summary>The server reports nothing.</summary>
	Off = 0,

	/// <summary>The server reports a message for each request and notification it handles.</summary>
	Messages = 1,

	/// <summary>The server also reports the details of each message.</summary>
	Verbose = 2,
}
