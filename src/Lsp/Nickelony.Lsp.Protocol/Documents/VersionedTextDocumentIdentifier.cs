using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Identifies a versioned text document in protocol notifications.</summary>
/// <param name="Uri">The URI of the document, in the form the protocol writes.</param>
/// <param name="Version">The version number of the document, which increases with each change.</param>
/// <remarks>
/// The notification shape requires the version, unlike the workspace-edit shape that uses
/// <see cref="OptionalVersionedTextDocumentIdentifier"/> with an optional version.
/// </remarks>
public readonly record struct VersionedTextDocumentIdentifier(
	[property: JsonPropertyName("uri")] string Uri,
	[property: JsonPropertyName("version")] int Version
);
