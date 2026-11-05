using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that replaces every match of a search in a document.</summary>
/// <param name="Search">What to look for, or <see langword="null"/> for the search of the find and replace window.</param>
/// <param name="ReplacementText">The text that takes the place of each match, or <see langword="null"/> for the replace text of the window.</param>
/// <param name="Path">The document to change.</param>
internal sealed record ReplaceAllArguments(
	[property: Description("What to look for. Omit it to use the search of the find and replace window.")] SampleSearchOptions? Search = null,

	[property: Description(
		"The text that takes the place of each match. Empty deletes the matches. Omit it to use the replace text of the find and replace window."
	)]
		string? ReplacementText = null,

	[property: Description("The full path of an open document, or a path relative to the open folder. Omit it to change the active document.")]
		string? Path = null
);
