using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the query command that reads the selection of an open document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="MaxTextLength">The most characters of selected text to return.</param>
[Description("Reads the selection of an open document and the caret. The answer is read-only. Coordinates in the answer are zero-based: an offset counts UTF-16 code units from the start of the text, so the first character is offset 0; lineIndex counts lines from 0; character counts UTF-16 code units from the start of its line, from 0. The end of a range is exclusive. An empty selection has length 0 and offset equal to caretOffset.")]
internal sealed record ReadSelectionArguments(
	[property: Description("The full path of an open document. Omit it to read the selection of the active document.")] string? Path = null,
	[property: Description("The most UTF-16 code units of selected text to return. The answer sets textTruncated when the selection is longer, and length is always the full length. Default 20000.")]
		int MaxTextLength = 20_000
);
