using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Names the client application in the <c>clientInfo</c> member of the initialize request.</summary>
/// <param name="Name">The name of the client application.</param>
/// <param name="Version">The version of the client application, or <see langword="null"/> to send none.</param>
public readonly record struct ClientInfoPayload(
	[property: JsonPropertyName("name")] string Name,
	[property: JsonPropertyName("version")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Version = null
);
