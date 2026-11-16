using System.Text.RegularExpressions;
using Nickelony.Toolkit.TextSearch;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Covers the conversion of what a find box holds into the regular-expression query that the helpers run.</summary>
[TestClass]
public sealed class RegexFindQueryTests
{
	[TestMethod]
	public void From_EachSwitchOfAFindBox_TakesThePatternAndTheOptionsOfTheSharedBuilder()
	{
		const string text = "a$b\nc";

		foreach (bool matchCase in new[] { false, true })
		{
			foreach (bool matchWholeWord in new[] { false, true })
			{
				foreach (bool useRegex in new[] { false, true })
				{
					RegexFindQuery query = RegexFindQuery.From(new FindQuery(text, matchCase, matchWholeWord, useRegex));

					Assert.AreEqual(FindPatternBuilder.Build(text, useRegex, matchWholeWord), query.Pattern);
					Assert.AreEqual(FindPatternBuilder.BuildOptions(matchCase), query.Options);
				}
			}
		}
	}

	[TestMethod]
	public void From_NoTimeout_LeavesTheMatchTimeoutAtItsDefault() =>
		Assert.AreEqual(TimeSpan.Zero, RegexFindQuery.From(new FindQuery("a")).MatchTimeout);

	[TestMethod]
	public void From_ATimeout_IsCarried() =>
		Assert.AreEqual(TimeSpan.FromSeconds(3), RegexFindQuery.From(new FindQuery("a"), TimeSpan.FromSeconds(3)).MatchTimeout);

	[TestMethod]
	public void From_EmptyFindText_FindsNothing()
	{
		RegexFindQuery query = RegexFindQuery.From(FindQuery.Empty);

		Assert.AreEqual(string.Empty, query.Pattern);
		Assert.AreEqual(0, FindReplaceOperations.CountMatches("aaa", query));
	}

	[TestMethod]
	public void From_ADefaultFindQuery_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => RegexFindQuery.From(default));

	[TestMethod]
	public void ReplaceAll_LineAnchorsOverLfAndCrlfText_BracketTheMatchesOfEachLine()
	{
		foreach ((string text, string pattern, string bracketed) in TestLineAnchors.All)
		{
			RegexFindQuery query = RegexFindQuery.From(new FindQuery(pattern, MatchCase: true, UseRegex: true));
			Assert.AreEqual(bracketed, FindReplaceOperations.ReplaceAll(text, query, "[$0]"), $"pattern {pattern}");
		}
	}
}
