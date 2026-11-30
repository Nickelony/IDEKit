using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.EditorConfig;

/// <summary>Matches the path of a file against the glob of an <c>.editorconfig</c> section.</summary>
/// <remarks>
/// <para>
/// The glob follows the specification: <c>*</c> matches any run
/// of characters but <c>/</c>, <c>**</c> any run, <c>?</c> one character but <c>/</c>, <c>[abc]</c> and <c>[!abc]</c>
/// a character of a set or outside it, <c>{a,b}</c> one of its alternatives, <c>{1..9}</c> an integer in the range
/// with no leading zero, and a backslash makes the next character literal. A range whose first number is not below the
/// second, such as <c>{3..1}</c>, is no range, so its braces are literal text. A glob that has a <c>/</c> outside a set is relative to the folder
/// of the <c>.editorconfig</c> file, and any other glob matches the name of a file at any depth below that folder.
/// </para>
/// <para>
/// The match is case-sensitive unless the caller asks for a case-insensitive one, which a file system that ignores case
/// needs, because a file there is the same file under any spelling. A glob with a set the specification leaves
/// undefined, such as <c>[z-a]</c> or <c>[!]</c>, matches no path.
/// </para>
/// </remarks>
internal sealed partial class EditorConfigGlob
{
	private static readonly TimeSpan s_matchTimeout = TimeSpan.FromSeconds(1.0);

	private static readonly Regex s_range = NumericRange();

	private static readonly EditorConfigGlob s_matchesNothing = new(regex: null, ranges: []);

	private readonly Regex? _regex;
	private readonly (long Min, long Max)[] _ranges;

	private EditorConfigGlob(Regex? regex, (long Min, long Max)[] ranges)
	{
		_regex = regex;
		_ranges = ranges;
	}

	/// <summary>Translates a glob into a matcher.</summary>
	/// <param name="glob">The text between the brackets of a section header.</param>
	/// <param name="ignoreCase">Whether the matcher ignores the case of letters, as on a file system that ignores it.</param>
	/// <returns>
	/// The matcher, which matches no path when the glob is malformed, such as <c>[z-a]</c> with its reversed range
	/// or <c>[!]</c> with its empty set.
	/// </returns>
	internal static EditorConfigGlob Parse(string glob, bool ignoreCase = false)
	{
		var ranges = new List<(long Min, long Max)>();
		var body = new StringBuilder();

		bool hasSeparator = HasSeparator(glob);

		string translated = hasSeparator ? glob.TrimStart('/') : glob;

		// A leading "**/" also matches no folder, so **/z.c matches z.c in the folder of the file itself.
		if (translated.StartsWith("**/", StringComparison.Ordinal))
		{
			body.Append("(?:.*/)?");
			translated = translated[3..];
		}

		Translate(translated, body, ranges);

		string pattern = "^" + (hasSeparator ? string.Empty : "(?:.*/)?") + body + "$";

		try
		{
			RegexOptions options = RegexOptions.CultureInvariant | RegexOptions.Singleline;

			if (ignoreCase)
				options |= RegexOptions.IgnoreCase;

			return new EditorConfigGlob(CreateRegex(pattern, options), [.. ranges]);
		}
		catch (ArgumentException)
		{
			// The regex engine rejects a set that the specification leaves undefined, and a user's typo in one section must not stop the file from
			// being read, so the section applies to no file.
			return s_matchesNothing;
		}
	}

	// The engine that does not backtrack matches in time that grows with the path alone, so a glob such as *a*a*a*b cannot make a read
	// slow. It refuses a pattern that would need more than a thousand states, which only a glob of about a thousand characters does,
	// and that one matches with the backtracking engine under a time limit.
	private static Regex CreateRegex(string pattern, RegexOptions options)
	{
		try
		{
			return new Regex(pattern, options | RegexOptions.NonBacktracking);
		}
		catch (NotSupportedException)
		{
			return new Regex(pattern, options, s_matchTimeout);
		}
	}

	/// <summary>Whether the glob matches with the engine that does not backtrack, which only a glob too large for it does not.</summary>
	internal bool UsesNonBacktrackingEngine => _regex is not null && (_regex.Options & RegexOptions.NonBacktracking) != 0;

	/// <summary>Determines whether a path matches the glob.</summary>
	/// <param name="relativePath">
	/// The path of the file relative to the folder of the <c>.editorconfig</c> file, with <c>/</c> separators.
	/// </param>
	/// <returns><see langword="true"/> when the glob matches the whole path.</returns>
	internal bool IsMatch(string relativePath)
	{
		if (_regex is null)
			return false;

		Match match;

		try
		{
			match = _regex.Match(relativePath);
		}
		catch (RegexMatchTimeoutException)
		{
			// Only a glob too long for the linear-time engine has a time limit, and one that exceeds it applies to no file.
			return false;
		}

		if (!match.Success)
			return false;

		// A numeric group of an alternative that did not match is skipped.
		for (int i = 0; i < _ranges.Length; i++)
		{
			Group group = match.Groups[$"n{i}"];

			if (group.Success && !IsInRange(group.Value, _ranges[i]))
				return false;
		}

		return true;
	}

	private static bool IsInRange(string text, (long Min, long Max) range)
	{
		return long.TryParse(s: text, style: NumberStyles.AllowLeadingSign, provider: CultureInfo.InvariantCulture, result: out long value)
			&& value >= range.Min
			&& value <= range.Max;
	}

