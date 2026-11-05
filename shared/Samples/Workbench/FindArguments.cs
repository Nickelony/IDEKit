using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the commands that select the next or the previous match in a document.</summary>
/// <param name="Search">What to look for, or <see langword="null"/> for the search of the find and replace window.</param>
/// <param name="Path">The document to search.</param>
internal sealed record FindArguments(
	[property: Description("What to look for. Omit it to use the search of the find and replace window.")] SampleSearchOptions? Search = null,

	[property: Description("The full path of an open document, or a path relative to the open folder. Omit it to search the active document.")]
		string? Path = null
);
