using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the parameters of a <c>workspace/configuration</c> request.</summary>
/// <param name="Items">
/// The requested configuration sections in request order, or <see langword="null"/> when the server sent none, which
/// reads as no entries; a <see langword="null"/> or malformed entry is preserved
/// as a <see cref="WorkspaceConfigurationItemPayload.IsMalformed"/> placeholder so the response stays positionally
/// aligned with the request.
/// </param>
public readonly record struct WorkspaceConfigurationParams([property: JsonPropertyName("items")] WorkspaceConfigurationItemPayload[]? Items);

/// <summary>Identifies a single configuration section requested from the host.</summary>
/// <param name="Section">
/// The dotted configuration section name; <see langword="null"/> requests the whole settings root.
/// </param>
/// <remarks>
/// The item carries <c>scopeUri</c> as an init-only property, so a host that answers one resource from its own settings
/// reads it.
/// </remarks>
public readonly record struct WorkspaceConfigurationItemPayload([property: JsonPropertyName("section")] string? Section)
{
	/// <summary>
	/// The URI of the resource the settings are requested for, or <see langword="null"/> for the global settings.
	/// </summary>
	[JsonPropertyName("scopeUri")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? ScopeUri { get; init; }

	/// <summary>Whether the request entry was <see langword="null"/> or malformed.</summary>
	/// <remarks>
	/// The host answers a malformed entry with a <see langword="null"/> configuration value, because there is no section
	/// to resolve for it. An item constructed in code defaults to <see langword="false"/>; only the converter sets the flag.
	/// </remarks>
	[JsonIgnore]
	public bool IsMalformed { get; init; }
}
