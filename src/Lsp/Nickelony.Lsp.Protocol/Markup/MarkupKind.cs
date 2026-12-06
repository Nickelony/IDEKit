using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Describes how markup text is interpreted, using the LSP <c>MarkupKind</c> mapping.</summary>
/// <remarks>
/// The protocol spells the values <c>plaintext</c> and <c>markdown</c>, and they serialize that way.
/// A value the protocol does not define reads as <see cref="PlainText"/>.
/// The enum can grow as a later protocol version adds a format, so a host that switches over it keeps a default branch.
/// </remarks>
[JsonConverter(typeof(MarkupKindJsonConverter))]
public enum MarkupKind
{
	/// <summary>Text that is shown as it is; the wire value is <c>plaintext</c>.</summary>
	PlainText = 0,
	/// <summary>Markdown text; the wire value is <c>markdown</c>.</summary>
	Markdown = 1,
}
