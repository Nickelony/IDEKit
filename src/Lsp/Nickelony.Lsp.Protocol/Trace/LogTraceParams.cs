using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the parameters of a <c>$/logTrace</c> notification, which carries a trace message of the server.
/// </summary>
/// <param name="Message">The trace message, or <see langword="null"/> when the server omitted it.</param>
/// <param name="Verbose">
/// The details of the message, which a server sends only at the <see cref="TraceValue.Verbose"/> level, or
/// <see langword="null"/> when the server sent none.
/// </param>
public readonly record struct LogTraceParams(
	[property: JsonPropertyName("message")] string? Message,
	[property: JsonPropertyName("verbose")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Verbose = null
);
