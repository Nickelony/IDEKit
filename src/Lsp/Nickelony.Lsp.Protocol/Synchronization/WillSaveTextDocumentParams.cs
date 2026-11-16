using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the payload of a <c>textDocument/willSave</c> notification
/// and of a <c>textDocument/willSaveWaitUntil</c> request.
/// </summary>
/// <param name="TextDocument">The document that is about to be saved.</param>
/// <param name="Reason">Why the document is saved.</param>
public readonly record struct WillSaveTextDocumentParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("reason")] TextDocumentSaveReason Reason
);
