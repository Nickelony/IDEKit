using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>
/// The arguments of the command that replaces every match of a search in the files of the open folder.
/// </summary>
/// <param name="Search">What to look for, or <see langword="null"/> for the search of the find bar.</param>
/// <param name="ReplacementText">
/// The text that takes the place of each match, or <see langword="null"/> for the replace text of the find bar.
/// </param>
/// <param name="Include">The globs a file must match to change, or <see langword="null"/> for every file.</param>
/// <param name="Exclude">
/// The globs of the files and folders that stay out, or <see langword="null"/> for the defaults.
/// </param>
internal sealed record ReplaceInFilesArguments(
	[property: Description("What to look for. Omit it to use the search of the find bar.")] SampleSearchOptions? Search = null,

	[property: Description(
		"The text that takes the place of each match. Empty deletes the matches. Omit it to use the replace text of the find bar."
	)]
		string? ReplacementText = null,

	[property: Description("Globs in the .gitignore grammar that a file must match to change, such as [\"*.lua\"]. Omit it to change every file.")]
		IReadOnlyList<string>? Include = null,

	[property: Description(
		"Globs in the .gitignore grammar of the files and folders to leave out. Omit it to leave out only the state folder and .git."
	)]
		IReadOnlyList<string>? Exclude = null
);
