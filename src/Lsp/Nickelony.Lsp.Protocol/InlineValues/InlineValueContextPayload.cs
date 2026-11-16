using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Describes the stopped debugger that an inline value request lists the values for.</summary>
/// <param name="FrameId">
/// The identifier of the stack frame the debugger stopped in, as the debug adapter numbers its frames.
/// </param>
/// <param name="StoppedLocation">
/// The range of the document where the debugger stopped, which the values do not go past.
/// </param>
public readonly record struct InlineValueContextPayload(
	[property: JsonPropertyName("frameId")] int FrameId,
	[property: JsonPropertyName("stoppedLocation")] RangePayload StoppedLocation
);
