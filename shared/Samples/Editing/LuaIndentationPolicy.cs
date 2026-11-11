using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Indentation;

namespace Nickelony.Samples;

/// <summary>
/// Indents a line one unit deeper after a block opener and one unit shallower on a block closer, and splits a line break between an opener and a
/// closer so the closer lands on its own line.
/// </summary>
internal sealed partial class LuaIndentationPolicy : IIndentationPolicy
{
	public EnterAction GetEnterAction(in IndentationRequest request)
	{
		if (!request.UseSmartIndent)
			return EnterAction.None;

		bool opens = OpenerPattern().IsMatch(request.PreviousLineText);
		bool closes = CloserPattern().IsMatch(request.CurrentLineText);

		if (opens && closes)
			return EnterAction.IndentOutdent;

		if (opens)
			return EnterAction.Indent;

		return closes ? EnterAction.Outdent : EnterAction.None;
	}

	// A block opens at a line that ends in then, do, else or repeat, or that declares a function and ends its parameter list.
	[GeneratedRegex(@"(\b(then|do|else|repeat)|\bfunction\b.*\))\s*$", RegexOptions.CultureInvariant)]
	private static partial Regex OpenerPattern();

	[GeneratedRegex(@"^\s*(end|else|elseif|until)\b", RegexOptions.CultureInvariant)]
	private static partial Regex CloserPattern();
}
