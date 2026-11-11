using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the payload of a <c>workspace/didChangeWorkspaceFolders</c> notification.</summary>
/// <param name="Event">The folders the change added and removed.</param>
public readonly record struct DidChangeWorkspaceFoldersParams([property: JsonPropertyName("event")] WorkspaceFoldersChangeEventPayload Event);

/// <summary>Represents the folders that one change of the workspace folders added and removed.</summary>
/// <param name="Added">The folders that joined the workspace.</param>
/// <param name="Removed">The folders that left the workspace.</param>
public readonly record struct WorkspaceFoldersChangeEventPayload(
	[property: JsonPropertyName("added")] IReadOnlyList<WorkspaceFolder> Added,
	[property: JsonPropertyName("removed")] IReadOnlyList<WorkspaceFolder> Removed
);
