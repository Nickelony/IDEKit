using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>Builds the regular expression of a query, so the search and the replacement find the same text.</summary>
internal static class FileSearchMatcher
{
	// A pattern that backtracks without end must not hold a search, so a match attempt that takes this long skips its file.
	internal static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

	/// <exception cref="ArgumentException">The pattern is empty or is not a valid regular expression.</exception>
	internal static Regex CreateRegex(FileSearchQuery query)
	{
		if (string.IsNullOrEmpty(query.Pattern))
			throw new ArgumentException("The pattern is empty.", nameof(query));

		string pattern = query.UseRegex ? query.Pattern : Regex.Escape(query.Pattern);

		if (query.MatchWholeWord)
			pattern = query.UseRegex ? @"\b(?:" + pattern + @")\b" : @"\b" + pattern + @"\b";

		RegexOptions options = RegexOptions.Multiline | (query.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		return new Regex(pattern, options, MatchTimeout);
	}
}
