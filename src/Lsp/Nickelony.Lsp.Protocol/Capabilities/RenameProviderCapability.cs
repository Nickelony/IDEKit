using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the <c>textDocument/rename</c> provider capability, which the server may advertise as either a boolean or an options object.
/// </summary>
/// <param name="IsSupported">Whether the server supports <c>textDocument/rename</c>.</param>
/// <param name="PrepareProvider">
/// Whether the server supports <c>textDocument/prepareRename</c>, or <see langword="null"/> when the server did not advertise the flag.
/// </param>
[JsonConverter(typeof(RenameProviderCapabilityJsonConverter))]
public readonly record struct RenameProviderCapability(bool IsSupported, bool? PrepareProvider);
