using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Names the client application in the <c>clientInfo</c> member of the initialize request.</summary>
public sealed record ClientInfoPayload
{
	/// <summary>The name of the client application.</summary>
	[JsonPropertyName("name")]
	public required string Name { get; init; }

	/// <summary>The version of the client application, or <see langword="null"/> to send none.</summary>
	[JsonPropertyName("version")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Version { get; init; }
}
