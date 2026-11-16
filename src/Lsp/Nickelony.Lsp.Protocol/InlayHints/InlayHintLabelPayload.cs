using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the label of an inlay hint, which the server sends as a string or as a list of parts.</summary>
/// <param name="Parts">
/// The parts of the label in order; a plain string reads as one part that carries only its text.
/// </param>
/// <remarks>
/// A label whose only part carries nothing but text writes back as a string, and any other label writes
/// as a list of parts, so a hint that goes back in an <c>inlayHint/resolve</c> request is a label the server can read.
/// </remarks>
[JsonConverter(typeof(InlayHintLabelPayloadJsonConverter))]
public sealed record InlayHintLabelPayload(IReadOnlyList<InlayHintLabelPartPayload> Parts)
{
	/// <summary>The text of every part joined, which is the label a host draws.</summary>
	public string Text => string.Concat(Parts.Select(static part => part.Value));
}
