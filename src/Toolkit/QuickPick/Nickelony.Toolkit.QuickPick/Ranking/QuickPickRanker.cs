using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.QuickPick;

/// <summary>
/// Turns the items a provider returned into the rows of the list: it filters, ranks, groups and highlights them.
/// </summary>
/// <remarks>
/// <para>
/// The filter mode of the provider
/// decides the filter and the order. A query keeps the items it matches and ranks them by kind, then score;
/// the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickGuide.md#filtering-and-ranking">guide</see>
/// lists the order of equal scores. An empty query keeps the order of the provider, except that a provider
/// with a recent group lists its recently accepted items first, in the order of use, under that group.
/// A group is listed by its order, and groups of equal order by the position of their first item.
/// </para>
/// <para>
/// The ranker holds no state and reads only its arguments, so it runs on any thread.
/// It checks the token between candidates. It sorts only the best candidates that can reach a row and builds
/// the highlight ranges of the listed rows alone.
/// </para>
/// </remarks>
internal static class QuickPickRanker
{
	private static readonly FuzzyCandidateComparer<Candidate> s_scoreComparer = new(
		select: static candidate => candidate.ToFuzzyCandidate(),
		tiebreak: Comparer<Candidate>.Create(static (left, right) => left.RecentRank.CompareTo(right.RecentRank))
	);

	/// <summary>Builds the rows for one query.</summary>
	/// <param name="filterMode">How the provider that returned the items asked its items to be filtered.</param>
	/// <param name="recentGroup">
	/// The group of the recent items of that provider, or <see langword="null"/> when it keeps none.
	/// </param>
	/// <param name="items">The items the provider returned; a <see langword="null"/> entry is skipped.</param>
	/// <param name="query">The text typed after the prefix of the provider.</param>
	/// <param name="recentKeys">The keys of the recently accepted items of the provider, the latest first.</param>
	/// <param name="maxItemCount">The largest number of items to list.</param>
	/// <param name="createMatcher">
	/// Creates the matcher of a query for the scored modes, or <see langword="null"/> for a <see cref="FuzzyMatcher"/>.
	/// </param>
	/// <param name="cancellationToken">A token that stops the ranking between two candidates.</param>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="createMatcher"/> returned <see langword="null"/>.
	/// </exception>
	internal static IReadOnlyList<QuickPickRow> Rank(
		QuickPickFilterMode filterMode,
		QuickPickGroup? recentGroup,
		IReadOnlyList<QuickPickItem> items,
		string query,
		IReadOnlyList<string> recentKeys,
		int maxItemCount,
		Func<string, FuzzyMatchMode, IFuzzyMatcher>? createMatcher = null,
		CancellationToken cancellationToken = default
	)
	{
		Dictionary<string, int> recentRanks = RankRecentKeys(recentGroup is null ? [] : recentKeys);
		bool listsRecentFirst = false;

		IFuzzyMatcher? matcher = null;

		List<Candidate> candidates = filterMode switch
		{
			QuickPickFilterMode.None => Unfiltered(items, recentRanks, cancellationToken),
			QuickPickFilterMode.Words => FilterByWords(items, query, recentRanks, cancellationToken, out listsRecentFirst),

			_ => FilterByScore(
				filterMode,
				items,
				query,
				recentRanks,
				maxItemCount,
				createMatcher,
				cancellationToken,
				out matcher,
				out listsRecentFirst
			),
		};

		if (recentGroup is not null && listsRecentFirst)
			AssignRecentGroup(candidates, recentGroup);

		return BuildRows(GroupByOrder(candidates, maxItemCount), maxItemCount, matcher);
	}

	private static Dictionary<string, int> RankRecentKeys(IReadOnlyList<string> recentKeys)
	{
		Dictionary<string, int> ranks = new(recentKeys.Count, StringComparer.Ordinal);

		for (int index = 0; index < recentKeys.Count; index++)
			ranks.TryAdd(recentKeys[index], index);

		return ranks;
	}

	private static List<Candidate> Unfiltered(
		IReadOnlyList<QuickPickItem> items,
		Dictionary<string, int> recentRanks,
		CancellationToken cancellationToken
	)
	{
		List<Candidate> candidates = new(items.Count);

		for (int index = 0; index < items.Count; index++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (items[index] is { } item)
				candidates.Add(new Candidate(item, Score: 0, RecentRank: RecentRankOf(item, recentRanks), index));
		}

		return candidates;
	}

