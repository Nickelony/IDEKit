using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the filters under which the server wants to hear about one file operation.</summary>
/// <param name="Filters">
/// The filters; a file whose operation matches none of them is not reported. A filter that is malformed is left out, so it narrows what the server
/// hears about and does not fail the capabilities of the server.
/// </param>
public readonly record struct FileOperationRegistrationPayload(
	[property: JsonPropertyName("filters")] [property: JsonConverter(typeof(TolerantCollectionJsonConverter<FileOperationFilterPayload>))]
		IReadOnlyList<FileOperationFilterPayload>? Filters
);
