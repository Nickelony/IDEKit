using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Represents the pull-diagnostics provider capability, which the server may advertise as a boolean
/// or as an options object.
/// </summary>
/// <param name="IsSupported">Whether the server answers <c>textDocument/diagnostic</c>.</param>
/// <param name="Identifier">
/// The identifier of the diagnostic source, which a pull request repeats so the server answers that source alone,
/// or <see langword="null"/> when the server stated none.
/// </param>
/// <param name="WorkspaceDiagnostics">
/// Whether the server also answers <c>workspace/diagnostic</c> for the whole workspace.
/// </param>
[JsonConverter(typeof(DiagnosticProviderCapabilityJsonConverter))]
internal readonly record struct DiagnosticProviderCapability(bool IsSupported, string? Identifier, bool WorkspaceDiagnostics = false);
