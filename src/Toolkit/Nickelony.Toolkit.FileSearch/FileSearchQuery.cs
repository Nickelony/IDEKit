using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>What a search over a folder looks for, and which files it reads.</summary>
/// <param name="Pattern">The text to find, or a regular expression when <see cref="UseRegex"/> is set.</param>
/// <remarks>
/// In a regular expression, <c>^</c> and <c>$</c> anchor at each line of LF and CRLF text, and <c>$</c> never holds
/// between the carriage return and the line feed of one line break. A match can span lines, and <c>.</c> and a class
/// such as <c>\s</c> can match a carriage return. A match of no characters is not a result. Whole-word matching puts
/// <c>\b</c> at both ends of the pattern, so a pattern that starts or ends with a character other than a letter,
/// a digit or an underscore matches no word boundary there.
/// </remarks>
public sealed record FileSearchQuery(string Pattern)
{
	private readonly IReadOnlyList<string> _includeGlobs = [];
	private readonly IReadOnlyList<string> _excludeGlobs = [".git"];

	/// <summary>Whether upper and lower case differ; <see langword="false"/> by default.</summary>
	public bool MatchCase { get; init; }

	/// <summary>Whether a match must start and end on a word boundary.</summary>
	public bool MatchWholeWord { get; init; }

	/// <summary>Whether <see cref="Pattern"/> is a regular expression and not literal text.</summary>
	public bool UseRegex { get; init; }

	/// <summary>
	/// The globs a file must match to be searched, in the grammar of <c>PathGlobFilter</c>; empty (the default)
	/// searches every file the other settings leave in.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A file is searched when its name or its path below the root matches a glob,
	/// or when a folder above it does, so <c>*.cs</c> finds the C# files at any depth and <c>src</c> finds every file
	/// below a <c>src</c> folder.
	/// </remarks>
	public IReadOnlyList<string> IncludeGlobs
	{
		get => _includeGlobs;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_includeGlobs = value;
		}
	}

	/// <summary>
	/// The globs of the files and folders that stay out of the search; the <c>.git</c> folder by default.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyList<string> ExcludeGlobs
	{
		get => _excludeGlobs;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_excludeGlobs = value;
		}
	}

	/// <summary>
	/// Whether the search leaves out the files and folders that the <c>.gitignore</c> files below the root list;
	/// <see langword="true"/> by default.
	/// </summary>
	public bool HonorGitIgnore { get; init; } = true;

	/// <summary>
	/// The comparison that decides whether casing matters in a glob and a path; the rule of the current platform
	/// by default.
	/// </summary>
	public LocalPathComparisonPolicy PathComparison { get; init; } = LocalPathComparisonPolicy.ForCurrentPlatform;

	/// <summary>The size in bytes above which a file on disk is skipped; 2 MiB by default.</summary>
	/// <remarks>
	/// The unsaved text of an open document is searched whatever its size.
	/// </remarks>
	public long MaxFileBytes { get; init; } = 2L * 1024 * 1024;

	/// <summary>
	/// The number of matches after which the search stops and reports itself truncated; 20,000 by default.
	/// </summary>
	public int MaxMatches { get; init; } = 20_000;

	/// <summary>
	/// The number of files with a match after which the search stops and reports itself truncated; 5,000 by default.
	/// </summary>
	public int MaxMatchedFiles { get; init; } = 5_000;

	/// <summary>Describes what makes the query unusable.</summary>
	/// <returns>The reason, or <see langword="null"/> when the query can run.</returns>
	/// <remarks>
	/// A host shows the reason while the user types a regular expression. The reasons are an empty pattern,
	/// a regular expression that does not parse, and a limit below one.
	/// </remarks>
	public string? Validate()
	{
		if (string.IsNullOrEmpty(Pattern))
			return "The pattern is empty.";

		if (MaxFileBytes < 1 || MaxMatches < 1 || MaxMatchedFiles < 1)
			return "The limits must be at least one.";

		try
		{
			_ = FileSearchMatcher.CreateRegex(this);
		}
		catch (ArgumentException exception)
		{
			return exception.Message;
		}

		return null;
	}
}
