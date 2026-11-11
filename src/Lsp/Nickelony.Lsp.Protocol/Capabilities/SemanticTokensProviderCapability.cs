using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents semantic tokens capabilities advertised by the server.</summary>
public readonly record struct SemanticTokensProviderCapability
{
	[JsonPropertyName("full")]
	public SemanticTokensFullPayload? Full { get; init; }

	[JsonPropertyName("range")]
	public SupportedCapability? Range { get; init; }

	[JsonPropertyName("legend")]
	public SemanticTokensLegendPayload? Legend { get; init; }
}
