using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the typed result of the LSP initialize request.</summary>
internal sealed record InitializeResponse
{
	[JsonPropertyName("capabilities")]
	public ServerCapabilities? Capabilities { get; init; }
}
