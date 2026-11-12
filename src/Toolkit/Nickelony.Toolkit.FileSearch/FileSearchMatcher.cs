using System.Text;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>Builds the regular expression of a query, so the search and the replacement find the same text.</summary>
/// <remarks>
/// The pattern and the options follow <c>FindReplaceOperations.BuildPattern</c> and <c>BuildRegexOptions</c> of <c>Nickelony.CodeKit.Editor</c>,
/// so one query finds the same text in the find bar of an editor and in a search of a folder; this package references no editor package and keeps
/// its own copy of that rule.
/// </remarks>
internal static class FileSearchMatcher
{
	// A pattern that backtracks without end must not hold a search, so a match attempt that takes this long skips its file.
	internal static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

	// The end of a line: before a CRLF, before a lone LF, or at the end of the text, but not between the CR and the LF of one line break.
	private const string LineEndAssertion = @"(?:(?=\r\n)|(?<!\r)(?=\n)|\z)";

	/// <exception cref="ArgumentException">The pattern is empty or is not a valid regular expression.</exception>
	internal static Regex CreateRegex(FileSearchQuery query)
	{
		if (string.IsNullOrEmpty(query.Pattern))
			throw new ArgumentException("The pattern is empty.", nameof(query));

		string pattern = query.UseRegex ? RewriteLineEndAnchors(query.Pattern) : Regex.Escape(query.Pattern);

		if (query.MatchWholeWord)
			pattern = query.UseRegex ? @"\b(?:" + pattern + @")\b" : @"\b" + pattern + @"\b";

		RegexOptions options = RegexOptions.Multiline | (query.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		return new Regex(pattern, options, MatchTimeout);
	}

	// .NET anchors a multiline $ only before a line feed, so it never holds at the end of a CRLF line. An escaped $, one inside a character
	// class and one inside a group comment are text, and stay as they are.
	private static string RewriteLineEndAnchors(string pattern)
	{
		if (!pattern.Contains('$', StringComparison.Ordinal))
			return pattern;

		var builder = new StringBuilder(pattern.Length + 32);
		int classDepth = 0;

		for (int index = 0; index < pattern.Length; index++)
		{
			char character = pattern[index];

			if (character == '\\' && index + 1 < pattern.Length)
			{
				builder.Append(character).Append(pattern[++index]);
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
			else if (character == '[')
			{
				classDepth = 1;
				builder.Append(character);

				// A ] that directly follows the opening bracket or the ^ of a negated class is a member of the class.
				if (index + 1 < pattern.Length && pattern[index + 1] == '^')
					builder.Append(pattern[++index]);

				if (index + 1 < pattern.Length && pattern[index + 1] == ']')
					builder.Append(pattern[++index]);
			}
			else if (character == '(' && string.CompareOrdinal(strA: pattern, indexA: index, strB: "(?#", indexB: 0, length: 3) == 0)
			{
				int end = pattern.IndexOf(')', index);
				int length = end < 0 ? pattern.Length - index : end + 1 - index;

				builder.Append(pattern, index, length);
				index += length - 1;
			}
			else if (character == '$')
			{
				builder.Append(LineEndAssertion);
			}
			else
			{
				builder.Append(character);
			}
		}

		return builder.ToString();
	}
}