	// The latest use of the item counts, whichever key it was recorded under.
	private static int RecentRankOf(QuickPickItem item, Dictionary<string, int> recentRanks)
	{
		int best = recentRanks.TryGetValue(item.Key, out int rank) ? rank : int.MaxValue;

		foreach (string formerKey in item.FormerKeys)
		{
			if (recentRanks.TryGetValue(formerKey, out int formerRank) && formerRank < best)
				best = formerRank;
		}

		return best;
	}

	// The words of the command palette keep the order of the provider, filter by prefix, word starts and substring, and put the recent items first.
	private static List<Candidate> FilterByWords(
		IReadOnlyList<QuickPickItem> items,
		string query,
		Dictionary<string, int> recentRanks,
		CancellationToken cancellationToken,
		out bool listsRecentFirst
	)
	{
		string[] words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		List<Candidate> candidates = new(items.Count);

		// The command palette keeps the recent items first whatever the user types.
		listsRecentFirst = true;

		for (int index = 0; index < items.Count; index++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (items[index] is not { } item)
				continue;

			QuickPickItem shown = item;

			if (words.Length > 0)
			{
				if (!TryMatchEveryWord(words, item, out IReadOnlyList<MatchRange> labelRanges, out IReadOnlyList<MatchRange> descriptionRanges))
					continue;

				shown = item with { LabelHighlights = labelRanges, DescriptionHighlights = descriptionRanges };
			}

			candidates.Add(new Candidate(Item: shown, Score: 0, RecentRank: RecentRankOf(item, recentRanks), index));
		}

		candidates.Sort(CompareByRecencyThenOrder);

		return candidates;
	}

	// Every word of the query matches the label or else the description or else a search alias, wherever the words stand, so the order of the words is free.
	private static bool TryMatchEveryWord(
		string[] words,
		QuickPickItem item,
		out IReadOnlyList<MatchRange> labelRanges,
		out IReadOnlyList<MatchRange> descriptionRanges
	)
	{
		// A range list is allocated only once a word matches into it, so an item no word matches allocates none.
		List<MatchRange>? inLabel = null;
		List<MatchRange>? inDescription = null;

		foreach (string word in words)
		{
			if (WordMatcher.TryMatch(word, item.Label, out IReadOnlyList<MatchRange> labelMatch))
			{
				(inLabel ??= []).AddRange(labelMatch);
			}
			else if (
				!string.IsNullOrEmpty(item.Description)
				&& WordMatcher.TryMatch(word, item.Description, out IReadOnlyList<MatchRange> descriptionMatch)
			)
			{
				(inDescription ??= []).AddRange(descriptionMatch);
			}
			else if (!MatchesAlias(word, item.SearchAliases))
			{
				labelRanges = [];
				descriptionRanges = [];

				return false;
			}
		}

		labelRanges = inLabel is null ? Array.Empty<MatchRange>() : MergeRanges(inLabel);
		descriptionRanges = inDescription is null ? Array.Empty<MatchRange>() : MergeRanges(inDescription);

		return true;
	}

	private static bool MatchesAlias(string word, IReadOnlyList<string> aliases)
	{
		foreach (string alias in aliases)
		{
			if (WordMatcher.TryMatch(word, alias, out _))
				return true;
		}

		return false;
	}

	// The ranges of several words, ascending, with the overlapping and touching ones joined.
	private static List<MatchRange> MergeRanges(List<MatchRange> ranges)
	{
		ranges.Sort(static (left, right) => left.Offset.CompareTo(right.Offset));

		List<MatchRange> merged = [];

		foreach (MatchRange range in ranges)
		{
			if (merged.Count > 0 && range.Offset <= merged[^1].EndOffset)
			{
				MatchRange last = merged[^1];
				merged[^1] = new MatchRange(last.Offset, Math.Max(last.EndOffset, range.EndOffset) - last.Offset);
			}
			else
			{
				merged.Add(range);
			}
		}

		return merged;
	}

