namespace Nickelony.Toolkit.Localization;

/// <summary>What a localizer found wrong while it loaded a file or resolved a string.</summary>
/// <remarks>
/// The enum can grow as the localizer learns another issue to report, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum LocalizationIssueKind
{
	/// <summary>No loaded language holds the key, so the string shows the last segment of the key.</summary>
	MissingKey = 1,

	/// <summary>The file of a key exists in no language of the fallback chain.</summary>
	MissingFile = 2,

	/// <summary>
	/// A file could not be read or is not valid JSON, so its strings are missing, or the source could not tell whether a
	/// language exists, so <see cref="Localizer.LoadLanguage"/> skipped that language.
	/// </summary>
	InvalidFile = 3,

	/// <summary>
	/// A translated string holds a placeholder that the arguments do not fill or that the formatter cannot read.
	/// </summary>
	InvalidPlaceholder = 4,

	/// <summary>The source does not hold the language that was requested.</summary>
	MissingLanguage = 5,

	/// <summary>
	/// The language whose file holds the forms has no plural rule, so <see cref="Localizer.GetPlural"/> selects the form
	/// by the English rule.
	/// </summary>
	MissingPluralRule = 6,

	/// <summary>
	/// A file holds a reserved member that starts with <c>$</c> and that this version does not read: the member is
	/// ignored, and an object of ordinal or select forms is skipped whole.
	/// </summary>
	UnsupportedMarker = 7,
}

/// <summary>Describes one issue that a localizer reports once.</summary>
/// <param name="Kind">What went wrong.</param>
/// <param name="Message">A sentence for a log or a status line.</param>
/// <param name="Key">The key that was resolved, or <see langword="null"/> when the issue is not about one key.</param>
/// <param name="LanguageTag">
/// The language tag that the issue concerns, or <see langword="null"/> when there is none.
/// </param>
/// <param name="FileName">The file that the issue concerns, or <see langword="null"/> when there is none.</param>
/// <param name="Exception">The exception that caused it, or <see langword="null"/> when there was none.</param>
public sealed record LocalizationIssue(
	LocalizationIssueKind Kind,
	string Message,
	string? Key = null,
	string? LanguageTag = null,
	string? FileName = null,
	Exception? Exception = null
);