	private static bool HasSeparator(string glob)
	{
		for (int i = 0; i < glob.Length; i++)
		{
			if (glob[i] == '\\')
				i++;
			else if (glob[i] == '[' && FindSetEnd(glob, i) is int end and > 0)
				i = end;
			else if (glob[i] == '/')
				return true;
		}

		return false;
	}

	private static void Translate(string glob, StringBuilder regex, List<(long Min, long Max)> ranges)
	{
		for (int i = 0; i < glob.Length; i++)
		{
			char c = glob[i];

			switch (c)
			{
				case '\\' when i + 1 < glob.Length:
					regex.Append(Regex.Escape(glob[++i].ToString()));
					break;

				case '*':
					if (i + 1 < glob.Length && glob[i + 1] == '*')
					{
						// A "**" between two separators also matches no folder at all, so d/**/z.c matches d/z.c.
						if (i > 0 && glob[i - 1] == '/' && i + 2 < glob.Length && glob[i + 2] == '/')
						{
							regex.Append("(?:.*/)?");
							i += 2;
						}
						else
						{
							regex.Append(".*");
							i++;
						}
					}
					else
					{
						regex.Append("[^/]*");
					}

					break;

				case '?':
					regex.Append("[^/]");
					break;

				case '[':
					i = TranslateSet(glob, i, regex);
					break;

				case '{':
					i = TranslateBraces(glob, start: i, regex, ranges);
					break;

				default:
					regex.Append(Regex.Escape(c.ToString()));
					break;
			}
		}
	}

	// Returns the index of the last character that the set consumed; a set that never closes, or that holds a separator, is a literal bracket.
	private static int TranslateSet(string glob, int start, StringBuilder regex)
	{
		int end = FindSetEnd(glob, start);

		if (end < 0)
		{
			regex.Append(@"\[");
			return start;
		}

		string content = glob[(start + 1)..end];
		bool isNegated = content.StartsWith('!');

		regex.Append(isNegated ? "[^" : "[");

		for (int i = isNegated ? 1 : 0; i < content.Length; i++)
		{
			char c = content[i];

			if (c == '\\' && i + 1 < content.Length)
				regex.Append('\\').Append(content[++i]);
			else if (c is '[' or ']' or '^')
				regex.Append('\\').Append(c);
			else
				regex.Append(c);
		}

		regex.Append(']');

		return end;
	}

	private static int FindSetEnd(string glob, int start)
	{
		for (int i = start + 1; i < glob.Length; i++)
		{
			if (glob[i] == '\\')
				i++;
			else if (glob[i] == '/')
				return -1;
			else if (glob[i] == ']' && i > start + 1)
				return i;
		}

		return -1;
	}

	private static int TranslateBraces(string glob, int start, StringBuilder regex, List<(long Min, long Max)> ranges)
	{
		int end = FindBraceEnd(glob, start);

		if (end < 0)
		{
			regex.Append(@"\{");
			return start;
		}

		string inner = glob[(start + 1)..end];

		if (
			s_range.Match(inner) is { Success: true } range
			&& long.TryParse(
				s: range.Groups[1].Value,
				style: NumberStyles.AllowLeadingSign,
				provider: CultureInfo.InvariantCulture,
				result: out long first
			)
			&& long.TryParse(
				s: range.Groups[2].Value,
				style: NumberStyles.AllowLeadingSign,
				provider: CultureInfo.InvariantCulture,
				result: out long second
			)
			&& first < second
		)
		{
			ranges.Add((first, second));

			// A number with a leading zero is no integer of the range, so 060 is not in {3..120}.
			regex.Append("(?<n").Append(ranges.Count - 1).Append(">[+-]?(?:0|[1-9][0-9]*))");

			return end;
		}

		List<string> alternatives = SplitAlternatives(inner);

		if (alternatives.Count == 1)
		{
			// A brace pair with no comma matches itself, braces included.
			regex.Append(@"\{");
			Translate(inner, regex, ranges);
			regex.Append(@"\}");

			return end;
		}

		regex.Append("(?:");

		for (int i = 0; i < alternatives.Count; i++)
		{
			if (i > 0)
				regex.Append('|');

			Translate(alternatives[i], regex, ranges);
		}

		regex.Append(')');

		return end;
	}

	private static int FindBraceEnd(string glob, int start)
	{
		int depth = 0;

		for (int i = start; i < glob.Length; i++)
		{
			if (glob[i] == '\\')
				i++;
			else if (glob[i] == '{')
				depth++;
			else if (glob[i] == '}' && --depth == 0)
				return i;
		}

		return -1;
	}

	private static List<string> SplitAlternatives(string inner)
	{
		List<string> parts = [];

		int depth = 0;
		int partStart = 0;

		for (int i = 0; i < inner.Length; i++)
		{
			if (inner[i] == '\\')
			{
				i++;
			}
			else if (inner[i] == '{')
			{
				depth++;
			}
			else if (inner[i] == '}')
			{
				depth--;
			}
			else if (inner[i] == ',' && depth == 0)
			{
				parts.Add(inner[partStart..i]);
				partStart = i + 1;
			}
		}

		parts.Add(inner[partStart..]);

		return parts;
	}

	[GeneratedRegex(@"^([+-]?\d+)\.\.([+-]?\d+)$", RegexOptions.CultureInvariant)]
	private static partial Regex NumericRange();
}
