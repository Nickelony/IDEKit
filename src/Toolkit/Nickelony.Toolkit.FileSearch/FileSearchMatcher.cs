using System.Text;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>Builds the regular expression of a query, so the search and the replacement find the same text.</summary>
/// <remarks>
/// The pattern and the options follow <c>FindReplaceOperations.BuildPattern</c>
/// and <c>BuildRegexOptions</c> of <c>Nickelony.CodeKit.Editor</c>, so one query finds the same text in the find
/// bar of an editor and in a search of a folder; this package references no editor package and keeps its own copy
/// of that rule.
/// </remarks>
internal static class FileSearchMatcher
{
	// A pattern that backtracks without end must not hold a search, so a match attempt that takes this long skips its file.
	internal static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

	// The end of a line: before a CRLF, before a lone LF, or at the end of the text, but not between the CR and the LF of one line break.
	private const string LineEndAssertion = @"(?:(?=\r\n)|(?<!\r)(?=\n)|\z)";

	// A line break of the text: a CRLF as one unit, or a lone LF.
	private const string LineBreak = @"(?:\r\n|\n)";

	// Holds everywhere but between the CR and the LF of one line break, so a match starts and ends outside it.
	private const string LineBreakGuard = @"(?!(?<=\r)\n)";

	/// <exception cref="ArgumentException">The pattern is empty or is not a valid regular expression.</exception>
	internal static Regex CreateRegex(FileSearchQuery query)
	{
		if (string.IsNullOrEmpty(query.Pattern))
			throw new ArgumentException("The pattern is empty.", nameof(query));

		string pattern = RewriteLineBreaks(query.UseRegex ? query.Pattern : Regex.Escape(query.Pattern));

		if (query.UseRegex || query.Pattern.AsSpan().ContainsAny('\r', '\n'))
			pattern = LineBreakGuard + "(?:" + pattern + ")" + LineBreakGuard;

		if (query.MatchWholeWord)
			pattern = query.UseRegex ? @"\b(?:" + pattern + @")\b" : @"\b" + pattern + @"\b";

		RegexOptions options =
			RegexOptions.Multiline | (query.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		return new Regex(pattern, options, MatchTimeout);
	}

	// .NET anchors a multiline $ only before a line feed, so it never holds at the end of a CRLF line, and a \n matches the LF of a CRLF alone.
	// The rewrite makes $ hold before a CRLF and \n match the whole CRLF. An escaped $, one inside a character class and one inside a group
	// comment are text, and stay as they are, and so does a \r\n pair, which already names the whole line break.
	private static string RewriteLineBreaks(string pattern)
	{
		if (pattern.AsSpan().IndexOfAny('$', '\\', '\n') < 0)
			return pattern;

		var builder = new StringBuilder(pattern.Length + 32);
		int classDepth = 0;

		for (int index = 0; index < pattern.Length; index++)
		{
			char character = pattern[index];

			if (character == '\\' && index + 1 < pattern.Length)
			{
				index = AppendEscape(builder, pattern, index, isInClass: classDepth > 0);
			}
			else if (classDepth > 0)
			{
				// A class ends at the first unescaped ], and a [ that follows a - opens a subtracted class inside it.
				if (character == '[' && pattern[index - 1] == '-')
					classDepth++;
				else if (character == ']')
					classDepth--;

				builder.Append(character);
			}
			else
			{
				index = AppendOutsideClass(builder, pattern, index, ref classDepth);
			}
		}

		return builder.ToString();
	}

	// Appends the escape at the index, and answers the index of its last character. A \n outside a class is a whole line break, and a \r\n pair
	// names the whole line break already.
	private static int AppendEscape(StringBuilder builder, string pattern, int index, bool isInClass)
	{
		char escaped = pattern[index + 1];

		if (!isInClass && escaped == 'n')
		{
			builder.Append(LineBreak);
			return index + 1;
		}

		if (!isInClass && escaped == 'r' && index + 3 < pattern.Length && pattern[index + 2] == '\\' && pattern[index + 3] == 'n')
		{
			builder.Append(@"\r\n");
			return index + 3;
		}

		builder.Append('\\').Append(escaped);

		return index + 1;
	}

	// Appends the character at the index, or the construct that it opens, and answers the index of its last character.
	private static int AppendOutsideClass(StringBuilder builder, string pattern, int index, ref int classDepth)
	{
		char character = pattern[index];

		switch (character)
		{
			case '[':
				classDepth = 1;
				builder.Append(character);

				// A ] that directly follows the opening bracket or the ^ of a negated class is a member of the class.
				if (index + 1 < pattern.Length && pattern[index + 1] == '^')
					builder.Append(pattern[++index]);

				if (index + 1 < pattern.Length && pattern[index + 1] == ']')
					builder.Append(pattern[++index]);

				return index;

			case '(' when string.CompareOrdinal(strA: pattern, indexA: index, strB: "(?#", indexB: 0, length: 3) == 0:
				int end = pattern.IndexOf(')', index);
				int length = end < 0 ? pattern.Length - index : end + 1 - index;

				builder.Append(pattern, index, length);

				return index + length - 1;

			case '$':
				builder.Append(LineEndAssertion);
				return index;

			case '\n':
				builder.Append(LineBreak);
				return index;

			case '\r' when index + 1 < pattern.Length && pattern[index + 1] == '\n':
				builder.Append("\r\n");
				return index + 1;

			default:
				builder.Append(character);
				return index;
		}
	}
}
