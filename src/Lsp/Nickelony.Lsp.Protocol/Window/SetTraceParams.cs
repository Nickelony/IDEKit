using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the parameters of the <c>$/setTrace</c> notification that sets the trace level of the server.
/// </summary>
/// <param name="Value">The trace level the server reports at.</param>
public readonly record struct SetTraceParams([property: JsonPropertyName("value")] TraceValue Value);
