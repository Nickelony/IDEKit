using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the query command that reads an open document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="MaxTextLength">The most characters of text to return.</param>
[Description("Reads an open document: its path, language, version, unsaved state and text. The answer is read-only. Offsets into the text are zero-based UTF-16 code units.")]
internal sealed record ReadDocumentArguments(
	[property: Description("The full path of an open document. Omit it to read the active document.")] string? Path = null,
	[property: Description("The most UTF-16 code units of text to return. The answer sets textTruncated when the document is longer, and textLength is always the full length. Default 20000.")]
		int MaxTextLength = 20_000
);
