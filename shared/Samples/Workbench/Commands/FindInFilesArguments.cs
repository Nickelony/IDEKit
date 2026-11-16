using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that lists every match in the files of the open folder.</summary>
/// <param name="Search">What to look for, or <see langword="null"/> for the search of the find bar.</param>
/// <param name="MaxCount">The most matches to return.</param>
/// <param name="Include">The globs a file must match to be searched, or <see langword="null"/> for every file.</param>
/// <param name="Exclude">
/// The globs of the files and folders that stay out, or <see langword="null"/> for the defaults.
/// </param>
internal sealed record FindInFilesArguments(
	[property: Description("What to look for. Omit it to use the search of the find bar.")] SampleSearchOptions? Search = null,

	[property: Description(
		"The most matches to return, in file order and then text order. The answer sets truncated when there are more, and total is always the full count. Default 200."
	)]
		int MaxCount = 200,

	[property: Description(
		"Globs in the .gitignore grammar that a file must match to be searched, such as [\"*.lua\"]. Omit it to search every file."
	)]
		IReadOnlyList<string>? Include = null,

	[property: Description(
		"Globs in the .gitignore grammar of the files and folders to leave out. Omit it to leave out only the state folder and .git."
	)]
		IReadOnlyList<string>? Exclude = null
);