	private static List<Candidate> FilterByScore(
		QuickPickFilterMode filterMode,
		IReadOnlyList<QuickPickItem> items,
		string query,
		Dictionary<string, int> recentRanks,
		int maxItemCount,
		Func<string, FuzzyMatchMode, IFuzzyMatcher>? createMatcher,
		CancellationToken cancellationToken,
		out IFuzzyMatcher matcher,
		out bool listsRecentFirst
	)
	{
		FuzzyMatchMode mode = filterMode == QuickPickFilterMode.Path ? FuzzyMatchMode.Path : FuzzyMatchMode.Text;

		matcher = createMatcher is null
			? new FuzzyMatcher(query, mode)
			: createMatcher(query, mode) ?? throw new InvalidOperationException("The matcher factory returned null.");

		// A query lets recency break a tie only; an empty query lists the recent items first.
		listsRecentFirst = matcher.IsEmpty;

		if (matcher.IsEmpty)
		{
			List<Candidate> all = Unfiltered(items, recentRanks, cancellationToken);

			all.Sort(CompareByRecencyThenOrder);

			return all;
		}

		bool keepsAll = filterMode == QuickPickFilterMode.RankOnly;
		var best = new BestOfEachGroup(maxItemCount);

		for (int index = 0; index < items.Count; index++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (items[index] is not { } item)
				continue;

			int score = matcher.Score(label: item.Label, description: item.Description, out FuzzyMatchKind kind, out FuzzyMatchExtent extent);

			if (score > 0 || keepsAll)
				best.Add(new Candidate(item, score, RecentRank: RecentRankOf(item, recentRanks), index) { Kind = kind, Extent = extent });
		}

		var contenders = best.ToList();

		contenders.Sort(CompareByScore);

		return contenders;
	}

	private static int CompareByRecencyThenOrder(Candidate left, Candidate right)
	{
		int byRecency = left.RecentRank.CompareTo(right.RecentRank);
		return byRecency != 0 ? byRecency : left.Index.CompareTo(right.Index);
	}

	// The kind of the match decides first, because a score alone lets a long match of a description outscore a match of a label.
	// The comparer applies the order of VS Code's scorer, with the recency of an item breaking a tie in the score first.
	private static int CompareByScore(Candidate left, Candidate right)
	{
		// Items the query does not match, which a rank-only mode keeps, stay in the order of the provider.
		if (left.Score == 0 && right.Score == 0)
			return left.Index.CompareTo(right.Index);

		int byScore = s_scoreComparer.Compare(left, right);
		return byScore != 0 ? byScore : left.Index.CompareTo(right.Index);
	}

	private static void AssignRecentGroup(List<Candidate> candidates, QuickPickGroup recentGroup)
	{
		for (int index = 0; index < candidates.Count; index++)
		{
			Candidate candidate = candidates[index];

			if (candidate.RecentRank != int.MaxValue)
				candidates[index] = candidate with { Item = candidate.Item with { Group = recentGroup } };
		}
	}

	// Groups are listed by their order and then by the position of their first item; the items that belong to no group form one run of order 0.
	private static List<List<Candidate>> GroupByOrder(List<Candidate> candidates, int maxItemCount)
	{
		List<(int Order, List<Candidate> Run)> runs = [];
		Dictionary<string, List<Candidate>> byGroupId = new(StringComparer.Ordinal);
		List<Candidate>? ungrouped = null;

		foreach (Candidate candidate in candidates)
		{
			List<Candidate> run;

			if (candidate.Item.Group is { } group)
			{
				if (!byGroupId.TryGetValue(group.Id, out run!))
				{
					run = [];

					byGroupId.Add(group.Id, run);
					runs.Add((group.Order, run));
				}
			}
			else
			{
				if (ungrouped is null)
				{
					ungrouped = [];
					runs.Add((Order: 0, ungrouped));
				}

				run = ungrouped;
			}

			// The candidates arrive in list order, so the first maxItemCount of a run are the only ones its rows can show.
			if (run.Count < maxItemCount)
				run.Add(candidate);
		}

		return [.. runs.OrderBy(entry => entry.Order).Select(entry => entry.Run)];
	}

