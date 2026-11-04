using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the answer to a <c>workspace/applyEdit</c> request.</summary>
/// <param name="Applied">Whether the client applied the edit.</param>
/// <param name="FailureReason">Why the client did not apply the edit, or <see langword="null"/> when it did.</param>
public readonly record struct ApplyWorkspaceEditResponse(
	[property: JsonPropertyName("applied")] bool Applied,
	[property: JsonPropertyName("failureReason")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureReason = null
);
