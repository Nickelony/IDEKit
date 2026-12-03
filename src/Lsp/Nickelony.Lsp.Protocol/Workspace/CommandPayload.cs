using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents a command of the Language Server Protocol: the identifier to execute plus its optional title and arguments,
/// as a code action or a completion item attaches one.
/// </summary>
/// <param name="Title">The command title, or <see langword="null"/> when the server omitted it.</param>
/// <param name="Command">The command identifier to execute.</param>
/// <param name="Arguments">
/// The command arguments in wire order, or <see langword="null"/> when the server sent none.
/// </param>
public readonly record struct CommandPayload(
	[property: JsonPropertyName("title")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title,
	[property: JsonPropertyName("command")] string? Command,

	[property: JsonPropertyName("arguments")]
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		IReadOnlyList<JsonElement>? Arguments
);
