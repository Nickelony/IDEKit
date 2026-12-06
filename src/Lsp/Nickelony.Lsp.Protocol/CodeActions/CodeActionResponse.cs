using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the typed top-level code-action payload returned by a language server.</summary>
/// <remarks>
/// Contains every entry with a usable title, in response order. An entry without one is skipped with a warning,
/// and a payload that is not an array yields an empty response.
/// </remarks>
[JsonConverter(typeof(CodeActionResponseJsonConverter))]
public sealed class CodeActionResponse
{
	/// <summary>Creates a response that holds a read-only copy of the code-action entries.</summary>
	/// <param name="actions">
	/// The usable code-action entries returned by the server, or <see langword="null"/> for none, which reads as an
	/// empty list.
	/// </param>
	public CodeActionResponse(IReadOnlyList<CodeActionPayload>? actions) =>
		Actions = actions is null ? [] : Array.AsReadOnly([.. actions]);

	/// <summary>The usable code-action entries returned by the server, in response order.</summary>
	public IReadOnlyList<CodeActionPayload> Actions { get; }
}
