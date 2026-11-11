using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the payload of <c>workspace/willRenameFiles</c> and <c>workspace/didRenameFiles</c>.</summary>
/// <param name="Files">The files or folders that are renamed.</param>
public readonly record struct RenameFilesParams([property: JsonPropertyName("files")] IReadOnlyList<FileRenamePayload> Files);

/// <summary>Represents one file or folder that is renamed or moved.</summary>
/// <param name="OldUri">The URI before the rename.</param>
/// <param name="NewUri">The URI after the rename.</param>
public readonly record struct FileRenamePayload(
	[property: JsonPropertyName("oldUri")] string OldUri,
	[property: JsonPropertyName("newUri")] string NewUri
);
