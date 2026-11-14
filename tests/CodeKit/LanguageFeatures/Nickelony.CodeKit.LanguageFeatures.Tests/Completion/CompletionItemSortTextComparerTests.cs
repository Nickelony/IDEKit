using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class CompletionItemSortTextComparerTests
{
	[TestMethod]
	public void SortTextComparer_OrdersBySortTextAndFallsBackToTheLabel()
	{
		CompletionItem[] items = [new("zebra") { SortText = "0001" }, new("apple"), new("mango") { SortText = "0000" }, new("banana")];

		CompletionItem[] ordered = [.. items.OrderBy(item => item, CompletionItem.SortTextComparer)];

		Assert.AreSequenceEqual(["mango", "zebra", "apple", "banana"], [.. ordered.Select(item => item.Label)]);
	}

	[TestMethod]
	public void SortTextComparer_ComparesOrdinallyAndBreaksATieByLabel()
	{
		var upper = new CompletionItem("b") { SortText = "A" };
		var lower = new CompletionItem("a") { SortText = "a" };
		var sameKeyLaterLabel = new CompletionItem("z") { SortText = "A" };

		Assert.IsLessThan(0, CompletionItem.SortTextComparer.Compare(upper, lower));
		Assert.IsLessThan(0, CompletionItem.SortTextComparer.Compare(upper, sameKeyLaterLabel));
		Assert.AreEqual(0, CompletionItem.SortTextComparer.Compare(upper, upper));
	}

	[TestMethod]
	public void SortTextComparer_ANullItem_OrdersFirst()
	{
		Assert.IsLessThan(0, CompletionItem.SortTextComparer.Compare(null, new CompletionItem("a")));
		Assert.IsGreaterThan(0, CompletionItem.SortTextComparer.Compare(new CompletionItem("a"), null));
	}
}
