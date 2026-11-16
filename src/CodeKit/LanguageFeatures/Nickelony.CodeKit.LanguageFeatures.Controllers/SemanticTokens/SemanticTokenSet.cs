using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>
/// Holds the semantic tokens of a text at the positions they have now, and moves them with the changes made
/// to the text.
/// </summary>
/// <remarks>
/// <para>
/// A token keeps its type and modifiers while its span follows the changes: a span that a change crosses is dropped,
/// so the set never names text that the change replaced. A token that starts outside the text or covers no character
/// has no span, and a token that reaches past the end of the text ends at the end.
/// </para>
/// <para>
/// The set is not thread-safe; it belongs to the thread that edits the text.
/// </para>
/// </remarks>
public sealed class SemanticTokenSet
{
	// The most disjoint ranges that a comparison reports; a set that differs in more places is reported as the one range that spans them.
	private const int MaxChangedRanges = 256;

	private readonly Entry[] _entries;

	// For each entry, the greatest end offset of the entries up to it, so a lookup stops once no earlier span reaches the offset it asks about.
	private int[] _greatestEnds;

	/// <param name="tokens">The tokens, whose ranges address the text as it is.</param>
	/// <param name="textLength">The length of the text.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tokens"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="textLength"/> is negative.</exception>
	/// <remarks>
	/// Tokens of equal start and length paint in the order of <paramref name="tokens"/>, so the later one is painted
	/// over the earlier one.
	/// </remarks>
	public SemanticTokenSet(IReadOnlyList<SemanticToken> tokens, int textLength)
	{
		ArgumentNullException.ThrowIfNull(tokens);
		ArgumentOutOfRangeException.ThrowIfNegative(textLength);

		_entries = new Entry[tokens.Count];

		for (int order = 0; order < tokens.Count; order++)
		{
			SemanticToken token = tokens[order];

			if (token.Range.Offset >= textLength)
				continue;

			int end = Math.Min(token.Range.EndOffset, textLength);

			if (end > token.Range.Offset)
				_entries[Count++] = new Entry(Start: token.Range.Offset, end, order, token);
		}

		if (!IsSortedByStart())
			Array.Sort(array: _entries, index: 0, length: Count, comparer: EntryStartComparer.Instance);

		_greatestEnds = new int[Count];

		RefreshGreatestEnds();
	}

	/// <summary>A set without a token.</summary>
	public static SemanticTokenSet Empty { get; } = new([], 0);

	/// <summary>The number of tokens that have a span.</summary>
	public int Count { get; private set; }

	/// <summary>Returns the span a token has now.</summary>
	/// <param name="index">
	/// The position of the token among the tokens that have a span, in ascending order of start offset.
	/// </param>
	/// <returns>The range of the token in the text as it is.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="index"/> is negative or not less than <see cref="Count"/>.
	/// </exception>
	public TextRange GetRange(int index)
	{
		if ((uint)index >= (uint)Count)
			throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not the position of a token that has a span.");

		return TextRange.FromBounds(_entries[index].Start, _entries[index].End);
	}

	/// <summary>Returns the token that has a span.</summary>
	/// <param name="index">
	/// The position of the token among the tokens that have a span, in ascending order of start offset.
	/// </param>
	/// <returns>The token, whose own range is the one it was pushed with, not the span it has now.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="index"/> is negative or not less than <see cref="Count"/>.
	/// </exception>
	public SemanticToken GetToken(int index)
	{
		if ((uint)index >= (uint)Count)
			throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not the position of a token that has a span.");

		return _entries[index].Token;
	}

