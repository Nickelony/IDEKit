using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the typed result of the LSP initialize request.</summary>
internal sealed record InitializeResponse
{
	[JsonPropertyName("capabilities")]
	public ServerCapabilities? Capabilities { get; init; }

	// The optional name and version of the server. The element stays raw so that a server which states them in another shape never fails
	// the start over a member that only identifies it.
	[JsonPropertyName("serverInfo")]
	public JsonElement? ServerInfo { get; init; }
}
