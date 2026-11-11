using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the payload of <c>workspace/willCreateFiles</c> and <c>workspace/didCreateFiles</c>.</summary>
/// <param name="Files">The files or folders that are created.</param>
public readonly record struct CreateFilesParams([property: JsonPropertyName("files")] IReadOnlyList<FileCreatePayload> Files);

/// <summary>Represents one file or folder that is created.</summary>
/// <param name="Uri">The URI of the new file or folder.</param>
public readonly record struct FileCreatePayload([property: JsonPropertyName("uri")] string Uri);
