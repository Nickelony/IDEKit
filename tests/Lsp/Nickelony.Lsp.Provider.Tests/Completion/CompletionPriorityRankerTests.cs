using Nickelony.Lsp.Protocol;
using static Nickelony.Lsp.Provider.Tests.PayloadTestHelpers;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class CompletionPriorityRankerTests
{
	[TestMethod]
	public void GetRanks_OrdersThePayloadsBySortText()
	{
		CompletionItemPayload[] payloads =
		[
			DeserializeCompletionItemPayload(new { label = "a", sortText = "0003" }),
			DeserializeCompletionItemPayload(new { label = "b", sortText = "0001" }),
			DeserializeCompletionItemPayload(new { label = "c", sortText = "0002" }),
		];

		Assert.AreSequenceEqual([2, 0, 1], CompletionPriorityRanker.GetRanks(payloads));
	}

	[TestMethod]
	public void GetRanks_WithoutSortText_FallsBackToTheLabel()
	{
		CompletionItemPayload[] payloads =
		[
			DeserializeCompletionItemPayload(new { label = "beta" }),
			DeserializeCompletionItemPayload(new { label = "alpha", sortText = "  " }),
			DeserializeCompletionItemPayload(new { label = "gamma" }),
		];

		Assert.AreSequenceEqual([1, 0, 2], CompletionPriorityRanker.GetRanks(payloads));
	}

	[TestMethod]
	public void GetRanks_ComparesTheKeysOrdinally()
	{
		CompletionItemPayload[] payloads =
		[
			DeserializeCompletionItemPayload(new { label = "a" }),
			DeserializeCompletionItemPayload(new { label = "B" }),
		];

		Assert.AreSequenceEqual([1, 0], CompletionPriorityRanker.GetRanks(payloads));
	}

	[TestMethod]
	public void GetRanks_ForEqualKeys_KeepsTheResponseOrder()
	{
		CompletionItemPayload[] payloads =
		[
			DeserializeCompletionItemPayload(new { label = "late", sortText = "0001" }),
			DeserializeCompletionItemPayload(new { label = "early", sortText = "0000" }),
			DeserializeCompletionItemPayload(new { label = "0001" }),
			DeserializeCompletionItemPayload(new { label = "other", sortText = "0001" }),
		];

		Assert.AreSequenceEqual([1, 0, 2, 3], CompletionPriorityRanker.GetRanks(payloads));
	}

	[TestMethod]
	public void GetRanks_ForAPayloadWithNeitherSortTextNorLabel_RanksItFirst()
	{
		CompletionItemPayload[] payloads =
		[
			DeserializeCompletionItemPayload(new { label = "a" }),
			DeserializeCompletionItemPayload(new { kind = 3 }),
		];

		Assert.AreSequenceEqual([1, 0], CompletionPriorityRanker.GetRanks(payloads));
	}

	[TestMethod]
	public void GetRanks_ForNoPayloads_ReturnsNoRanks() => Assert.IsEmpty(CompletionPriorityRanker.GetRanks([]));

	[TestMethod]
	public void GetPriority_FallsAsTheRankGrows()
	{
		Assert.IsGreaterThan(
			CompletionPriorityRanker.GetPriority(1, isPreselected: false),
			CompletionPriorityRanker.GetPriority(0, isPreselected: false)
		);

		Assert.IsGreaterThan(
			CompletionPriorityRanker.GetPriority(5000, isPreselected: false),
			CompletionPriorityRanker.GetPriority(4999, isPreselected: false)
		);
	}

	[TestMethod]
	public void GetPriority_ForAPreselectedItem_OutranksEveryRankedItem()
	{
		Assert.IsGreaterThan(
			CompletionPriorityRanker.GetPriority(0, isPreselected: false),
			CompletionPriorityRanker.GetPriority(50_000, isPreselected: true)
		);
	}
}