	/// <summary>Returns the tokens at the positions they have now.</summary>
	/// <returns>
	/// A token for each span, in push order. A token whose span did not move is the token that was pushed,
	/// and the others are copies with the range of their span.
	/// </returns>
	internal IReadOnlyList<SemanticToken> ToTokens()
	{
		Entry[] ordered = _entries[..Count];

		Array.Sort(ordered, static (left, right) => left.Order.CompareTo(right.Order));

		var tokens = new SemanticToken[ordered.Length];

		for (int index = 0; index < tokens.Length; index++)
		{
			Entry entry = ordered[index];
			var range = TextRange.FromBounds(entry.Start, entry.End);

			tokens[index] = entry.Token.Range == range ? entry.Token : new SemanticToken(range, entry.Token.Type, entry.Token.Modifiers);
		}

		return tokens;
	}

	/// <summary>Moves the spans through one change of the text.</summary>
	/// <param name="change">The change, whose offset addresses the text as the set describes it.</param>
	/// <remarks>
	/// A span that the change crosses is dropped and leaves <see cref="Count"/>. Changes apply one at a time
	/// in the order the text made them.
	/// </remarks>
	public void Apply(TextChange change)
	{
		int kept = 0;

		for (int index = 0; index < Count; index++)
		{
			Entry entry = _entries[index];

			int start = entry.Start;
			int end = entry.End;

			if (SemanticTokenMapper.TryMap(ref start, ref end, change))
				_entries[kept++] = entry with { Start = start, End = end };
		}

		Array.Clear(_entries, kept, Count - kept);

		Count = kept;

		RefreshGreatestEnds();
	}

	/// <summary>Collects the tokens whose span shares a character with a range.</summary>
	/// <param name="range">The range, which a text line is.</param>
	/// <param name="indexes">
	/// Receives the positions of the tokens in paint order: ascending start offset, then length, then push order.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="indexes"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A token that spans several lines is collected for each of them. The call clears
	/// <paramref name="indexes"/> first.
	/// </remarks>
	public void CollectOverlapping(TextRange range, List<int> indexes)
	{
		ArgumentNullException.ThrowIfNull(indexes);

		indexes.Clear();

		if (Count == 0 || range.IsEmpty)
			return;

		// The first entry that starts at or after the end of the range; the entries before it that still reach into the range overlap it.
		int low = 0;
		int high = Count;

		while (low < high)
		{
			int middle = low + ((high - low) >> 1);

			if (_entries[middle].Start < range.EndOffset)
				low = middle + 1;
			else
				high = middle;
		}

		for (int index = low - 1; index >= 0 && _greatestEnds[index] > range.Offset; index--)
		{
			if (_entries[index].End > range.Offset)
				indexes.Add(index);
		}

		if (indexes.Count < 2)
			return;

		indexes.Reverse();

		if (!IsInPaintOrder(indexes))
			indexes.Sort(ComparePaintOrder);
	}

	/// <summary>Finds the ranges in which this set paints differently from another one.</summary>
	/// <param name="previous">The set that is shown now, or <see langword="null"/> when nothing is.</param>
	/// <returns>
	/// The ranges, in ascending order and apart from one another, that hold a token which one set
	/// has and the other lacks, or has with another type or other modifiers. A comparison that finds more than 256
	/// ranges reports the one range that spans them.
	/// </returns>
	/// <remarks>
	/// Both sets must describe the same text. The tokens match in paint order, so two tokens that paint in the opposite
	/// order differ even when each is in both sets.
	/// </remarks>
	public IReadOnlyList<TextRange> FindChangedRanges(SemanticTokenSet? previous)
	{
		SemanticTokenSet shown = previous ?? Empty;

		int[] mine = GetPaintOrder();
		int[] theirs = shown.GetPaintOrder();

		List<TextRange> ranges = [];

		int left = 0;
		int right = 0;

		while (left < mine.Length && right < theirs.Length)
		{
			Entry mineEntry = _entries[mine[left]];
			Entry theirEntry = shown._entries[theirs[right]];

			int order = CompareStartThenLength(mineEntry, theirEntry);

			if (order == 0 && HaveSameKind(mineEntry.Token, theirEntry.Token))
			{
				left++;
				right++;

				continue;
			}

			if (order <= 0)
			{
				ranges.Add(TextRange.FromBounds(mineEntry.Start, mineEntry.End));
				left++;
			}

			if (order >= 0)
			{
				ranges.Add(TextRange.FromBounds(theirEntry.Start, theirEntry.End));
				right++;
			}
		}

		for (; left < mine.Length; left++)
			ranges.Add(TextRange.FromBounds(_entries[mine[left]].Start, _entries[mine[left]].End));

		for (; right < theirs.Length; right++)
			ranges.Add(TextRange.FromBounds(shown._entries[theirs[right]].Start, shown._entries[theirs[right]].End));

		return Merge(ranges);
	}

