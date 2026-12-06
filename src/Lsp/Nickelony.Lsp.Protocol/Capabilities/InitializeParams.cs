using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the parameters of the LSP initialize request.</summary>
/// <param name="ProcessId">
/// The identifier of the client process, which the server
/// may watch to exit when the client does, or <see langword="null"/> when the server cannot see the client's process,
/// as behind a container or a remote host.
/// </param>
/// <param name="InitializationOptions">
/// The host's initialization options, or <see langword="null"/> when the host supplied none.
/// </param>
/// <param name="RootUri">
/// The URI of the primary workspace root, or <see langword="null"/> for a folderless session.
/// </param>
/// <param name="WorkspaceFolders">
/// The workspace folders in the caller's order, or <see langword="null"/> for a folderless session.
/// </param>
/// <param name="Capabilities">The client capabilities after the client enforced the ones it cannot honor.</param>
/// <remarks>
/// <para>
/// A positional member that is <see langword="null"/> is written as a JSON <c>null</c>, which the protocol
/// allows for each of them. An optional member (<see cref="Locale"/>, <see cref="ClientInfo"/> and <see cref="Trace"/>)
/// is omitted from the wire when it is unset.
/// </para>
/// <para>
/// <see cref="RootUri"/> and <see cref="WorkspaceFolders"/> state the same roots: the client sends
/// the first folder as <see cref="RootUri"/>, which the specification keeps for servers that predate workspace folders.
/// A host that replaces one in <c>LanguageServerClientOptions.InitializeParametersFactory</c> keeps
/// the other consistent, and that member's documentation says what the client normalizes afterward.
/// </para>
/// </remarks>
public readonly record struct InitializeParams(
	[property: JsonPropertyName("processId")] int? ProcessId,
	[property: JsonPropertyName("initializationOptions")] JsonNode? InitializationOptions,
	[property: JsonPropertyName("rootUri")] string? RootUri,
	[property: JsonPropertyName("workspaceFolders")] IReadOnlyList<WorkspaceFolder>? WorkspaceFolders,
	[property: JsonPropertyName("capabilities")] JsonObject Capabilities
)
{
	/// <summary>
	/// The locale of the user interface as a language tag such as <c>en-US</c>, or <see langword="null"/> to send none.
	/// </summary>
	[JsonPropertyName("locale")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Locale { get; init; }

	/// <summary>The name and version of the client, or <see langword="null"/> to send none.</summary>
	[JsonPropertyName("clientInfo")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public ClientInfoPayload? ClientInfo { get; init; }

	/// <summary>
	/// The trace level the server starts with, or <see langword="null"/> to send none, which the server reads
	/// as <see cref="TraceValue.Off"/>.
	/// </summary>
	[JsonPropertyName("trace")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public TraceValue? Trace { get; init; }

	/// <summary>
	/// The members of the request that no property names, keyed by wire name, or <see langword="null"/> to send none.
	/// </summary>
	/// <remarks>
	/// Each entry is written beside the modeled members, so a key that names a modeled member
	/// would repeat it. A host sets that member through its property.
	/// </remarks>
	[JsonExtensionData]
	public IDictionary<string, JsonElement>? ExtensionData { get; init; }
}
