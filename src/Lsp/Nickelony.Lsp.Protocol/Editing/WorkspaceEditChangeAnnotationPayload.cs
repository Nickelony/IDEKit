using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one change annotation attached to a workspace edit.</summary>
/// <param name="Label">
/// The human-readable label shown for the annotation, or <see langword="null"/> when the server sent none.
/// </param>
/// <param name="NeedsConfirmation">
/// Whether applying the annotated change requires confirmation,
/// or <see langword="null"/> when the server omitted it, which means <see langword="false"/>.
/// </param>
/// <param name="Description">
/// The description of the annotated change, or <see langword="null"/> when the server sent none.
/// </param>
public readonly record struct WorkspaceEditChangeAnnotationPayload(
	[property: JsonPropertyName("label")] string? Label,
	[property: JsonPropertyName("needsConfirmation")] bool? NeedsConfirmation,
	[property: JsonPropertyName("description")] string? Description
);
