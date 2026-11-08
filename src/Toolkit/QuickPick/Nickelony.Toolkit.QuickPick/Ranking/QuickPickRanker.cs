using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.QuickPick;

/// <summary>Turns the items a provider returned into the rows of the list: it filters, ranks, groups and highlights them.</summary>
/// <remarks>
/// <para>
/// The filter mode of the provider decides the filter and the order. A query keeps the items it matches and ranks them by kind, then score;
/// the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickGuide.md#filtering-and-ranking">guide</see>
/// lists the order of equal scores. An empty query keeps the order of the provider, except that a provider with a recent group lists its recently
/// accepted items first, in the order of use, under that group. A group is listed by its order, and groups of equal order by the position
/// of their first item.
/// </para>
/// <para>
/// The ranker holds no state and reads only its arguments, so it runs on any thread. It checks the token between candidates. It sorts only the best
/// candidates that can reach a row and builds the highlight ranges of the listed rows alone.
/// </para>
/// </remarks>
internal static class QuickPickRanker
{
	/// <summary>Builds the rows for one query.</summary>
	/// <param name="filterMode">How the provider that returned the items asked its items to be filtered.</param>
	/// <param name="recentGroup">The group of the recent items of that provider, or <see langword="null"/> when it keeps none.</param>
	/// <param name="items">The items the provider returned; a <see langword="null"/> entry is skipped.</param>
	/// <param name="query">The text typed after the prefix of the provider.</param>
	/// <param name="recentKeys">The keys of the recently accepted items of the provider, the latest first.</param>
	/// <param name="maxItemCount">The largest number of items to list.</param>
	/// <param name="cancellationToken">A token that stops the ranking between two candidates.</param>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	internal static IReadOnlyList<QuickPickRow> Rank(
		QuickPickFilterMode filterMode,
		QuickPickGroup? recentGroup,
		IReadOnlyList<QuickPickItem> items,
		string query,
		IReadOnlyList<string> recentKeys,
		int maxItemCount,
		CancellationToken cancellationToken = default
	)
	{
		Dictionary<string, int> recentRanks = RankRecentKeys(recentGroup is null ? [] : recentKeys);
		bool listsRecentFirst = false;

		FuzzyMatcher? matcher = null;

		List<Candidate> candidates = filterMode switch
		{
			QuickPickFilterMode.None => Unfiltered(items, recentRanks, cancellationToken),
			QuickPickFilterMode.Words => FilterByWords(items, query, recentRanks, cancellationToken, out listsRecentFirst),
			_ => FilterByScore(filterMode, items, query, recentRanks, maxItemCount, cancellationToken, out matcher, out listsRecentFirst),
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

	private static int RecentRankOf(QuickPickItem item, Dictionary<string, int> recentRanks) =>
		recentRanks.TryGetValue(item.Key, out int rank) ? rank : int.MaxValue;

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

	// Every word of the query matches the label or else the description, wherever the words stand, so the order of the words is free.
	private static bool TryMatchEveryWord(
		string[] words,
		QuickPickItem item,
		out IReadOnlyList<MatchRange> labelRanges,
		out IReadOnlyList<MatchRange> descriptionRanges
	)
	{
		List<MatchRange> inLabel = [];
		List<MatchRange> inDescription = [];

		foreach (string word in words)
		{
			if (WordMatcher.TryMatch(word, item.Label, out IReadOnlyList<MatchRange> labelMatch))
			{
				inLabel.AddRange(labelMatch);
			}
			else if (
				!string.IsNullOrEmpty(item.Description)
				&& WordMatcher.TryMatch(word, item.Description, out IReadOnlyList<MatchRange> descriptionMatch)
			)
			{
				inDescription.AddRange(descriptionMatch);
			}
			else
			{
				labelRanges = [];
				descriptionRanges = [];

				return false;
			}
		}

		labelRanges = MergeRanges(inLabel);
		descriptionRanges = MergeRanges(inDescription);

		return true;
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
		CancellationToken cancellationToken,
		out FuzzyMatcher matcher,
		out bool listsRecentFirst
	)
	{
		matcher = new FuzzyMatcher(query, filterMode == QuickPickFilterMode.Path ? FuzzyMatchMode.Path : FuzzyMatchMode.Text);

		// A query lets recency break a tie only; an empty query lists the recent items first.
		listsRecentFirst = matcher.IsEmpty;

		if (matcher.IsEmpty)
		{
			List<Candidate> all = Unfiltered(items, recentRanks, cancellationToken);

			all.Sort(CompareByRecencyThenOrder);

			return all;
		}

		bool keepsAll = filterMode == QuickPickFilterMode.RankOnly;
		List<Candidate> candidates = new(items.Count);

		for (int index = 0; index < items.Count; index++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (items[index] is not { } item)
				continue;

			int score = matcher.Score(label: item.Label, description: item.Description, out FuzzyMatchKind kind, out FuzzyMatchExtent extent);

			if (score > 0 || keepsAll)
				candidates.Add(new Candidate(item, score, RecentRank: RecentRankOf(item, recentRanks), index) { Kind = kind, Extent = extent });
		}

		List<Candidate> contenders = KeepBestOfEachGroup(candidates, maxItemCount, cancellationToken);

		contenders.Sort(CompareByScore);

		return contenders;
	}

	private static int CompareByRecencyThenOrder(Candidate left, Candidate right)
	{
		int byRecency = left.RecentRank.CompareTo(right.RecentRank);
		return byRecency != 0 ? byRecency : left.Index.CompareTo(right.Index);
	}

	// The kind of the match decides first, because a score alone lets a long match of a description outscore a match of a label.
	// Within a kind, the order is that of VS Code's scorer, with the recency of an item breaking a tie in the score first.
	private static int CompareByScore(Candidate left, Candidate right)
	{
		if (left.Kind != right.Kind)
			return right.Kind.CompareTo(left.Kind);

		if (left.Score != right.Score)
			return right.Score.CompareTo(left.Score);

		// Items the query does not match, which a rank-only mode keeps, stay in the order of the provider.
		if (left.Score == 0)
			return left.Index.CompareTo(right.Index);

		int byRecency = left.RecentRank.CompareTo(right.RecentRank);

		if (byRecency != 0)
			return byRecency;

		if (left.Kind >= FuzzyMatchKind.Label)
		{
			if (left.Kind == FuzzyMatchKind.Label)
			{
				int byCompactness = CompareByMatchLength(left.LabelSpan, right.LabelSpan);

				if (byCompactness != 0)
					return byCompactness;
			}

			int byLabelLength = left.Item.Label.Length.CompareTo(right.Item.Label.Length);

			if (byLabelLength != 0)
				return byLabelLength;
		}

		bool leftMatchesLabel = left.LabelSpan.Length > 0;
		bool rightMatchesLabel = right.LabelSpan.Length > 0;

		if (leftMatchesLabel != rightMatchesLabel)
			return leftMatchesLabel ? -1 : 1;

		int leftDistance = MatchDistance(left);
		int rightDistance = MatchDistance(right);

		if (leftDistance != 0 && rightDistance != 0 && leftDistance != rightDistance)
			return leftDistance.CompareTo(rightDistance);

		int byTextLength = TextLength(left.Item).CompareTo(TextLength(right.Item));

		if (byTextLength != 0)
			return byTextLength;

		int byLabel = string.Compare(left.Item.Label, right.Item.Label, StringComparison.OrdinalIgnoreCase);

		return byLabel != 0 ? byLabel : left.Index.CompareTo(right.Index);
	}

	private static int TextLength(QuickPickItem item) => item.Label.Length + (item.Description?.Length ?? 0);

	// The span from the first to the last matched character of the label: a shorter span is a more compact match.
	private static int CompareByMatchLength(MatchRange left, MatchRange right)
	{
		if (left.Length == 0 && right.Length == 0)
			return 0;

		if (right.Length == 0)
			return -1;

		if (left.Length == 0)
			return 1;

		return left.Length.CompareTo(right.Length);
	}

	// How far apart the first and the last matched characters are across the description and the label.
	private static int MatchDistance(Candidate candidate)
	{
		MatchRange label = candidate.LabelSpan;
		MatchRange description = candidate.DescriptionSpan;

		int start = -1;
		int end = -1;

		if (description.Length > 0)
			start = description.Offset;
		else if (label.Length > 0)
			start = label.Offset;

		if (label.Length > 0)
		{
			end = label.EndOffset;

			if (description.Length > 0 && candidate.Item.Description is { } text)
				end += text.Length;
		}
		else if (description.Length > 0)
		{
			end = description.EndOffset;
		}

		return end - start;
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

	// Keeps the maxItemCount best candidates of each group. The list takes its rows group after group and caps the total, so a candidate beyond
	// the cap of its own group never reaches a row, and the best candidate of every group stays, which fixes the order of the groups.
	private static List<Candidate> KeepBestOfEachGroup(List<Candidate> candidates, int maxItemCount, CancellationToken cancellationToken)
	{
		if (candidates.Count <= maxItemCount)
			return candidates;

		if (!candidates.Exists(static candidate => candidate.Item.Group is not null))
			return [.. KeepBest(candidates, maxItemCount, cancellationToken)];

		Dictionary<string, List<Candidate>> byGroupId = new(StringComparer.Ordinal);
		List<Candidate> ungrouped = [];

		foreach (Candidate candidate in candidates)
		{
			if (candidate.Item.Group is not { } group)
				ungrouped.Add(candidate);
			else if (byGroupId.TryGetValue(group.Id, out List<Candidate>? run))
				run.Add(candidate);
			else
				byGroupId.Add(group.Id, [candidate]);
		}

		List<Candidate> kept = new(Math.Min(candidates.Count, maxItemCount * (byGroupId.Count + 1)));

		kept.AddRange(KeepBest(ungrouped, maxItemCount, cancellationToken));

		foreach (List<Candidate> run in byGroupId.Values)
			kept.AddRange(KeepBest(run, maxItemCount, cancellationToken));

		return kept;
	}

	// Selects the count best candidates with a heap whose root is the worst of them, so a candidate that ranks below the root costs one comparison.
	private static IEnumerable<Candidate> KeepBest(List<Candidate> candidates, int count, CancellationToken cancellationToken)
	{
		if (candidates.Count <= count)
			return candidates;

		Candidate[] heap = new Candidate[count];
		int size = 0;

		foreach (Candidate candidate in candidates)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (size < count)
			{
				heap[size] = candidate;
				SiftUp(heap, size++);
			}
			else if (CompareByScore(candidate, heap[0]) < 0)
			{
				heap[0] = candidate;
				SiftDown(heap, size);
			}
		}

		return heap;
	}

	private static void SiftUp(Candidate[] heap, int index)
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

	private static void SiftDown(Candidate[] heap, int size)
	{
		int index = 0;

		while (true)
		{
			int worst = index;
			int left = (2 * index) + 1;
			int right = left + 1;

			if (left < size && CompareByScore(heap[left], heap[worst]) > 0)
				worst = left;

			if (right < size && CompareByScore(heap[right], heap[worst]) > 0)
				worst = right;

			if (worst == index)
				return;

			(heap[index], heap[worst]) = (heap[worst], heap[index]);
			index = worst;
		}
	}

	// The item of a candidate that the query matched, with the characters to highlight; the matcher builds them once for the row.
	private static QuickPickItem Highlighted(Candidate candidate, FuzzyMatcher? matcher)
	{
		if (matcher is null || candidate.Score == 0 || !matcher.TryMatch(candidate.Item.Label, candidate.Item.Description, out FuzzyMatch match))
			return candidate.Item;

		return candidate.Item with { LabelHighlights = match.LabelRanges, DescriptionHighlights = match.DescriptionRanges };
	}

	// Only the rows that reach the list get their highlight ranges, because the matcher builds them with an allocation for each row.
	private static List<QuickPickRow> BuildRows(List<List<Candidate>> groups, int maxItemCount, FuzzyMatcher? matcher)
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

	// The extent of the match stands in for its ranges while the candidates compete, so a candidate that does not reach the list never allocates them.
	private readonly record struct Candidate(QuickPickItem Item, int Score, int RecentRank, int Index)
	{
		internal FuzzyMatchKind Kind { get; init; }

		internal FuzzyMatchExtent Extent { get; init; }

		internal MatchRange LabelSpan => Extent.Label;

		internal MatchRange DescriptionSpan => Extent.Description;
	}
}
