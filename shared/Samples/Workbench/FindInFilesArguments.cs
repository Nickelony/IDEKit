using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that lists every match in the files of the open folder.</summary>
/// <param name="Search">What to look for, or <see langword="null"/> for the search of the find and replace window.</param>
/// <param name="MaxCount">The most matches to return.</param>
internal sealed record FindInFilesArguments(
	[property: Description("What to look for. Omit it to use the search of the find and replace window.")] SampleSearchOptions? Search = null,

	[property: Description(
		"The most matches to return, in file order and then text order. The answer sets truncated when there are more, and total is always the full count. Default 200."
	)]
		int MaxCount = 200
);
