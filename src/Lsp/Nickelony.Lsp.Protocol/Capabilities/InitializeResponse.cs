using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the typed result of the LSP initialize request.</summary>
public sealed record InitializeResponse
{
	[JsonPropertyName("capabilities")]
	public ServerCapabilities? Capabilities { get; init; }
}
