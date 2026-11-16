using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Represents the <c>textDocument/inlayHint</c> provider capability, which the server advertises as a boolean
/// or an options object.
/// </summary>
/// <param name="IsSupported">Whether the server supports <c>textDocument/inlayHint</c>.</param>
/// <param name="ResolveProvider">
/// Whether the server supports <c>inlayHint/resolve</c>, or <see langword="null"/> when the server did not advertise
/// the flag.
/// </param>
[JsonConverter(typeof(InlayHintProviderCapabilityJsonConverter))]
internal readonly record struct InlayHintProviderCapability(bool IsSupported, bool? ResolveProvider);
