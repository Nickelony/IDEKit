using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>What a search over a folder looks for, and which files it reads.</summary>
/// <param name="Text">The text to find, or a regular expression when <see cref="UseRegex"/> is set.</param>
/// <remarks>
/// In a regular expression, <c>^</c> and <c>$</c> anchor at each line of LF and CRLF text, and <c>$</c> never holds
/// between the carriage return and the line feed of one line break. A match can span lines, and <c>.</c> and a class
/// such as <c>\s</c> can match a carriage return. A match of no characters is not a result. Whole-word matching puts
/// <c>\b</c> at both ends of the pattern, so a pattern that starts or ends with a character other than a letter,
/// a digit or an underscore matches no word boundary there.
/// </remarks>
public sealed record FileSearchQuery(string Text)
{
	private readonly IReadOnlyList<string> _includeGlobs = [];
	private readonly IReadOnlyList<string> _excludeGlobs = [".git"];

	/// <summary>Whether a match distinguishes upper and lower case; defaults to <see langword="false"/>.</summary>
	public bool MatchCase { get; init; }

	/// <summary>Whether a match must start and end on a word boundary.</summary>
	public bool MatchWholeWord { get; init; }

	/// <summary>Whether <see cref="Text"/> is a regular expression and not literal text.</summary>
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
	/// The globs of the files and folders that stay out of the search; defaults to the <c>.git</c> folder.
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
	/// defaults to <see langword="true"/>.
	/// </summary>
	public bool HonorGitIgnore { get; init; } = true;

	/// <summary>
	/// The comparison that decides whether casing matters in a glob and a path; defaults to the rule
	/// of the current platform.
	/// </summary>
	public LocalPathComparisonPolicy PathComparison { get; init; } = LocalPathComparisonPolicy.ForCurrentPlatform;

	/// <summary>The size in bytes above which a file on disk is skipped; defaults to <c>2 MiB</c>.</summary>
	/// <remarks>
	/// The unsaved text of an open document is searched whatever its size.
	/// </remarks>
	public long MaxFileBytes { get; init; } = 2L * 1024 * 1024;

	/// <summary>
	/// The most matches a search reports before it stops and reports itself truncated; defaults to <c>20,000</c>.
	/// </summary>
	public int MaxMatches { get; init; } = 20_000;

	/// <summary>
	/// The most files with a match that a search reports before it stops and reports itself truncated;
	/// defaults to <c>5,000</c>.
	/// </summary>
	public int MaxMatchedFiles { get; init; } = 5_000;

	/// <summary>Describes what makes the query unusable.</summary>
	/// <returns>The reason, or <see langword="null"/> when the query can run.</returns>
	/// <remarks>
	/// A host shows the reason while the user types a regular expression. The reasons are:
	/// <list type="bullet">
	/// <item><description>The search text is empty.</description></item>
	/// <item>
	/// <description>A regular expression does not parse, and the reason is the message of the parser.</description>
	/// </item>
	/// <item><description>A limit, such as <see cref="MaxMatches"/>, is below one.</description></item>
	/// </list>
	/// </remarks>
	public string? Validate()
	{
		if (string.IsNullOrEmpty(Text))
			return "The search text is empty.";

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
