using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the query command that reads the diagnostics of an open document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="MaxCount">The most diagnostics to return.</param>
internal sealed record ReadDiagnosticsArguments(
	[property: Description("The full path of an open document. Omit it to read the diagnostics of the active document.")] string? Path = null,

	[property: Description(
		"The most diagnostics to return, in document order. The answer sets truncated when there are more, and total is always the full count. Default 200."
	)]
		int MaxCount = 200
);
