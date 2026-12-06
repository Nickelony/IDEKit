using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a dynamic capability unregistration request from the language server.</summary>
/// <param name="Unregistrations">
/// The requested capability removals. The options of <c>LspSerialization.ForMessages</c> skip a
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
/// <param name="Id">
/// The identifier of the registration to remove, or <see langword="null"/> when the server sent none.
/// </param>
/// <param name="Method">
/// The method of the registration to remove, or <see langword="null"/> when the server sent none.
/// </param>
/// <remarks>
/// Both stay nullable although LSP marks them required, so a missing member does not fail deserialization
/// of an entire request. A host ignores an unregistration without an identifier.
/// </remarks>
public readonly record struct CapabilityUnregistrationPayload(
	[property: JsonPropertyName("id")] string? Id,
	[property: JsonPropertyName("method")] string? Method
);
