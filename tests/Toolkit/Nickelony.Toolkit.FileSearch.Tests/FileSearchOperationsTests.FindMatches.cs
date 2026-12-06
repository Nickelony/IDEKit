using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FileSearch.Tests;

public sealed partial class FileSearchOperationsTests
{
	[TestMethod]
	public void FindMatches_AText_ListsTheMatchesWithTheSamePositionsAsASearchOfAFile()
	{
		IReadOnlyList<FileSearchMatch> matches = FileSearchOperations.FindMatches("first\nsecond total\n  total again total\n", new FileSearchQuery("total"));

		Assert.AreSequenceEqual(
			[(1, 7, 1, 12), (2, 2, 2, 7), (2, 14, 2, 19)],
			[.. matches.Select(match => (match.Line, match.Character, match.EndLine, match.EndCharacter))]
		);

		Assert.AreSequenceEqual([(13, 5), (21, 5), (33, 5)], [.. matches.Select(match => (match.Offset, match.Length))]);
		Assert.AreEqual("second total", matches[0].Preview);
	}

	[TestMethod]
	public void FindMatches_TheSwitchesOfTheQuery_Apply()
	{
		const string text = "Total totals total";

		Assert.HasCount(3, FileSearchOperations.FindMatches(text, new FileSearchQuery("total")));
		Assert.HasCount(2, FileSearchOperations.FindMatches(text, new FileSearchQuery("total") { MatchCase = true }));
		Assert.HasCount(2, FileSearchOperations.FindMatches(text, new FileSearchQuery("total") { MatchWholeWord = true }));
		Assert.HasCount(2, FileSearchOperations.FindMatches(text, new FileSearchQuery(@"\bt\w+") { UseRegex = true, MatchCase = true }));
	}

	[TestMethod]
	public void FindMatches_TheLimitOfTheQuery_BoundsTheResult()
	{
		IReadOnlyList<FileSearchMatch> matches = FileSearchOperations.FindMatches("a a a a a", new FileSearchQuery("a") { MaxMatches = 3 });

		Assert.HasCount(3, matches);
	}

	[TestMethod]
	public void FindMatches_ABadQuery_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => FileSearchOperations.FindMatches("text", new FileSearchQuery(string.Empty)));
		Assert.ThrowsExactly<ArgumentException>(() => FileSearchOperations.FindMatches("text", new FileSearchQuery("(") { UseRegex = true }));
		Assert.ThrowsExactly<ArgumentNullException>(() => FileSearchOperations.FindMatches(null!, new FileSearchQuery("a")));
	}

	[TestMethod]
	public void FindMatches_APatternThatRunsPastItsLimit_ThrowsTheTimeout()
	{
		string text = new string('a', 40_000) + "!";

		Assert.ThrowsExactly<RegexMatchTimeoutException>(() => FileSearchOperations.FindMatches(text, new FileSearchQuery("(a+)+$") { UseRegex = true }));
	}

	[TestMethod]
	public void FindMatches_ATimeout_CarriesTheInputThePatternAndTheLimitOfTheRuntimeException()
	{
		string text = new string('a', 40_000) + "!";

		var exception = Assert.ThrowsExactly<RegexMatchTimeoutException>(() =>
			FileSearchOperations.FindMatches(text, new FileSearchQuery("(a+)+$") { UseRegex = true })
		);

		Assert.AreEqual(text, exception.Input);
		Assert.Contains("(a+)+", exception.Pattern);
		Assert.AreEqual(TimeSpan.FromSeconds(2), exception.MatchTimeout);
	}

	[TestMethod]
	public void FindMatches_AListThatReachesTheLimit_MayBeCut()
	{
		var query = new FileSearchQuery("a") { MaxMatches = 3 };

		Assert.HasCount(3, FileSearchOperations.FindMatches("a a a", query));
		Assert.HasCount(3, FileSearchOperations.FindMatches("a a a a", query));
	}
}
