using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the <c>textDocument/codeLens</c> provider capability, which the server advertises as an options object.</summary>
/// <param name="IsSupported">Whether the server supports <c>textDocument/codeLens</c>.</param>
/// <param name="ResolveProvider">
/// Whether the server supports <c>codeLens/resolve</c>, or <see langword="null"/> when the server did not advertise the flag.
/// </param>
[JsonConverter(typeof(CodeLensProviderCapabilityJsonConverter))]
public readonly record struct CodeLensProviderCapability(bool IsSupported, bool? ResolveProvider);
