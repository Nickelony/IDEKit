using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents what a server asked for in its <c>save</c> option of <c>textDocumentSync</c>.</summary>
internal readonly record struct SaveOptionsPayload
{
	/// <summary>Whether the <c>textDocument/didSave</c> notification carries the saved text.</summary>
	[JsonPropertyName("includeText")]
	public bool IncludeText { get; init; }
}
