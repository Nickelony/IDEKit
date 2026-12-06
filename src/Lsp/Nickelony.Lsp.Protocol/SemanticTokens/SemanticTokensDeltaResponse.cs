using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the answer to <c>textDocument/semanticTokens/full/delta</c>: either the edits to the previous token set
/// or a new token set.
/// </summary>
/// <param name="ResultId">
/// The id of the resulting token set, which the next delta request names as its previous result,
/// or <see langword="null"/> when the server sent none, which leaves no token set to ask a delta against.
/// </param>
/// <param name="Data">
/// The complete token stream when the server answered with a new token set instead of edits,
/// otherwise <see langword="null"/>.
/// </param>
/// <param name="Edits">
/// The edits to the previous token stream when the server answered with a delta, otherwise <see langword="null"/>.
/// </param>
/// <remarks>
/// <see cref="Data"/> and <see cref="Edits"/> are read as the server sent them, so a malformed entry fails
/// the whole answer.
/// </remarks>
public readonly record struct SemanticTokensDeltaResponse(
	[property: JsonPropertyName("resultId")] string? ResultId,
	[property: JsonPropertyName("data")] IReadOnlyList<int>? Data,
	[property: JsonPropertyName("edits")] IReadOnlyList<SemanticTokensEditPayload>? Edits
);

/// <summary>Represents one edit to a token stream.</summary>
/// <param name="Start">The index of the first integer of the stream that the edit replaces.</param>
/// <param name="DeleteCount">The number of integers the edit removes.</param>
/// <param name="Data">The integers that take their place, or <see langword="null"/> for none.</param>
public readonly record struct SemanticTokensEditPayload(
	[property: JsonPropertyName("start")] int Start,
	[property: JsonPropertyName("deleteCount")] int DeleteCount,
	[property: JsonPropertyName("data")] IReadOnlyList<int>? Data
);