	// The item of a candidate that the query matched, with the characters to highlight; the matcher builds them once for the row.
	private static QuickPickItem Highlighted(Candidate candidate, IFuzzyMatcher? matcher)
	{
		if (matcher is null || candidate.Score == 0 || !matcher.TryMatch(candidate.Item.Label, candidate.Item.Description, out FuzzyMatch match))
			return candidate.Item;

		return candidate.Item with
		{
			LabelHighlights = match.LabelRanges,
			DescriptionHighlights = match.DescriptionRanges,
		};
	}

	// Only the rows that reach the list get their highlight ranges, because the matcher builds them with an allocation for each row.
	private static List<QuickPickRow> BuildRows(List<List<Candidate>> groups, int maxItemCount, IFuzzyMatcher? matcher)
	{
		List<QuickPickRow> rows = [];
		int remaining = maxItemCount;

		foreach (List<Candidate> run in groups)
		{
			if (remaining <= 0)
				break;

			int count = Math.Min(run.Count, remaining);
			remaining -= count;

			if (run[0].Item.Group is { Label: { } label } group)
				rows.Add(QuickPickRow.ForSeparator(group.ShowsCount ? $"{label} ({count})" : label));

			for (int index = 0; index < count; index++)
				rows.Add(QuickPickRow.ForItem(Highlighted(run[index], matcher)));
		}

		return rows;
	}

	// Keeps the best maxItemCount candidates of each group as they arrive. The list takes its rows group after group and caps the total, so a
	// candidate beyond the cap of its own group never reaches a row, and the best candidate of every group stays, which fixes the order of the
	// groups. The memory is bounded by maxItemCount times the groups, whatever the number of items.
	private sealed class BestOfEachGroup(int capacity)
	{
		private readonly Dictionary<string, List<Candidate>> _heapsByGroupId = new(StringComparer.Ordinal);
		private readonly List<Candidate> _ungroupedHeap = [];

		internal void Add(Candidate candidate)
		{
			if (candidate.Item.Group is not { } group)
			{
				AddToHeap(_ungroupedHeap, candidate);
				return;
			}

			if (!_heapsByGroupId.TryGetValue(group.Id, out List<Candidate>? heap))
			{
				heap = [];
				_heapsByGroupId.Add(group.Id, heap);
			}

			AddToHeap(heap, candidate);
		}

		internal List<Candidate> ToList()
		{
			List<Candidate> kept = [.. _ungroupedHeap];

			foreach (List<Candidate> heap in _heapsByGroupId.Values)
				kept.AddRange(heap);

			return kept;
		}

		// A heap whose root is the worst of the kept candidates, so a candidate that ranks below the root costs one comparison.
		private void AddToHeap(List<Candidate> heap, Candidate candidate)
		{
			if (capacity <= 0)
				return;

			if (heap.Count < capacity)
			{
				heap.Add(candidate);
				SiftUp(heap, heap.Count - 1);
			}
			else if (CompareByScore(candidate, heap[0]) < 0)
			{
				heap[0] = candidate;
				SiftDown(heap);
			}
		}

		private static void SiftUp(List<Candidate> heap, int index)
		{
			while (index > 0)
			{
				int parent = (index - 1) / 2;

				if (CompareByScore(heap[index], heap[parent]) <= 0)
					return;

				(heap[index], heap[parent]) = (heap[parent], heap[index]);
				index = parent;
			}
		}

		private static void SiftDown(List<Candidate> heap)
		{
			int index = 0;

			while (true)
			{
				int worst = index;
				int left = (2 * index) + 1;
				int right = left + 1;

				if (left < heap.Count && CompareByScore(heap[left], heap[worst]) > 0)
					worst = left;

				if (right < heap.Count && CompareByScore(heap[right], heap[worst]) > 0)
					worst = right;

				if (worst == index)
					return;

				(heap[index], heap[worst]) = (heap[worst], heap[index]);
				index = worst;
			}
		}
	}

	// The extent of the match stands in for its ranges while the candidates compete, so a candidate that does not reach the list never allocates them.
	private readonly record struct Candidate(QuickPickItem Item, int Score, int RecentRank, int Index)
	{
		internal FuzzyMatchKind Kind { get; init; }

		internal FuzzyMatchExtent Extent { get; init; }

		internal FuzzyCandidate ToFuzzyCandidate() => new(label: Item.Label, description: Item.Description, Score, Kind, Extent);
	}
}
