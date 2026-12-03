using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>Indents a line by the on-enter rules and the indentation rules of a language configuration.</summary>
/// <remarks>
/// The first on-enter rule that applies decides. Otherwise, the policy reads the indentation rules:
/// a line above that opens a block and a new line that closes one together split the break between them, so the closer
/// lands on its own line. A pattern that runs past its match timeout does not match.
/// </remarks>
internal sealed class LanguageIndentationPolicy(LanguageIndentationRules? rules, IReadOnlyList<LanguageOnEnterRule> onEnterRules) : IIndentationPolicy
{
	public EnterAction GetEnterAction(in IndentationRequest request)
	{
		if (!request.UseSmartIndent)
			return EnterAction.None;

		foreach (LanguageOnEnterRule rule in onEnterRules)
		{
			if (Applies(rule, request))
				return rule.Action;
		}

		if (rules is null)
			return EnterAction.None;

		if (IsMatch(rules.UnindentedLinePattern, request.CurrentLineText))
			return EnterAction.LeaveUnchanged;

		bool opens = IsMatch(rules.IncreaseIndentPattern, request.PreviousLineText) || IsMatch(rules.IndentNextLinePattern, request.PreviousLineText);
		bool closes = IsMatch(rules.DecreaseIndentPattern, request.CurrentLineText);

		if (opens && closes)
			return EnterAction.IndentOutdent;

		if (opens)
			return EnterAction.Indent;

		return closes ? EnterAction.Outdent : EnterAction.None;
	}

	private static bool Applies(LanguageOnEnterRule rule, in IndentationRequest request)
	{
		if (!IsMatch(rule.BeforeText, request.PreviousLineText))
			return false;

		if (rule.AfterText is not null && !IsMatch(rule.AfterText, request.CurrentLineText))
			return false;

		return rule.PreviousLineText is null || (TryGetLineAbove(request, out string? lineAbove) && IsMatch(rule.PreviousLineText, lineAbove));
	}

	// The line above the previous line is the second line before the new one, which only a snapshot can give.
	private static bool TryGetLineAbove(in IndentationRequest request, out string? text)
	{
		text = null;

		if (request.Snapshot is not { } snapshot || request.PreviousLineOffset < 0 || request.PreviousLineOffset > snapshot.TextLength)
			return false;

		ITextLine previous = snapshot.GetLineByOffset(request.PreviousLineOffset);

		if (previous.LineNumber <= 1)
			return false;

		ITextLine above = snapshot.GetLineByNumber(previous.LineNumber - 1);
		text = snapshot.GetText(above.Offset, above.Length);

		return true;
	}

	private static bool IsMatch(Regex? pattern, string? text)
	{
		if (pattern is null || text is null)
			return false;

		try
		{
			return pattern.IsMatch(text);
		}
		catch (RegexMatchTimeoutException)
		{
			return false;
		}
	}
}
