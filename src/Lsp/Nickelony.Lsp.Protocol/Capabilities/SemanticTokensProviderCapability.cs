using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents semantic tokens capabilities advertised by the server.</summary>
public readonly record struct SemanticTokensProviderCapability
{
	[JsonPropertyName("full")]
	public SemanticTokensFullCapability? Full { get; init; }

	[JsonPropertyName("legend")]
	public SemanticTokensLegendCapability? Legend { get; init; }
}
