using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the filters under which the server wants to hear about one file operation.</summary>
/// <param name="Filters">
/// The filters; a file whose operation matches none of them is not reported. A filter that is malformed
/// is left out, so it narrows what the server hears about and does not fail the capabilities of the server.
/// </param>
internal readonly record struct FileOperationRegistrationOptionsPayload(
	[property: JsonPropertyName("filters")]
	[property: JsonConverter(typeof(TolerantListJsonConverter<FileOperationFilterPayload>))]
		IReadOnlyList<FileOperationFilterPayload>? Filters
);
