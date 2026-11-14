using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>A snippet transform, <c>/regex/format/options</c>, that rewrites the value of a variable.</summary>
/// <remarks>
/// The format reads the groups of the match: <c>$n</c> and <c>${n}</c> insert a group,
/// <c>${n:/upcase}</c> changes
/// its case (<c>upcase</c>, <c>downcase</c>, <c>capitalize</c>, <c>pascalcase</c>, <c>camelcase</c>), and <c>${n:+text}</c>, <c>${n:-text}</c>,
/// <c>${n:text}</c> and <c>${n:?text:other}</c> insert text depending on whether the group matched. The options are <c>g</c>
/// (replace every match), <c>i</c>, <c>m</c> and <c>s</c>; any other option is ignored. A transform whose regular expression does not compile,
/// or whose match runs past the time bound, is not applied.
/// </remarks>
internal sealed class SnippetTransform
{
	private static readonly TimeSpan s_matchTimeout = TimeSpan.FromMilliseconds(250);

	private readonly Regex _regex;
	private readonly List<Action<StringBuilder, Match>> _format;
	private readonly bool _isGlobal;

	private SnippetTransform(Regex regex, List<Action<StringBuilder, Match>> format, bool isGlobal)
	{
		_regex = regex;
		_format = format;
		_isGlobal = isGlobal;
	}

	/// <summary>Reads the transform that spans a range of the snippet, starting after the <c>/</c> that follows the variable name.</summary>
	/// <param name="snippet">The full snippet text.</param>
	/// <param name="startIndex">The index of the first regular-expression character.</param>
	/// <param name="endIndex">The exclusive end of the construct, which is its close brace.</param>
	/// <param name="transform">Receives the transform when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the range holds a regular expression, a format and options that compile.</returns>
	internal static bool TryParse(string snippet, int startIndex, int endIndex, [NotNullWhen(true)] out SnippetTransform? transform)
	{
		transform = null;

		int regexEnd = FindRegexEnd(snippet, startIndex, endIndex);

		if (regexEnd < 0)
			return false;

		int formatEnd = FindFormatEnd(snippet, regexEnd + 1, endIndex);

		if (formatEnd < 0)
			return false;

		string pattern = snippet[startIndex..regexEnd].Replace("\\/", "/", StringComparison.Ordinal);
		string options = snippet[(formatEnd + 1)..endIndex];

		RegexOptions regexOptions = RegexOptions.CultureInvariant;

		foreach (char option in options)
		{
			regexOptions |= option switch
			{
				'i' => RegexOptions.IgnoreCase,
				'm' => RegexOptions.Multiline,
				's' => RegexOptions.Singleline,
				_ => RegexOptions.None,
			};
		}

		Regex regex;

		try
		{
			regex = new Regex(pattern, regexOptions, s_matchTimeout);
		}
		catch (ArgumentException)
		{
			return false;
		}

		transform = new SnippetTransform(regex, ParseFormat(snippet, regexEnd + 1, formatEnd), options.Contains('g', StringComparison.Ordinal));

		return true;
	}

	/// <summary>Rewrites a value.</summary>
	/// <param name="input">The value to rewrite.</param>
	/// <param name="result">Receives the rewritten value when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="false"/> when the match ran past the time bound, so the value is not rewritten.</returns>
	internal bool TryApply(string input, out string result)
	{
		try
		{
			result = _isGlobal ? _regex.Replace(input, Evaluate) : _regex.Replace(input, Evaluate, count: 1);
			return true;
		}
		catch (RegexMatchTimeoutException)
		{
			result = input;
			return false;
		}
	}

	private string Evaluate(Match match)
	{
		var builder = new StringBuilder();

		foreach (Action<StringBuilder, Match> append in _format)
			append(builder, match);

		return builder.ToString();
	}

	// The first slash that no backslash escapes. A brace in the regular expression is part of the expression, as in \d{2}.
	private static int FindRegexEnd(string snippet, int startIndex, int endIndex)
	{
		for (int index = startIndex; index < endIndex; index++)
		{
			if (snippet[index] == '\\')
				index++;
			else if (snippet[index] == '/')
				return index;
		}

		return -1;
	}

	// The slash that ends the format, skipping escaped characters and the braces of a nested ${...} such as ${1:/upcase}.
	private static int FindFormatEnd(string snippet, int startIndex, int endIndex)
	{
		int depth = 0;

		for (int index = startIndex; index < endIndex; index++)
		{
			char character = snippet[index];

			if (character == '\\')
				index++;
			else if (character == '$' && index + 1 < endIndex && snippet[index + 1] == '{')
				depth++;
			else if (character == '}' && depth > 0)
				depth--;
			else if (character == '/' && depth == 0)
				return index;
		}

		return -1;
	}

	private static List<Action<StringBuilder, Match>> ParseFormat(string snippet, int startIndex, int endIndex)
	{
		var parts = new List<Action<StringBuilder, Match>>();
		var text = new StringBuilder();

		int index = startIndex;

		void FlushText()
		{
			if (text.Length > 0)
			{
				parts.Add(ForText(text.ToString()));
				text.Clear();
			}
		}

		while (index < endIndex)
		{
			char character = snippet[index];

			if (character == '\\' && index + 1 < endIndex && snippet[index + 1] is '$' or '\\' or '/' or '}')
			{
				text.Append(snippet[index + 1]);
				index += 2;

				continue;
			}

			if (character == '$' && TryParseGroupReference(snippet, index, endIndex, out Action<StringBuilder, Match>? part, out int next))
			{
				FlushText();
				parts.Add(part);
				index = next;

				continue;
			}

			text.Append(character);
			index++;
		}

		FlushText();

		return parts;
	}

