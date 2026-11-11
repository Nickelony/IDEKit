using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class CompletionItemComparerTests
{
	[TestMethod]
	public void BySortText_OrdersBySortTextAndFallsBackToTheLabel()
	{
		CompletionItem[] items = [new("zebra") { SortText = "0001" }, new("apple"), new("mango") { SortText = "0000" }, new("banana")];

		CompletionItem[] ordered = [.. items.OrderBy(item => item, CompletionItemComparer.BySortText)];

		Assert.AreSequenceEqual(["mango", "zebra", "apple", "banana"], [.. ordered.Select(item => item.Label)]);
	}

	[TestMethod]
	public void BySortText_ComparesOrdinallyAndBreaksATieByLabel()
	{
		var upper = new CompletionItem("b") { SortText = "A" };
		var lower = new CompletionItem("a") { SortText = "a" };
		var sameKeyLaterLabel = new CompletionItem("z") { SortText = "A" };

		Assert.IsLessThan(0, CompletionItemComparer.BySortText.Compare(upper, lower));
		Assert.IsLessThan(0, CompletionItemComparer.BySortText.Compare(upper, sameKeyLaterLabel));
		Assert.AreEqual(0, CompletionItemComparer.BySortText.Compare(upper, upper));
	}

	[TestMethod]
	public void BySortText_ANullItem_OrdersFirst()
	{
		Assert.IsLessThan(0, CompletionItemComparer.BySortText.Compare(null, new CompletionItem("a")));
		Assert.IsGreaterThan(0, CompletionItemComparer.BySortText.Compare(new CompletionItem("a"), null));
	}
}
