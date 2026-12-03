using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the query command that reads the selection of an open document.</summary>
/// <param name="Path">The document to read.</param>
/// <param name="MaxTextCharacters">The most characters of selected text to return.</param>
internal sealed record ReadSelectionArguments(
	[property: Description("The full path of an open document. Omit it to read the selection of the active document.")] string? Path = null,

	[property: Description(
		"The most UTF-16 code units of selected text to return. The answer sets textTruncated when the selection is longer, and length is always the full length. Default 20000."
	)]
		int MaxTextCharacters = 20_000
);
