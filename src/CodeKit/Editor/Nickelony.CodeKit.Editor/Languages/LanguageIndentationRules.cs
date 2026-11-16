using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Holds the patterns that decide the indentation of a line, as the <c>indentationRules</c> member of a language
/// configuration does.
/// </summary>
/// <remarks>
/// A pattern that is <see langword="null"/> never matches.
/// <see cref="IncreaseIndentPattern"/> and <see cref="IndentNextLinePattern"/> read the line
/// above the new one, and <see cref="DecreaseIndentPattern"/> and <see cref="UnindentedLinePattern"/> read the new
/// line itself.
/// </remarks>
public sealed record LanguageIndentationRules
{
	/// <summary>The pattern of a line that makes the line below it one level deeper.</summary>
	public Regex? IncreaseIndentPattern { get; init; }

	/// <summary>The pattern of a line that is one level shallower than the line above it.</summary>
	public Regex? DecreaseIndentPattern { get; init; }

	/// <summary>
	/// The pattern of a line whose next line alone is one level deeper, such as a condition with no braces.
	/// </summary>
	/// <remarks>
	/// The line after that next line is not brought back, because the policy sees only the line above the new one.
	/// </remarks>
	public Regex? IndentNextLinePattern { get; init; }

	/// <summary>
	/// The pattern of a line whose indentation stays as it is, such as a line inside a multi-line string.
	/// </summary>
	public Regex? UnindentedLinePattern { get; init; }
}
