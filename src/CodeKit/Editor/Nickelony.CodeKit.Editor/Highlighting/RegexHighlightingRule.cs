using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.Editor.Highlighting;

/// <summary>
/// Represents a highlighting rule that applies a <see cref="RegexHighlightingStyle"/> to text matched
/// by a regular expression.
/// </summary>
/// <remarks>
/// The rule is evaluated per line while the editor renders, on the UI thread. A <see cref="Regex"/> without a match
/// timeout can hang the editor on a line that backtracks without end, and a bounded match timeout trades that hang for
/// an unhandled <see cref="RegexMatchTimeoutException"/>: it surfaces in the colorizer of the editor engine, and no
/// layer above the engine catches it. Choose a pattern that cannot backtrack badly, and bound it only when the host
/// accepts that exception. The pattern must not match empty text or use <see cref="RegexOptions.RightToLeft"/>; see
/// <see cref="RegexHighlightingRuleSet"/>.
/// </remarks>
public sealed class RegexHighlightingRule
{
	/// <exception cref="ArgumentNullException">
	/// <paramref name="pattern"/> or <paramref name="style"/> is <see langword="null"/>.
	/// </exception>
	public RegexHighlightingRule(Regex pattern, RegexHighlightingStyle style)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(style);

		Pattern = pattern;
		Style = style;
	}

	/// <summary>The pattern whose matches take <see cref="Style"/>.</summary>
	public Regex Pattern { get; }

	/// <summary>The style of each match of <see cref="Pattern"/>.</summary>
	public RegexHighlightingStyle Style { get; }
}
