using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.Editor.Highlighting;

/// <summary>
/// Represents a delimiter-based highlighting span, such as a block comment or a long string, highlighted from a begin
/// match to an end match.
/// </summary>
/// <remarks>
/// The span covers the begin match through the end match and stays highlighted across lines until the end matches,
/// so it expresses multiline constructs a per-line rule cannot. While the span is open, the engine evaluates
/// only its own <see cref="Rules"/>: the definition's per-line rules are suspended, and a second begin match is plain
/// text because spans do not nest. The <see cref="Begin"/> and <see cref="End"/> patterns are evaluated during rendering
/// like the patterns of a rule, so the advice on match timeouts of <see cref="RegexHighlightingRule"/> applies to them.
/// </remarks>
public sealed class RegexHighlightingSpan
{
	/// <exception cref="ArgumentNullException">
	/// <paramref name="begin"/> or <paramref name="spanStyle"/> is <see langword="null"/>.
	/// </exception>
	public RegexHighlightingSpan(Regex begin, Regex? end, RegexHighlightingStyle spanStyle)
	{
		ArgumentNullException.ThrowIfNull(begin);
		ArgumentNullException.ThrowIfNull(spanStyle);

		Begin = begin;
		End = end;
		SpanStyle = spanStyle;
	}

	/// <summary>The pattern whose match opens the span.</summary>
	public Regex Begin { get; }

	/// <summary>
	/// The regular expression that closes the span, or <see langword="null"/> for a span that stays open
	/// to the document end.
	/// </summary>
	public Regex? End { get; }

	/// <summary>The style applied to the whole span.</summary>
	public RegexHighlightingStyle SpanStyle { get; }

	/// <summary>The style applied to the begin match instead of the span style, when supplied.</summary>
	public RegexHighlightingStyle? BeginStyle { get; init; }

	/// <summary>The style applied to the end match instead of the span style, when supplied.</summary>
	/// <remarks>
	/// Ignored by a span that stays open to the document end, because such a span has no end match.
	/// </remarks>
	public RegexHighlightingStyle? EndStyle { get; init; }

	/// <summary>
	/// The rules that apply inside the span, or <see langword="null"/> when the span carries no nested rules
	/// and its content stays plain.
	/// </summary>
	/// <remarks>
	/// Each rule's pattern is validated like a main-set rule; see <see cref="RegexHighlightingRuleSet.Create"/>.
	/// Without nested rules, the span content is styled only by <see cref="SpanStyle"/>.
	/// </remarks>
	public IReadOnlyList<RegexHighlightingRule>? Rules { get; init; }
}
