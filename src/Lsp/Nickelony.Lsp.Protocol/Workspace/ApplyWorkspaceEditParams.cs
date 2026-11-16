using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents a <c>workspace/applyEdit</c> request: an edit that the server asks the client to apply to the workspace.
/// </summary>
/// <param name="Label">
/// The label that describes the edit to the user, or <see langword="null"/> when the server sent none.
/// </param>
/// <param name="Edit">The edit to apply.</param>
public readonly record struct ApplyWorkspaceEditParams(
	[property: JsonPropertyName("label")] string? Label,
	[property: JsonPropertyName("edit")] WorkspaceEditPayload Edit
);
