using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FindPattern;

/// <summary>Builds the regular expression and the options that find the text the user typed into a find box.</summary>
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

	// The characters that a pattern needs the rewrite for: an anchor, an escape, a line break, and the start of an (?x) comment.
	private static readonly SearchValues<char> s_rewriteTriggers = SearchValues.Create("$\\\n#");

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
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A whole-word match groups a regular expression so every alternative keeps both boundaries, and <c>\b</c> anchors
	/// on word characters. Find text that starts or ends with a non-word character, such as <c>-foo</c>, does not match
	/// after a space and can match inside a larger token. A token-accurate rule needs the caller's identifier policy,
	/// which this neutral primitive does not know.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A CRLF is one line terminator. An anchoring <c>$</c> becomes a lookaround that holds before a line
	/// feed and before a CRLF, but never between its two characters, so a CRLF line ends where its characters end.
	/// <c>\n</c> outside a class matches a whole CRLF, and a lone LF too.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A pattern with a regular expression gets a guard at both ends, so a match never starts or ends between the CR
	/// and the LF of one terminator; <c>.</c> and a class such as <c>\s</c> can match the CR, but never leave
	/// it behind alone. Literal find text gets the guard only when it holds a line terminator.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <c>^</c> needs <see cref="RegexOptions.Multiline"/>, which <see cref="BuildOptions"/> adds,
	/// and <see cref="RegexOptions.NonBacktracking"/> cannot run such a pattern, because it has no lookaround.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A pattern that turns on <c>(?x)</c> keeps its line breaks and <c>#</c> comments as typed, and a comment
	/// that ends the pattern is closed with a line break, so it cannot swallow the guard.
	/// </description>
	/// </item>
	/// </list>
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
	private static string RewriteLineTerminators(string pattern)
	{
		// The rewrite makes $ hold before a CRLF, and \n match the whole CRLF. An escaped $, or a $ in a character class, a (?#...) group comment or the # comment of an (?x) pattern, is text and stays as it is.
		// comment or the # comment of an (?x) pattern, is text and stays as it is.
		if (pattern.AsSpan().IndexOfAny(s_rewriteTriggers) < 0)
			return pattern;

		// A \r\n pair already names the whole terminator, and a line break in an (?x) pattern is white space. A # comment that ends the pattern
		// gets a line break, which ends it before the guard that the caller closes the pattern with.
		var builder = new StringBuilder(pattern.Length + 32);
		var extended = new ExtendedMode();

		int classDepth = 0;

		for (int index = 0; index < pattern.Length; index++)
		{
			char character = pattern[index];

			if (extended.IsInComment)
			{
				builder.Append(character);
				extended.IsInComment = character != '\n';
			}
			else if (character == '\\' && index + 1 < pattern.Length)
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
				index = AppendOutsideClass(builder, pattern, index, ref classDepth, extended);
			}
		}

		if (extended.IsInComment)
			builder.Append('\n');

		return builder.ToString();
	}

	// Follows whether the (?x) option holds, which makes # start a comment and a line break white space. The option is scoped by the group that
	// sets it, so each open group keeps the state to return to.
	private sealed class ExtendedMode
	{
		private readonly Stack<bool> _enclosing = new();

		internal bool IsOn { get; private set; }

		internal bool IsInComment { get; set; }

		// Answers the index of the last character that the group consumes: the opening parenthesis, or the closing one of an option group that
		// has no colon, because that group opens nothing for a closing parenthesis to pop.
		internal int OpenGroup(string pattern, int index)
		{
			_enclosing.Push(IsOn);

			// An option group is (? followed by the letters of the options, with a - before the ones to turn off, and then ) or :.
			if (index + 1 >= pattern.Length || pattern[index + 1] != '?')
				return index;

			int end = index + 2;

			bool turnsOn = true;
			bool? extended = null;

			for (; end < pattern.Length && pattern[end] is 'i' or 'm' or 'n' or 's' or 'x' or '-'; end++)
			{
				if (pattern[end] == '-')
					turnsOn = false;
				else if (pattern[end] == 'x')
					extended = turnsOn;
			}

			if (end >= pattern.Length || pattern[end] is not (')' or ':'))
				return index;

			IsOn = extended ?? IsOn;

			// An option group with no colon sets the option for the rest of the group that holds it, and opens no group of its own.
			if (pattern[end] != ')')
				return index;

			_enclosing.Pop();

			return end;
		}

		internal void CloseGroup()
		{
			if (_enclosing.Count > 0)
				IsOn = _enclosing.Pop();
		}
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
	private static int AppendOutsideClass(StringBuilder builder, string pattern, int index, ref int classDepth, ExtendedMode extended)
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

			case '(':
				int lastIndex = extended.OpenGroup(pattern, index);
				builder.Append(pattern, index, lastIndex + 1 - index);

				return lastIndex;

			case ')':
				extended.CloseGroup();
				builder.Append(character);

				return index;

			case '#' when extended.IsOn:
				extended.IsInComment = true;
				builder.Append(character);

				return index;

			case '$':
				builder.Append(LineEndAssertion);
				return index;

			case '\n' when extended.IsOn:
				builder.Append(character);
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
