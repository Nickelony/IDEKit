using System.Text.RegularExpressions;
using Nickelony.Toolkit.FindPattern;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>Builds the regular expression of a query, so the search and the replacement find the same text.</summary>
/// <remarks>
/// The pattern and the options come from <see cref="FindPatternBuilder"/>, so one query finds the same text in the find
/// bar of an editor and in a search of a folder.
/// </remarks>
internal static class FileSearchMatcher
{
	// A pattern that backtracks without end must not hold a search, so a match attempt that takes this long skips its file.
	internal static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

	/// <exception cref="ArgumentException">The text is empty or is not a valid regular expression.</exception>
	internal static Regex CreateRegex(FileSearchQuery query)
	{
		if (string.IsNullOrEmpty(query.Text))
			throw new ArgumentException("The search text is empty.", nameof(query));

		string pattern = FindPatternBuilder.Build(query.Text, query.UseRegex, query.MatchWholeWord);

		return new Regex(pattern, FindPatternBuilder.BuildOptions(query.MatchCase), MatchTimeout);
	}
}
