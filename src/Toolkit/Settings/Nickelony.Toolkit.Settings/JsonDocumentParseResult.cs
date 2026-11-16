using System.Text.Json.Nodes;

namespace Nickelony.Toolkit.Settings;

/// <summary>
/// The JSON of a file once it parsed and, for a versioned document, was upgraded; otherwise, the reason it did not.
/// </summary>
/// <param name="Node">
/// The parsed document without its version property, or <see langword="null"/> when the file was rejected.
/// </param>
/// <param name="FileVersion">The version the file was written at, or 0 when the file carries none.</param>
/// <param name="RejectionReason">Why the file was rejected; otherwise, <see langword="null"/>.</param>
/// <param name="Exception">The exception behind the rejection, or <see langword="null"/> when there was none.</param>
internal sealed record JsonDocumentParseResult(JsonNode? Node, int FileVersion, string? RejectionReason, Exception? Exception)
{
	internal static JsonDocumentParseResult Rejected(string reason, Exception? exception) =>
		new(Node: null, FileVersion: 0, RejectionReason: reason, exception);
}
