using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents what a server asked for in its <c>save</c> option of <c>textDocumentSync</c>.</summary>
public readonly record struct SaveOptionsPayload
{
	/// <summary>Whether the <c>textDocument/didSave</c> notification carries the saved text.</summary>
	[JsonPropertyName("includeText")]
	public bool IncludeText { get; init; }
}
