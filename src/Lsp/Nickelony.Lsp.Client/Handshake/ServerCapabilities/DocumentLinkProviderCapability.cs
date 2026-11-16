using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Represents the <c>textDocument/documentLink</c> provider capability, which the server advertises
/// as an options object.
/// </summary>
/// <param name="IsSupported">Whether the server supports <c>textDocument/documentLink</c>.</param>
/// <param name="ResolveProvider">
/// Whether the server supports <c>documentLink/resolve</c>, or <see langword="null"/> when the server did not advertise
/// the flag.
/// </param>
/// <remarks>
/// A server that advertises the plain boolean form is read the same way, with no resolve flag.
/// </remarks>
[JsonConverter(typeof(DocumentLinkProviderCapabilityJsonConverter))]
internal readonly record struct DocumentLinkProviderCapability(bool IsSupported, bool? ResolveProvider);
