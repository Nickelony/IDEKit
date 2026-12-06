using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a dynamic capability unregistration request from the language server.</summary>
/// <param name="Unregistrations">
/// The requested capability removals. The options of <see cref="LspSerialization.ForMessages"/> skip a
/// <see langword="null"/> entry while they bind the list, and a default <see cref="JsonSerializerOptions"/> throws on it.
/// </param>
/// <remarks>
/// The reader accepts both <c>unregistrations</c> and the misspelled <c>unregisterations</c> that the protocol uses.
/// </remarks>
[JsonConverter(typeof(CapabilityUnregistrationParamsJsonConverter))]
public readonly record struct CapabilityUnregistrationParams(IReadOnlyList<CapabilityUnregistrationPayload>? Unregistrations);

/// <summary>
/// One registration that the server asks the client to remove, named by its <c>id</c> and its <c>method</c>.
/// </summary>
public readonly record struct CapabilityUnregistrationPayload(
	[property: JsonPropertyName("id")] string? Id,
	[property: JsonPropertyName("method")] string? Method
);
