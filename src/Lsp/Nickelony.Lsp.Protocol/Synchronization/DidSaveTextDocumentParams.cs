using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the typed payload for a <c>textDocument/didSave</c> notification.</summary>
/// <param name="TextDocument">The saved document identifier.</param>
/// <param name="Text">
/// The saved text, or <see langword="null"/> when the server did not ask for it through the <c>includeText</c> option
/// of its <c>save</c> capability.
/// </param>
public readonly record struct DidSaveTextDocumentParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("text")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null
);
