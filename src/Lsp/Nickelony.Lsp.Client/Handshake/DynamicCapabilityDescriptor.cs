using System.Text.Json;

namespace Nickelony.Lsp.Client;

/// <summary>One capability that the server registered dynamically on the current connection.</summary>
/// <param name="Id">The identifier that the matching unregistration repeats.</param>
/// <param name="Method">The method the registration enables.</param>
/// <param name="Options">The registration options, or <see langword="null"/> when the server sent none.</param>
internal sealed record DynamicCapabilityDescriptor(string Id, string Method, JsonElement? Options);
