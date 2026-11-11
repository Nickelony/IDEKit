using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the filters under which the server wants to hear about one file operation.</summary>
/// <param name="Filters">The filters; a file whose operation matches none of them is not reported.</param>
public readonly record struct FileOperationRegistrationPayload(
	[property: JsonPropertyName("filters")] IReadOnlyList<FileOperationFilterPayload>? Filters
);
