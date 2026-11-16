using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the query command that reads the diagnostics of one document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="MaxCount">The most diagnostics to return.</param>
internal sealed record GetDiagnosticsArguments(
	[property: Description("The path or URI of a document, open or not. Omit it to read the diagnostics of the active document.")]
		string? Path = null,

	[property: Description(
		"The most diagnostics to return, in document order. The answer sets truncated when there are more, and total is always the full count. Default 200."
	)]
		int MaxCount = 200
);
