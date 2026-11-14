using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the query command that lists the symbols of a document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="Filter">The text that narrows the symbols by name.</param>
/// <param name="MaxCount">The most symbols to return.</param>
internal sealed record GetDocumentSymbolsArguments(
	[property: Description("The path or URI of a document, open or not. Omit it to list the symbols of the active document.")] string? Path = null,

	[property: Description(
		"Keeps the symbols whose name contains this text, without regard to case, and the symbols that contain such a symbol. Omit it to list every symbol."
	)]
		string? Filter = null,

	[property: Description(
		"The most symbols to return, counting nested ones, in document order. The answer sets truncated when there are more, and total is always the "
			+ "full count. Default 200."
	)]
		int MaxCount = 200
);
