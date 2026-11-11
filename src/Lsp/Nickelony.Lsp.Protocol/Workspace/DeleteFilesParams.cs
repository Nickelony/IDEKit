using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the payload of <c>workspace/willDeleteFiles</c> and <c>workspace/didDeleteFiles</c>.</summary>
/// <param name="Files">The files or folders that are deleted.</param>
public readonly record struct DeleteFilesParams([property: JsonPropertyName("files")] IReadOnlyList<FileDeletePayload> Files);

/// <summary>Represents one file or folder that is deleted.</summary>
/// <param name="Uri">The URI of the file or folder that is deleted.</param>
public readonly record struct FileDeletePayload([property: JsonPropertyName("uri")] string Uri);
