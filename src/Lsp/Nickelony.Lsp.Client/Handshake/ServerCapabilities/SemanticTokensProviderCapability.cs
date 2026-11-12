using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents semantic tokens capabilities advertised by the server.</summary>
internal readonly record struct SemanticTokensProviderCapability
{
	[JsonPropertyName("full")]
	public SemanticTokensFullPayload? Full { get; init; }

	[JsonPropertyName("range")]
	public SupportedCapability? Range { get; init; }

	[JsonPropertyName("legend")]
	public SemanticTokensLegendPayload? Legend { get; init; }
}
