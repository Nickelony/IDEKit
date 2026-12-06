using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents a command of the Language Server Protocol: the identifier to execute plus its optional title and
/// arguments, as a code action or a completion item attaches one.
/// </summary>
/// <param name="Title">The command title, or <see langword="null"/> when the server omitted it.</param>
/// <param name="Command">
/// The command identifier to execute, or <see langword="null"/> when the server sent none.
/// </param>
/// <param name="Arguments">
/// The command arguments in wire order, or <see langword="null"/> when the server sent none.
/// </param>
/// <remarks>
/// <see cref="Command"/> stays nullable although LSP marks it required, so a missing member does not fail
/// deserialization of an entire response. A host treats a command without an identifier as unusable.
/// </remarks>
public readonly record struct CommandPayload(
	[property: JsonPropertyName("title")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title,
	[property: JsonPropertyName("command")] string? Command,

	[property: JsonPropertyName("arguments")]
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		IReadOnlyList<JsonElement>? Arguments
);
