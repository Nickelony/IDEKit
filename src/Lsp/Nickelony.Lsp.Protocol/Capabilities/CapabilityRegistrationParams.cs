using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a dynamic capability registration request from the language server.</summary>
/// <param name="Registrations">The requested capability registrations. Null entries are skipped during binding.</param>
/// <remarks>
/// The array is not copied, so treat it as read-only.
/// </remarks>
public readonly record struct CapabilityRegistrationParams(
	[property: JsonPropertyName("registrations")] CapabilityRegistrationPayload[]? Registrations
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
