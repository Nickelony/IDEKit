using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a typed diagnostics notification raised by the language server for a document URI.</summary>
/// <param name="Uri">
/// The document URI receiving diagnostics, or <see langword="null"/> when the notification carried no uri
/// that could be read (<see cref="IsMalformed"/> is then <see langword="true"/>).
/// </param>
/// <param name="Version">
/// The document version associated with the diagnostics, or <see langword="null"/> when the server sent
/// none or one that is not an integer.
/// </param>
/// <param name="Diagnostics">
/// The diagnostic entries for the document, or <see langword="null"/> when the notification carried no diagnostics
/// array that could be read (<see cref="IsMalformed"/> is then <see langword="true"/>); an empty list clears
/// the document.
/// </param>
/// <remarks>
/// <para>
/// The payload is immutable, so one instance is shared with every subscriber: <see cref="Diagnostics"/> is a read-only
/// copy that the payload makes when it is constructed or assigned, and a later change of the list that was passed in
/// does not reach it. Malformed entries are dropped individually with a warning.
/// </para>
/// <para>
/// A payload the converter could not read as a well-formed notification is flagged through <see cref="IsMalformed"/>.
/// The client drops malformed notifications at the RPC target, so a malformed payload can never surface as an empty
/// diagnostics list that consumers would apply as "clear".
/// </para>
/// </remarks>
[JsonConverter(typeof(PublishDiagnosticsParamsJsonConverter))]
public sealed record PublishDiagnosticsParams(
	[property: JsonPropertyName("uri")] string? Uri,
	[property: JsonPropertyName("version")] int? Version,
	IReadOnlyList<DiagnosticPayload>? Diagnostics
)
{
	private readonly IReadOnlyList<DiagnosticPayload>? _diagnostics = Copy(Diagnostics);

	/// <summary>
	/// The diagnostic entries for the document, or <see langword="null"/> when the notification carried no diagnostics
	/// array that could be read (<see cref="IsMalformed"/> is then <see langword="true"/>); an empty list clears
	/// the document.
	/// </summary>
	/// <remarks>
	/// The list is a read-only copy of the sequence that was assigned, so a <c>with</c> expression cannot bypass it. The entries
	/// and their nested values are shared with the sequence that was assigned and are read-only.
	/// </remarks>
	[JsonPropertyName("diagnostics")]
	public IReadOnlyList<DiagnosticPayload>? Diagnostics
	{
		get => _diagnostics;
		init => _diagnostics = Copy(value);
	}

	/// <summary>
	/// Whether the payload could not be read as a well-formed notification (a malformed root,
	/// a malformed or missing <c>uri</c>, or a malformed or missing <c>diagnostics</c> array).
	/// </summary>
	/// <remarks>
	/// Payloads constructed in code
	/// default to <see langword="false"/>; only the converter sets the flag. The client's RPC target drops malformed
	/// payloads instead of raising <c>ILanguageServerClient.DiagnosticsPublished</c>, so the flag is observable mainly
	/// when a host deserializes the payload itself.
	/// </remarks>
	public bool IsMalformed { get; init; }

	private static ReadOnlyCollection<DiagnosticPayload>? Copy(IReadOnlyList<DiagnosticPayload>? diagnostics) =>
		diagnostics is null ? null : Array.AsReadOnly([.. diagnostics]);
}
