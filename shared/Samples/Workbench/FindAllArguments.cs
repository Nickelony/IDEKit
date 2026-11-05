using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that lists every match in a document.</summary>
/// <param name="Search">What to look for, or <see langword="null"/> for the search of the find and replace window.</param>
/// <param name="Path">The document to search.</param>
/// <param name="MaxCount">The most matches to return.</param>
internal sealed record FindAllArguments(
	[property: Description("What to look for. Omit it to use the search of the find and replace window.")] SampleSearchOptions? Search = null,

	[property: Description("The full path of an open document, or a path relative to the open folder. Omit it to search the active document.")]
		string? Path = null,

	[property: Description(
		"The most matches to return, in text order. The answer sets truncated when there are more, and total is always the full count. Default 200."
	)]
		int MaxCount = 200
);
