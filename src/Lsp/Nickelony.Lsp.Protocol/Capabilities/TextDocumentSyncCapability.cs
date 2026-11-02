using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the text-document synchronization capability advertised by the server.</summary>
/// <param name="Kind">The negotiated synchronization kind.</param>
[JsonConverter(typeof(TextDocumentSyncCapabilityJsonConverter))]
public readonly record struct TextDocumentSyncCapability(TextDocumentSyncKind Kind)
{
	/// <summary>What the server asked for in its <c>save</c> option, or <see langword="null"/> when it asked for no <c>textDocument/didSave</c>.</summary>
	/// <remarks>
	/// The wire accepts a boolean or an options object; both forms read as a value here, and <c>false</c> reads as <see langword="null"/>.
	/// </remarks>
	public SaveOptionsPayload? Save { get; init; }
}
