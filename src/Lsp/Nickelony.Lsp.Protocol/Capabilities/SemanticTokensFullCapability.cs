using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the semantic tokens full capability advertised by the server.</summary>
/// <param name="IsSupported">Whether full semantic token requests are supported.</param>
[JsonConverter(typeof(SemanticTokensFullCapabilityJsonConverter))]
public readonly record struct SemanticTokensFullCapability(bool IsSupported);
