using System.Globalization;
using System.Text;
using Lua;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Replaces <c>string.find</c>, <c>string.match</c>, <c>string.gmatch</c> and <c>string.gsub</c> with versions
/// that a token can cancel.
/// </summary>
/// <remarks>
/// <para>
/// The functions of the interpreter backtrack without a check of the token, so a pattern
/// such as <c>.-.-.-b</c> on a few thousand characters runs for far longer than the time bound of a script.
/// The replacements call <see cref="LuaPatternMatcher"/>, which checks the token as it matches, and otherwise follow
/// the functions of Lua 5.2: the arguments, the results and the errors.
/// </para>
/// <para>
/// A replacement string of <c>string.gsub</c> repeats once for each match, so the result is bounded like the string
/// of the other replaced functions and raises a Lua error above the bound.
/// </para>
/// </remarks>
internal static class LuaPatternInstaller
{
	/// <summary>Replaces the four functions of a state whose string library is open.</summary>
	/// <param name="state">The state to change.</param>
	/// <param name="maxCharacters">The most characters a result of <c>string.gsub</c> may hold.</param>
	internal static void Install(LuaState state, int maxCharacters)
	{
		LuaTable strings = state.Environment[new LuaValue("string")].Read<LuaTable>();

		strings[new LuaValue("find")] = new LuaValue(
			new LuaFunction("find", (context, token) => ValueTask.FromResult(Find(context, isFind: true, token)))
		);

		strings[new LuaValue("match")] = new LuaValue(
			new LuaFunction("match", (context, token) => ValueTask.FromResult(Find(context, isFind: false, token)))
		);

		strings[new LuaValue("gmatch")] = new LuaValue(new LuaFunction("gmatch", (context, _) => ValueTask.FromResult(GMatch(context))));
		strings[new LuaValue("gsub")] = new LuaValue(new LuaFunction("gsub", (context, token) => GSubAsync(context, maxCharacters, token)));
	}

	private static int Find(LuaFunctionExecutionContext context, bool isFind, CancellationToken cancellationToken)
	{
		LuaState state = context.State;

		string source = CheckString(context, 0, "find");
		string pattern = CheckString(context, 1, "find");

		long init = RelativePosition(OptionalInteger(context, index: 2, function: "find", defaultValue: 1), source.Length) - 1;

		// A start beyond the end of the string finds nothing.
		if (init > source.Length)
			return context.Return(LuaValue.Nil);

		if (isFind && ((context.ArgumentCount >= 4 && context.GetArgument(3).ToBoolean()) || LuaPatternMatcher.IsPlainText(pattern)))
		{
			int found = source.IndexOf(pattern, (int)init, StringComparison.Ordinal);
			return found < 0 ? context.Return(LuaValue.Nil) : context.Return(new LuaValue(found + 1.0), new LuaValue(found + (double)pattern.Length));
		}

		var matcher = new LuaPatternMatcher(state, source, pattern);

		bool isAnchored = pattern.Length > 0 && pattern[0] == '^';
		int start = (int)init;

		do
		{
			int end = matcher.MatchAt(start, isAnchored ? 1 : 0, cancellationToken);

			if (end >= 0)
			{
				if (!isFind)
					return context.Return(matcher.GetCaptures(start, end, includeWholeMatch: true));

				LuaValue[] captures = matcher.GetCaptures(start, end, includeWholeMatch: false);
				var results = new LuaValue[captures.Length + 2];

				results[0] = new LuaValue(start + 1.0);
				results[1] = new LuaValue((double)end);

				captures.CopyTo(results, 2);

				return context.Return(results);
			}
		} while (start++ < source.Length && !isAnchored);

		return context.Return(LuaValue.Nil);
	}

	private static int GMatch(LuaFunctionExecutionContext context)
	{
		string source = CheckString(context, 0, "gmatch");
		string pattern = CheckString(context, 1, "gmatch");

		var matcher = new LuaPatternMatcher(context.State, source, pattern);

		// The interpreter anchors a pattern that starts with a caret at the position where each call resumes, and looks no further.
		bool isAnchored = pattern.Length > 0 && pattern[0] == '^';

		int patternStart = isAnchored ? 1 : 0;
		int position = 0;

		var iterator = new LuaFunction(
			"gmatch",

			(inner, token) =>
			{
				for (int start = position; start <= source.Length; start++)
				{
					int end = matcher.MatchAt(start, patternStart, token);

					if (end < 0)
					{
						if (isAnchored)
							break;

						continue;
					}

					// An empty match moves on by one character, or the iterator would return the same match for good.
					position = end == start ? end + 1 : end;

					return ValueTask.FromResult(inner.Return(matcher.GetCaptures(start, end, includeWholeMatch: true)));
				}

				position = source.Length + 1;

				return ValueTask.FromResult(inner.Return());
			}
		);

		return context.Return(new LuaValue(iterator));
	}

