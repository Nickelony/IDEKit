using System.Text.RegularExpressions;
using Nickelony.Toolkit.FindPattern;

namespace Nickelony.Toolkit.FileSearch.Tests;

/// <summary>
/// Covers that the search of a folder builds its regular expression with the rule of the find bar of an editor.
/// </summary>
[TestClass]
public sealed class FileSearchMatcherTests
{
	[TestMethod]
	public void CreateRegex_EachSwitchOfAQuery_BuildsThePatternAndTheOptionsOfTheSharedBuilder()
	{
		foreach (bool matchCase in new[] { false, true })
		{
			foreach (bool matchWholeWord in new[] { false, true })
			{
				foreach (bool useRegex in new[] { false, true })
				{
					var query = new FileSearchQuery("a$b\nc")
					{
						MatchCase = matchCase,
						MatchWholeWord = matchWholeWord,
						UseRegex = useRegex,
					};

					Regex regex = FileSearchMatcher.CreateRegex(query);

					Assert.AreEqual(FindPatternBuilder.Build("a$b\nc", useRegex, matchWholeWord), regex.ToString());
					Assert.AreEqual(FindPatternBuilder.BuildOptions(matchCase), regex.Options);
					Assert.AreEqual(FileSearchMatcher.MatchTimeout, regex.MatchTimeout);
				}
			}
		}
	}

	[TestMethod]
	public void CreateRegex_AnEmptyPattern_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => FileSearchMatcher.CreateRegex(new FileSearchQuery(string.Empty)));
}
