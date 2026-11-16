using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the typed top-level signature-help payload returned by a language server.</summary>
/// <remarks>
/// A JSON <see langword="null"/> response deserializes to a <see langword="null"/> response,
/// and a payload without a <c>signatures</c> property leaves <see cref="Signatures"/> as <see langword="null"/>.
/// Malformed signature and parameter elements become empty placeholders instead of failing the whole response.
/// That keeps the <c>activeSignature</c> and <c>activeParameter</c> indexes aligned with the entries
/// the server sent. A signature element that is not an object, and a parameter element that is neither an object
/// nor a JSON <see langword="null"/>, log a warning.
/// </remarks>
[JsonConverter(typeof(SignatureHelpPayloadJsonConverter))]
public sealed class SignatureHelpPayload
{
	/// <summary>
	/// The index of the active signature,
	/// or <see langword="null"/> when the server omitted it, sent <see langword="null"/>, or sent a value
	/// that is not an integer.
	/// </summary>
	[JsonPropertyName("activeSignature")]
	public int? ActiveSignature { get; init; }

	/// <summary>
	/// The index of the active parameter of the active signature, which a signature without its own value inherits.
	/// </summary>
	[JsonPropertyName("activeParameter")]
	public SignatureHelpActiveParameterPayload ActiveParameter { get; init; }

	/// <summary>
	/// The signatures the server offers, or <see langword="null"/> when the server
	/// omitted the list, sent <see langword="null"/>, or sent a value that is not an array.
	/// </summary>
	[JsonPropertyName("signatures")]
	public IReadOnlyList<SignatureInformationPayload>? Signatures { get; init; }
}
