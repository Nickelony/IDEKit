using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a dynamic capability registration request from the language server.</summary>
/// <param name="Registrations">
/// The requested capability registrations. The options of <see cref="LspSerialization.ForMessages"/> skip a
/// <see langword="null"/> entry while they bind the list, and a default <see cref="JsonSerializerOptions"/> throws on it.
/// </param>
public readonly record struct CapabilityRegistrationParams(
	[property: JsonPropertyName("registrations")] IReadOnlyList<CapabilityRegistrationPayload>? Registrations
);

/// <summary>Represents one capability that the language server registers dynamically.</summary>
/// <param name="Id">The identifier that the matching unregistration repeats.</param>
/// <param name="Method">The method that the registration enables, such as <c>textDocument/hover</c>.</param>
public readonly record struct CapabilityRegistrationPayload(
	[property: JsonPropertyName("id")] string? Id,
	[property: JsonPropertyName("method")] string? Method
)
{
	/// <summary>
	/// The options of the registration, whose shape the method decides, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	[JsonPropertyName("registerOptions")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public JsonElement? RegisterOptions { get; init; }
}
