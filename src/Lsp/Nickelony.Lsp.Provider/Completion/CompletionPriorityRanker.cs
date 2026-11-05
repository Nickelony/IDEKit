using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.Lsp.Provider;

/// <summary>Ranks completion payloads in protocol order and turns each rank into the priority hint of its item.</summary>
internal static class CompletionPriorityRanker
{
	// The priority hint is a single descending number (higher sorts first). The base leaves room for the
	// response-order rank of the largest realistic list without reaching zero, and the preselection bonus
	// lifts a preselected item above every ranked item.
	private const double PriorityBase = 100000.0;
	private const double PreselectedPriorityBonus = 1000000.0;

	/// <summary>Assigns every payload its zero-based rank in protocol order; each parsed item uses its rank as the priority hint input.</summary>
	/// <param name="itemPayloads">The payloads of one completion answer, in response order.</param>
	/// <returns>The rank of each payload, at the index of the payload.</returns>
	/// <remarks>
	/// The order is the ordinal order of the protocol ordering key: <c>sortText</c> when it has text, otherwise the label. Equal keys keep
	/// the server's response order.
	/// </remarks>
	internal static int[] GetRanks(Protocol.CompletionItemPayload[] itemPayloads)
	{
		int[] indices = new int[itemPayloads.Length];

		// Precompute each payload's ordering key once: the comparator runs O(n log n) times, so resolving the key
		// inside it would re-read and, for a label fallback, re-materialize the same string on every comparison.
		string[] sortKeys = new string[itemPayloads.Length];

		for (int i = 0; i < indices.Length; i++)
		{
			indices[i] = i;
			sortKeys[i] = GetSortKey(itemPayloads[i]);
		}

		Array.Sort(
			indices,

			(left, right) =>
			{
				int comparison = string.CompareOrdinal(sortKeys[left], sortKeys[right]);

				// Equal sort keys keep the server's response order.
				return comparison != 0 ? comparison : left.CompareTo(right);
			}
		);

		int[] ranks = new int[itemPayloads.Length];

		for (int rank = 0; rank < indices.Length; rank++)
			ranks[indices[rank]] = rank;

		return ranks;
	}

	/// <summary>Builds the derived priority hint from the protocol ordering rank and the preselect flag.</summary>
	/// <param name="priorityRank">The zero-based protocol ordering rank of the item.</param>
	/// <param name="isPreselected">Whether the server preselected the item.</param>
	/// <returns>The priority hint; a higher value sorts first.</returns>
	/// <remarks>
	/// Higher values sort first for consumers that order by a single number. The rank follows the protocol ordering key (<c>sortText</c>,
	/// falling back to the label), so the numeric hint agrees with <see cref="CompletionItem.SortText"/>; the protocol fields remain authoritative
	/// and are carried separately on the item. A preselected item is surfaced above every other item.
	/// </remarks>
	internal static double GetPriority(int priorityRank, bool isPreselected)
	{
		double priority = PriorityBase - priorityRank;

		if (isPreselected)
			priority += PreselectedPriorityBonus;

		return priority;
	}

	/// <summary>Returns a payload's protocol ordering key: <c>sortText</c> when present, otherwise the label.</summary>
	private static string GetSortKey(Protocol.CompletionItemPayload itemPayload) =>
		string.IsNullOrWhiteSpace(itemPayload.SortText) ? itemPayload.Label ?? string.Empty : itemPayload.SortText;
}
