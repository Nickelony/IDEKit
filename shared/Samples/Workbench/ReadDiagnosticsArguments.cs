using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the query command that reads the diagnostics of an open document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="MaxCount">The most diagnostics to return.</param>
[Description("Reads the diagnostics the editor shows for an open document, in document order, with the range each one covers in the text as it is now. The answer is read-only, and a diagnostic can lag a recent edit by a moment. Coordinates in the answer are zero-based: an offset counts UTF-16 code units from the start of the text, so the first character is offset 0; lineIndex counts lines from 0; character counts UTF-16 code units from the start of its line, from 0. The end of a range is exclusive.")]
internal sealed record ReadDiagnosticsArguments(
	[property: Description("The full path of an open document. Omit it to read the diagnostics of the active document.")] string? Path = null,
	[property: Description("The most diagnostics to return, in document order. The answer sets truncated when there are more, and total is always the full count. Default 200.")]
		int MaxCount = 200
);