	private static List<TextRange> Merge(List<TextRange> ranges)
	{
		if (ranges.Count < 2)
			return ranges;

		ranges.Sort(static (left, right) => left.Offset.CompareTo(right.Offset));

		List<TextRange> merged = [ranges[0]];

		for (int index = 1; index < ranges.Count; index++)
		{
			TextRange last = merged[^1];
			TextRange next = ranges[index];

			if (next.Offset <= last.EndOffset)
				merged[^1] = TextRange.FromBounds(last.Offset, Math.Max(last.EndOffset, next.EndOffset));
			else
				merged.Add(next);
		}

		return merged.Count <= MaxChangedRanges ? merged : [TextRange.FromBounds(merged[0].Offset, merged[^1].EndOffset)];
	}

	private static bool HaveSameKind(SemanticToken left, SemanticToken right)
	{
		if (!string.Equals(left.Type, right.Type, StringComparison.Ordinal) || left.Modifiers.Count != right.Modifiers.Count)
			return false;

		for (int index = 0; index < left.Modifiers.Count; index++)
		{
			if (!string.Equals(left.Modifiers[index], right.Modifiers[index], StringComparison.Ordinal))
				return false;
		}

		return true;
	}

	private static int CompareStartThenLength(Entry left, Entry right)
	{
		int byStart = left.Start.CompareTo(right.Start);
		return byStart != 0 ? byStart : (left.End - left.Start).CompareTo(right.End - right.Start);
	}

	private bool IsSortedByStart()
	{
		for (int index = 1; index < Count; index++)
		{
			if (_entries[index - 1].Start > _entries[index].Start)
				return false;
		}

		return true;
	}

	private int ComparePaintOrder(int left, int right)
	{
		int byRange = CompareStartThenLength(_entries[left], _entries[right]);
		return byRange != 0 ? byRange : _entries[left].Order.CompareTo(_entries[right].Order);
	}

	private bool IsInPaintOrder(IReadOnlyList<int> indexes)
	{
		for (int index = 1; index < indexes.Count; index++)
		{
			if (ComparePaintOrder(indexes[index - 1], indexes[index]) > 0)
				return false;
		}

		return true;
	}

	private int[] GetPaintOrder()
	{
		int[] order = new int[Count];

		for (int index = 0; index < order.Length; index++)
			order[index] = index;

		if (!IsInPaintOrder(order))
			Array.Sort(order, ComparePaintOrder);

		return order;
	}

	private void RefreshGreatestEnds()
	{
		if (_greatestEnds.Length != Count)
			_greatestEnds = new int[Count];

		int greatest = 0;

		for (int index = 0; index < Count; index++)
		{
			greatest = Math.Max(greatest, _entries[index].End);
			_greatestEnds[index] = greatest;
		}
	}

	private readonly record struct Entry(int Start, int End, int Order, SemanticToken Token);

	private sealed class EntryStartComparer : IComparer<Entry>
	{
		internal static EntryStartComparer Instance { get; } = new();

		public int Compare(Entry left, Entry right)
		{
			int byStart = left.Start.CompareTo(right.Start);
			return byStart != 0 ? byStart : left.Order.CompareTo(right.Order);
		}
	}
}