	private static async ValueTask<int> GSubAsync(LuaFunctionExecutionContext context, int maxCharacters, CancellationToken cancellationToken)
	{
		LuaState state = context.State;

		string source = CheckString(context, 0, "gsub");
		string pattern = CheckString(context, 1, "gsub");

		LuaValue replacement = context.GetArgument(2);

		if (replacement.Type is not (LuaValueType.Number or LuaValueType.String or LuaValueType.Function or LuaValueType.Table))
			throw ArgumentError(state, function: "gsub", argument: 3, message: $"string/function/table expected, got {TypeName(replacement.Type)}");

		long maxReplacements = OptionalInteger(context, index: 3, function: "gsub", defaultValue: source.Length + 1L);
		bool isAnchored = pattern.Length > 0 && pattern[0] == '^';

		var matcher = new LuaPatternMatcher(state, source, pattern);
		var result = new StringBuilder();

		int position = 0;
		long count = 0;

		while (count < maxReplacements)
		{
			int end = matcher.MatchAt(position, isAnchored ? 1 : 0, cancellationToken);

			if (end >= 0)
			{
				count++;

				await AddReplacementAsync(state, matcher, result, replacement, start: position, end, cancellationToken).ConfigureAwait(false);

				if (result.Length > maxCharacters)
					throw TooLong(state, maxCharacters);
			}

			if (end >= 0 && end > position)
				position = end;
			else if (position < source.Length)
				result.Append(source[position++]);
			else
				break;

			if (isAnchored)
				break;
		}

		result.Append(source, position, source.Length - position);

		if (result.Length > maxCharacters)
			throw TooLong(state, maxCharacters);

		return context.Return(new LuaValue(result.ToString()), new LuaValue((double)count));
	}

	private static async ValueTask AddReplacementAsync(
		LuaState state,
		LuaPatternMatcher matcher,
		StringBuilder result,
		LuaValue replacement,
		int start,
		int end,
		CancellationToken cancellationToken
	)
	{
		LuaValue value;

		switch (replacement.Type)
		{
			case LuaValueType.Number:
			case LuaValueType.String:
				AddTemplate(state, matcher, result, template: replacement.ToString(), start, end);
				return;

			case LuaValueType.Function:
				LuaValue[] answers = await state
					.CallAsync(replacement, matcher.GetCaptures(start, end, includeWholeMatch: true), cancellationToken)
					.ConfigureAwait(false);

				value = answers.Length > 0 ? answers[0] : LuaValue.Nil;
				break;

			default:
				value = await state.GetTableAsync(replacement, matcher.GetCapture(0, start, end), cancellationToken).ConfigureAwait(false);
				break;
		}

		// A nil or false answer keeps the text that matched.
		if (!value.ToBoolean())
		{
			result.Append(matcher.GetMatchText(start, end));
			return;
		}

		if (value.Type is not (LuaValueType.String or LuaValueType.Number))
			throw new LuaRuntimeException(state, new LuaValue($"invalid replacement value (a {TypeName(value.Type)})"), 1);

		result.Append(value.ToString());
	}

	// In a replacement string, %0 is the whole match, %1 to %9 are captures and %% is a percent sign.
	private static void AddTemplate(LuaState state, LuaPatternMatcher matcher, StringBuilder result, string template, int start, int end)
	{
		for (int index = 0; index < template.Length; index++)
		{
			if (template[index] != '%')
			{
				result.Append(template[index]);
				continue;
			}

			index++;

			char escaped = index < template.Length ? template[index] : '\0';

			if (!char.IsAsciiDigit(escaped))
			{
				if (escaped != '%')
					throw new LuaRuntimeException(state, new LuaValue("invalid use of '%' in replacement string"), 1);

				result.Append('%');
			}
			else if (escaped == '0')
			{
				result.Append(matcher.GetMatchText(start, end));
			}
			else
			{
				result.Append(matcher.GetCapture(escaped - '1', start, end).ToString());
			}
		}
	}

	private static string CheckString(LuaFunctionExecutionContext context, int index, string function)
	{
		LuaValue value = context.GetArgument(index);

		return value.Type switch
		{
			LuaValueType.String => value.Read<string>(),
			LuaValueType.Number => value.ToString(),
			_ => throw ArgumentError(state: context.State, function, argument: index + 1, message: $"string expected, got {TypeName(value.Type)}"),
		};
	}

	private static long OptionalInteger(LuaFunctionExecutionContext context, int index, string function, long defaultValue)
	{
		if (!context.HasArgument(index) || context.GetArgument(index).Type == LuaValueType.Nil)
			return defaultValue;

		LuaValue value = context.GetArgument(index);
		double number;

		if (value.Type == LuaValueType.Number)
		{
			number = value.Read<double>();
		}
		else if (
			value.Type != LuaValueType.String
			|| !double.TryParse(s: value.Read<string>(), style: NumberStyles.Float, provider: CultureInfo.InvariantCulture, result: out number)
		)
		{
			throw ArgumentError(state: context.State, function, argument: index + 1, message: $"number expected, got {TypeName(value.Type)}");
		}

		LuaRuntimeException.ThrowBadArgumentIfNumberIsNotInteger(context.State, index + 1, number);

		return (long)Math.Clamp(number, long.MinValue, long.MaxValue);
	}

	private static LuaRuntimeException ArgumentError(LuaState state, string function, int argument, string message) =>
		new(state, new LuaValue($"bad argument #{argument} to '{function}' ({message})"), 1);

	private static LuaRuntimeException TooLong(LuaState state, int maxCharacters) =>
		new(state, new LuaValue($"The string that string.gsub would build is longer than {maxCharacters} characters."), 1);

	private static string TypeName(LuaValueType type) => type == LuaValueType.Nil ? "nil" : type.ToString().ToLowerInvariant();

	// A start of 0 or beyond the front of the string means the first character, and a negative start counts from the end.
	private static long RelativePosition(long position, int length)
	{
		if (position > 0)
			return position;

		if (position == 0 || position < -(long)length)
			return 1;

		return length + position + 1;
	}
}