	// Reads $n, ${n} or ${n:...} at the index; anything else after the dollar sign is plain text.
	private static bool TryParseGroupReference(string snippet, int index, int endIndex, [NotNullWhen(true)] out Action<StringBuilder, Match>? part, out int next)
	{
		part = null;
		next = index;

		int digitsStart = index + 1;
		bool braced = digitsStart < endIndex && snippet[digitsStart] == '{';

		if (braced)
			digitsStart++;

		int digitsEnd = SnippetSyntaxProbe.ScanDigits(snippet, digitsStart, endIndex);

		if (!SnippetSyntaxProbe.TryReadIndex(snippet, startIndex: digitsStart, endIndex, digitEndIndex: out _, value: out int group))
			return false;

		if (!braced)
		{
			part = ForGroup(group);
			next = digitsEnd;

			return true;
		}

		if (digitsEnd < endIndex && snippet[digitsEnd] == '}')
		{
			part = ForGroup(group);
			next = digitsEnd + 1;

			return true;
		}

		if (digitsEnd >= endIndex || snippet[digitsEnd] != ':')
			return false;

		int close = FindBraceClose(snippet, digitsEnd + 1, endIndex);

		if (close < 0)
			return false;

		string body = snippet[(digitsEnd + 1)..close];

		part = ParseConditional(group, body);
		next = close + 1;

		return true;
	}

	private static int FindBraceClose(string snippet, int startIndex, int endIndex)
	{
		for (int index = startIndex; index < endIndex; index++)
		{
			if (snippet[index] == '\\')
				index++;
			else if (snippet[index] == '}')
				return index;
		}

		return -1;
	}

	private static Action<StringBuilder, Match> ParseConditional(int group, string body)
	{
		if (body.StartsWith('/'))
			return ForCase(group, body[1..]);

		if (body.StartsWith('+'))
			return ForConditional(group, ifMatched: Unescape(body[1..]), ifNotMatched: string.Empty);

		if (body.StartsWith('-'))
			return ForConditional(group, ifMatched: null, ifNotMatched: Unescape(body[1..]));

		if (body.StartsWith('?'))
		{
			int split = FindColon(body, 1);

			return split < 0
				? ForConditional(group, ifMatched: Unescape(body[1..]), ifNotMatched: string.Empty)
				: ForConditional(group, ifMatched: Unescape(body[1..split]), ifNotMatched: Unescape(body[(split + 1)..]));
		}

		return ForConditional(group, ifMatched: null, ifNotMatched: Unescape(body));
	}

	private static int FindColon(string text, int startIndex)
	{
		for (int index = startIndex; index < text.Length; index++)
		{
			if (text[index] == '\\')
				index++;
			else if (text[index] == ':')
				return index;
		}

		return -1;
	}

	private static string Unescape(string text)
	{
		var builder = new StringBuilder(text.Length);

		for (int index = 0; index < text.Length; index++)
		{
			if (text[index] == '\\' && index + 1 < text.Length && text[index + 1] is '$' or '\\' or '/' or '}' or ':')
				index++;

			builder.Append(text[index]);
		}

		return builder.ToString();
	}

	private static Action<StringBuilder, Match> ForText(string text) => (builder, _) => builder.Append(text);

	private static Action<StringBuilder, Match> ForGroup(int group) => (builder, match) => builder.Append(GroupValue(match, group));

	private static Action<StringBuilder, Match> ForCase(int group, string modifier) =>
		(builder, match) => builder.Append(ChangeCase(GroupValue(match, group), modifier));

	// ${n:+text} and ${n:?text:other} insert the text when the group matched; ${n:-text} and ${n:text} insert it when it did not and keep the
	// group otherwise.
	private static Action<StringBuilder, Match> ForConditional(int group, string? ifMatched, string? ifNotMatched)
	{
		return (builder, match) =>
		{
			string value = GroupValue(match, group);
			builder.Append(value.Length > 0 ? ifMatched ?? value : ifNotMatched);
		};
	}

	private static string GroupValue(Match match, int group) =>
		group < match.Groups.Count && match.Groups[group].Success ? match.Groups[group].Value : string.Empty;

	private static string ChangeCase(string value, string modifier)
	{
		switch (modifier)
		{
			case "upcase":
				return value.ToUpperInvariant();

			case "downcase":
				return value.ToLowerInvariant();

			case "capitalize":
				return value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];

			case "pascalcase":
				return JoinWords(value, capitalizeFirst: true);

			case "camelcase":
				return JoinWords(value, capitalizeFirst: false);

			default:
				return value;
		}
	}

	// Splits the value at every character that is not a letter or a digit and joins the words with the first letter of each in upper case.
	private static string JoinWords(string value, bool capitalizeFirst)
	{
		var builder = new StringBuilder(value.Length);

		bool startsWord = true;
		bool isFirstWord = true;

		foreach (char character in value)
		{
			if (!char.IsLetterOrDigit(character))
			{
				startsWord = true;
				continue;
			}

			if (startsWord)
			{
				bool lower = isFirstWord && !capitalizeFirst;

				builder.Append(lower ? char.ToLower(character, CultureInfo.InvariantCulture) : char.ToUpper(character, CultureInfo.InvariantCulture));
				isFirstWord = false;

				startsWord = false;
			}
			else
			{
				builder.Append(character);
			}
		}

		return builder.ToString();
	}
}
