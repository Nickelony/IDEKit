using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Represents the <c>textDocument/codeLens</c> provider capability, which the server advertises as an options object.
/// </summary>
/// <param name="IsSupported">Whether the server supports <c>textDocument/codeLens</c>.</param>
/// <param name="ResolveProvider">
/// Whether the server supports <c>codeLens/resolve</c>, or <see langword="null"/> when the server did not advertise
/// the flag.
/// </param>
[JsonConverter(typeof(CodeLensProviderCapabilityJsonConverter))]
internal readonly record struct CodeLensProviderCapability(bool IsSupported, bool? ResolveProvider);
