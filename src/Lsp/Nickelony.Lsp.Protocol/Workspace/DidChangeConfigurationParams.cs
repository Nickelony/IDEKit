using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the typed payload for a <c>workspace/didChangeConfiguration</c> notification.</summary>
/// <param name="Settings">
/// The current workspace settings object: a <see cref="System.Text.Json.JsonElement"/>, or any object the serializer
/// options can write. A host DTO keeps the member casing of the options that write it, so serialize it with
/// <see cref="LspSerialization.ForPayloads"/>, or send it through <c>Nickelony.Lsp.Client</c>, which does so.
/// </param>
public readonly record struct DidChangeConfigurationParams([property: JsonPropertyName("settings")] object Settings);
