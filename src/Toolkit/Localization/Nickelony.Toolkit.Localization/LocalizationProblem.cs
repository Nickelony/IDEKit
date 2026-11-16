namespace Nickelony.Toolkit.Localization;

/// <summary>What a localizer found wrong while it loaded a file or resolved a string.</summary>
/// <remarks>
/// The enum can grow as the localizer learns another problem to report, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum LocalizationProblemKind
{
	/// <summary>No loaded language holds the key, so the string shows the last segment of the key.</summary>
	MissingKey = 1,

	/// <summary>The file of a key exists in no language of the fallback chain.</summary>
	MissingFile = 2,

	/// <summary>A file could not be read or is not valid JSON, so its strings are missing.</summary>
	BrokenFile = 3,

	/// <summary>
	/// A translated string holds a placeholder that the arguments do not fill or that the formatter cannot read.
	/// </summary>
	BadPlaceholder = 4,

	/// <summary>The language requested has no files in the source.</summary>
	MissingLanguage = 5,
}

/// <summary>Describes one problem that a localizer reports once.</summary>
/// <param name="Kind">What went wrong.</param>
/// <param name="Message">A sentence for a log or a status line.</param>
/// <param name="Key">
/// The key that was resolved, or <see langword="null"/> when the problem is not about one key.
/// </param>
/// <param name="Language">
/// The language tag that the problem concerns, or <see langword="null"/> when there is none.
/// </param>
/// <param name="FileName">The file that the problem concerns, or <see langword="null"/> when there is none.</param>
/// <param name="Exception">The exception that caused it, or <see langword="null"/> when there was none.</param>
public sealed record LocalizationProblem(
	LocalizationProblemKind Kind,
	string Message,
	string? Key = null,
	string? Language = null,
	string? FileName = null,
	Exception? Exception = null
);
