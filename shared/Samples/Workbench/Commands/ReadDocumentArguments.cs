using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the query command that reads an open document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="MaxTextCharacters">The most characters of text to return.</param>
internal sealed record ReadDocumentArguments(
	[property: Description("The full path of an open document, or the untitled URI that file.newFile answered. Omit it to read the active document.")]
		string? Path = null,

	[property: Description(
		"The most UTF-16 code units of text to return. The answer sets textTruncated when the document is longer, and textLength is always the full length. Default 20000."
	)]
		int MaxTextCharacters = 20_000
);
