using System.Text;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.TextSearch;

/// <summary>Builds the regular expression and the options that find the text a person typed into a find box.</summary>
/// <remarks>
/// A find bar and a search of the files below a folder build their expressions here, so one query finds
/// the same text in both. Literal find text is escaped, so both find modes share one code path.
/// </remarks>
public static class FindPatternBuilder
{
	// The end of a line: before a CRLF, before a lone LF, or at the end of the text, but not between the CR and the LF of one line terminator.
	private const string LineEndAssertion = @"(?:(?=\r\n)|(?<!\r)(?=\n)|\z)";

	// A line terminator of the text: a CRLF as one unit, or a lone LF.
	private const string LineTerminator = @"(?:\r\n|\n)";

	// Holds everywhere but between the CR and the LF of one line terminator, so a match starts and ends outside it.
	private const string LineTerminatorGuard = @"(?!(?<=\r)\n)";

	/// <summary>
	/// Builds a regex pattern from the find text, escaping it when it is not already a regular expression.
	/// </summary>
	/// <param name="findText">
	/// The text to find, or a regular expression when <paramref name="useRegex"/> is set.
	/// </param>
	/// <param name="useRegex">Whether <paramref name="findText"/> is a regular expression and not literal text.</param>
	/// <param name="matchWholeWord">Whether a match must start and end on a word boundary.</param>
	/// <returns>The built pattern, or an empty string when the find text is empty.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="findText"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A whole-word match groups a regular expression so every alternative keeps both boundaries,
	/// and uses <c>\b</c>, which anchors on word characters. Find text that starts or ends with a non-word
	/// character (for example <c>-foo</c>) then does not match after a space and can match inside a larger token;
	/// a token-accurate rule needs the caller's identifier policy, which this neutral primitive does not know.
	/// </para>
	/// <para>
	/// A CRLF is one line terminator. An anchoring <c>$</c> of a regular
	/// expression becomes a lookaround that holds before a line feed and before a carriage return and line feed,
	/// but never between the two, so a CRLF line ends where its characters end, and <c>\n</c> outside a class matches
	/// a whole CRLF, and a lone LF too. A pattern with a regular expression also gets a guard at both ends, so a match
	/// never starts or ends between the CR and the LF of one line terminator: <c>.</c> and a class such as <c>\s</c>
	/// can match the CR, but never leave it behind alone. Literal find text gets the guard only when it holds
	/// a line terminator. <c>^</c> needs <see cref="RegexOptions.Multiline"/>, which <see cref="BuildOptions"/> adds.
	/// <see cref="RegexOptions.NonBacktracking"/> cannot run such a pattern, because it has no lookaround.
	/// </para>
	/// </remarks>
	public static string Build(string findText, bool useRegex, bool matchWholeWord)
	{
		ArgumentNullException.ThrowIfNull(findText);

		if (string.IsNullOrEmpty(findText))
			return string.Empty;

		string pattern = RewriteLineTerminators(useRegex ? findText : Regex.Escape(findText));

		if (useRegex || findText.AsSpan().ContainsAny('\r', '\n'))
			pattern = LineTerminatorGuard + "(?:" + pattern + ")" + LineTerminatorGuard;

		if (matchWholeWord)
		{
			// Group regular expressions so every alternative keeps both word boundaries; escaped
			// literal text cannot contain a top-level alternation and needs no grouping.
			pattern = useRegex ? @"\b(?:" + pattern + @")\b" : @"\b" + pattern + @"\b";
		}

		return pattern;
	}

	/// <summary>
	/// Builds <see cref="RegexOptions"/> for the requested case sensitivity, with <c>^</c> anchoring at each line.
	/// </summary>
	/// <param name="matchCase">Whether upper and lower case differ.</param>
	/// <remarks>
	/// The options always hold <see cref="RegexOptions.Multiline"/>.
	/// Case-insensitive matching adds <see cref="RegexOptions.CultureInvariant"/>, so the result does not depend
	/// on the current culture (for example the Turkish dotted and dotless I). Callers that build their own options
	/// should add both flags themselves.
	/// </remarks>
	public static RegexOptions BuildOptions(bool matchCase) =>
		matchCase ? RegexOptions.Multiline : RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	// .NET anchors a multiline $ only before a line feed, so it never holds at the end of a CRLF line, and a \n matches the LF of a CRLF alone.
	// The rewrite makes $ hold before a CRLF and \n match the whole CRLF. An escaped $, one inside a character class and one inside a group
	// comment are text, and stay as they are, and so does a \r\n pair, which already names the whole line terminator.
	private static string RewriteLineTerminators(string pattern)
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

	// Appends the escape at the index, and answers the index of its last character. A \n outside a class is a whole line terminator, and a \r\n pair
	// names the whole line terminator already.
	private static int AppendEscape(StringBuilder builder, string pattern, int index, bool isInClass)
	{
		char escaped = pattern[index + 1];

		if (!isInClass && escaped == 'n')
		{
			builder.Append(LineTerminator);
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
				builder.Append(LineTerminator);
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
