using System.Globalization;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
// The Turkish-culture test mutates the process-wide culture, so this class must not run in parallel.
[DoNotParallelize]
public sealed class CompletionFilterTests
{
	private static readonly IReadOnlyList<CompletionItem> s_items = TestCompletionCatalog.Items;

	[TestMethod]
	public void FilterByWord_EmptyItems_ReturnsEmpty()
	{
		IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord([], "Alpha");
		Assert.IsEmpty(result);
	}

	[TestMethod]
	public void FilterByWord_NullElement_Throws()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CompletionFilter.FilterByWord([null!], "Alpha"));

		Assert.AreEqual("items", exception.ParamName);
		Assert.Contains("null element at index 0", exception.Message);
	}

	[TestMethod]
	public void FilterByWord_MultipleMatches_PreserveInputOrderAndItemIdentity()
	{
		IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord(s_items, "a");

		Assert.HasCount(3, result);
		Assert.AreSame(s_items[0], result[0]);
		Assert.AreSame(s_items[1], result[1]);
		Assert.AreSame(s_items[2], result[2]);
	}

	[TestMethod]
	public void FilterByWord_WhitespaceOnlyWord_MatchesFilterTextLiterally()
	{
		// A whitespace-only word is matched literally rather than treated as empty; only an item whose
		// filter text contains the whitespace matches.
		var item = new CompletionItem("display") { FilterText = "Beta: " };

		IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord([item], " ");

		Assert.HasCount(1, result);
	}

	[TestMethod]
	public void FilterByWord_EmptyWord_ReturnsCallerOwnedCopyOfAllItems()
	{
		IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord(s_items, string.Empty);

		Assert.AreNotSame(s_items, result);
		Assert.AreSequenceEqual([.. s_items], [.. result]);
	}

	[TestMethod]
	public void FilterByWord_UnderTurkishCulture_KeepsOrdinalCaseInsensitiveMatching()
	{
		// Turkish maps 'I' and 'i' to different letters; the ordinal contract must keep ASCII casing
		// variants matching regardless of the current culture.
		CultureInfo previousCulture = CultureInfo.CurrentCulture;
		CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
			CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");

			IReadOnlyList<CompletionItem> items = [new CompletionItem("Item") { InsertText = "Item" }];

			IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord(items, "item");

			Assert.HasCount(1, result);
			Assert.AreEqual("Item", result[0].InsertText);
		}
		finally
		{
			CultureInfo.CurrentCulture = previousCulture;
			CultureInfo.CurrentUICulture = previousUiCulture;
		}
	}

	[TestMethod]
	public void FilterByWord_ContainsMatch_IsCaseInsensitive()
	{
		IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord(s_items, "ET");

		Assert.HasCount(1, result);
		Assert.AreEqual("Beta: ", result[0].InsertText);
	}

	[TestMethod]
	public void FilterByWord_NonAsciiCaseVariant_MatchesUnderOrdinalFolding()
	{
		// Ordinal case-insensitivity folds through the invariant casing table, so a non-ASCII
		// character keeps matching its case variant instead of depending on the current culture.
		var item = new CompletionItem("display") { FilterText = "Caf\u00E9" };

		IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord([item], "CAF\u00C9");

		Assert.HasCount(1, result);
		Assert.AreSame(item, result[0]);
	}

	[TestMethod]
	public void FilterByWord_NoMatch_ReturnsAndReusesTheSharedEmptyResult()
	{
		// The no-match refresh path returns one shared empty list instead of allocating per call.
		IReadOnlyList<CompletionItem> first = CompletionFilter.FilterByWord(s_items, "Zzz");
		IReadOnlyList<CompletionItem> second = CompletionFilter.FilterByWord(s_items, "Zzz");

		Assert.IsEmpty(first);
		Assert.AreSame(first, second);
	}

	[TestMethod]
	public void FilterByWord_MatchesFilterTextWhenInsertTextDiffers()
	{
		var item = new CompletionItem("display") { InsertText = "inserted", FilterText = "aliased" };

		IReadOnlyList<CompletionItem> result = CompletionFilter.FilterByWord([item], "alias");

		Assert.HasCount(1, result);
	}

	[TestMethod]
	public void FilterByWord_DoesNotMatchInsertText()
	{
		// The match rule covers filter text and its label fallback only; commit text must not widen it.
		var aliased = new CompletionItem("display") { InsertText = "inserted", FilterText = "aliased" };

		Assert.IsEmpty(CompletionFilter.FilterByWord([aliased], "sert"));

		// The catalog's Beta item inserts "Beta: " while its label is "Beta"; a word that only the
		// insertion text contains selects nothing either.
		Assert.IsEmpty(CompletionFilter.FilterByWord(s_items, "a: "));
	}

	[TestMethod]
	public void FilterByFuzzyWord_ASubsequenceMatch_IsKeptWhereFilterByWordDropsIt()
	{
		CompletionItem[] items = [new("print_screen_buffer"), new("sprint"), new("unrelated")];

		Assert.IsEmpty(CompletionFilter.FilterByWord(items, "psb"));
		Assert.AreSequenceEqual(["print_screen_buffer"], [.. CompletionFilter.FilterByFuzzyWord(items, "psb").Select(item => item.Label)]);
	}

	[TestMethod]
	public void FilterByFuzzyWord_MatchesTheFilterTextIgnoringCase()
	{
		CompletionItem[] items = [new("zeta") { FilterText = "alpha" }, new("Alpha"), new("beta"), new("alphabet")];

		string[] labels = [.. CompletionFilter.FilterByFuzzyWord(items, "ALPH").Select(item => item.Label)];

		Assert.HasCount(3, labels);
		Assert.DoesNotContain("beta", labels);
	}

	[TestMethod]
	public void FilterByFuzzyWord_RanksTheBestScoreFirst()
	{
		CompletionItem[] items = [new("xget_value_extra"), new("getValue"), new("GetVersion")];

		var matcher = new FuzzyMatcher("getv");

		IReadOnlyList<CompletionItem> ranked = CompletionFilter.FilterByFuzzyWord(items, "getv");
		int[] scores = [.. ranked.Select(item => matcher.Score(item.FilterText))];

		Assert.HasCount(3, ranked);
		Assert.AreSequenceEqual([.. scores.OrderByDescending(score => score)], scores);
		Assert.AreEqual("xget_value_extra", ranked[^1].Label);
	}

	[TestMethod]
	public void FilterByFuzzyWord_ItemsOfEqualScoreFollowTheirSortText()
	{
		CompletionItem[] items =
		[
			new("last") { FilterText = "alpha", SortText = "2" },
			new("first") { FilterText = "alpha", SortText = "1" },
			new("unsorted") { FilterText = "alpha" },
		];

		Assert.AreSequenceEqual(["first", "last", "unsorted"], [.. CompletionFilter.FilterByFuzzyWord(items, "alp").Select(item => item.Label)]);
	}

	[TestMethod]
	public void FilterByFuzzyWord_ItemsThatCompareEqual_KeepTheirInputOrder()
	{
		CompletionItem[] items = [new("same") { FilterText = "alpha", Detail = "first" }, new("same") { FilterText = "alpha", Detail = "second" }];
		Assert.AreSequenceEqual(["first", "second"], [.. CompletionFilter.FilterByFuzzyWord(items, "alp").Select(item => item.Detail)]);
	}

	[TestMethod]
	public void FilterByFuzzyWord_AnEmptyOrWhitespaceWord_KeepsEveryItemInInputOrderInAFreshList()
	{
		CompletionItem[] items = [new("b") { SortText = "2" }, new("a") { SortText = "1" }];

		IReadOnlyList<CompletionItem> empty = CompletionFilter.FilterByFuzzyWord(items, string.Empty);
		IReadOnlyList<CompletionItem> blank = CompletionFilter.FilterByFuzzyWord(items, "  ");

		Assert.AreSequenceEqual(["b", "a"], [.. empty.Select(item => item.Label)]);
		Assert.AreSequenceEqual(["b", "a"], [.. blank.Select(item => item.Label)]);
		Assert.AreNotSame(items, empty);
	}

	[TestMethod]
	public void FilterByFuzzyWord_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionFilter.FilterByFuzzyWord(null!, "a"));
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionFilter.FilterByFuzzyWord([], null!));

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CompletionFilter.FilterByFuzzyWord([null!], "a"));

		Assert.AreEqual("items", exception.ParamName);
	}
}
