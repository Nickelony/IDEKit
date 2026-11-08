namespace Nickelony.Toolkit.FuzzyMatching.Tests;

[TestClass]
public sealed class FuzzyMatchExtentTests
{
	private static readonly string[] s_queries = ["s", "ser", "sv man", "man ser", "/prov", "\"vice\"", "src/serv", "zzz", "a b c"];

	private static readonly (string Label, string? Description)[] s_candidates =
	[
		("Service.cs", "src/Services"),
		("ServiceManager.cs", "src/Core/Services"),
		("manager.cs", "src/service/provider"),
		("Provider.cs", null),
		("a.cs", "src/b/c"),
		("src/Services/Service.cs", null),
		("readme.md", ""),
		("Save all", "File"),
	];

	private static MatchRange SpanOf(IReadOnlyList<MatchRange> ranges) =>
		ranges.Count == 0 ? default : new MatchRange(ranges[0].Offset, ranges[^1].EndOffset - ranges[0].Offset);

	[TestMethod]
	[DataRow(FuzzyMatchMode.Text)]
	[DataRow(FuzzyMatchMode.Path)]
	public void Score_WithExtent_ReportsTheScoreKindAndSpansOfTryMatch(FuzzyMatchMode mode)
	{
		int matches = 0;

		foreach (string query in s_queries)
		{
			var matcher = new FuzzyMatcher(query, mode);

			foreach ((string label, string? description) in s_candidates)
			{
				int score = matcher.Score(label, description, out FuzzyMatchKind kind, out FuzzyMatchExtent extent);

				if (!matcher.TryMatch(label, description, out FuzzyMatch match))
				{
					Assert.AreEqual(0, score, $"{query} / {label}");
					Assert.AreEqual(FuzzyMatchKind.None, kind);
					Assert.AreEqual(default, extent);

					continue;
				}

				matches++;

				Assert.AreEqual(match.Score, score, $"{query} / {label}");
				Assert.AreEqual(match.Kind, kind, $"{query} / {label}");
				Assert.AreEqual(SpanOf(match.LabelRanges), extent.Label, $"{query} / {label}");
				Assert.AreEqual(SpanOf(match.DescriptionRanges), extent.Description, $"{query} / {label}");
			}
		}

		Assert.IsGreaterThan(20, matches, "The corpus must exercise matches.");
	}

	[TestMethod]
	public void Score_WithExtent_ForAPathThatEqualsTheQuery_SpansTheWholePath()
	{
		var matcher = new FuzzyMatcher("src/Services/Service.cs", FuzzyMatchMode.Path);

		int score = matcher.Score(
			label: "Service.cs",
			description: "src/Services",
			out FuzzyMatchKind kind,
			out FuzzyMatchExtent extent
		);

		Assert.IsGreaterThan(0, score);
		Assert.AreEqual(FuzzyMatchKind.Identity, kind);
		Assert.AreEqual(new MatchRange(offset: 0, length: "Service.cs".Length), extent.Label);
		Assert.AreEqual(new MatchRange(offset: 0, length: "src/Services".Length), extent.Description);
	}

	[TestMethod]
	public void Score_WithExtent_CalledAgainAfterAMatch_DoesNotCarryOverTheEarlierPositions()
	{
		var matcher = new FuzzyMatcher("ser");

		matcher.Score(label: "Service", description: null, kind: out _, extent: out _);
		int score = matcher.Score(label: "xx", description: null, out FuzzyMatchKind kind, out FuzzyMatchExtent extent);

		Assert.AreEqual(0, score);
		Assert.AreEqual(FuzzyMatchKind.None, kind);
		Assert.AreEqual(default, extent);
	}

	[TestMethod]
	public void Score_WithExtent_NullLabel_Throws()
	{
		var matcher = new FuzzyMatcher("a");
		Assert.ThrowsExactly<ArgumentNullException>(() => matcher.Score(label: null!, description: null, kind: out _, extent: out _));
	}
}
