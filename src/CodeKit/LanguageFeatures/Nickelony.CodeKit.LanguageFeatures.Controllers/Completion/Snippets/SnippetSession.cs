using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>
/// Tracks the tabstops of one inserted snippet through the edits of the document, so a binding can step
/// through and mirror them.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>The session holds every occurrence of every tabstop as a range of the document.</description>
/// </item>
/// <item>
/// <description>
/// The ranges follow edits. An edit inside an occurrence grows it and every occurrence
/// that holds it. Text typed at the edge of the occurrence that owns the edit stays inside that occurrence,
/// and a tabstop that touches another never takes the text typed in its neighbor.
/// </description>
/// </item>
/// <item>
/// <description>
/// A tabstop whose text an edit replaces together with the text around it is dropped. An edit that cuts across the edge
/// of a tabstop, or replaces the whole snippet, ends the session.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="MoveNext"/> and <see cref="MovePrevious"/> visit the tabstops by ascending index,
/// as the LSP orders them. The tabstop after the last one is the final tabstop, which ends the session.
/// </description>
/// </item>
/// <item>
/// <description>
/// The occurrences of one index mirror each other. <see cref="HandleTextChanged"/> returns the edits that copy the occurrence
/// an edit touched into the others, and the session already counts them as applied.
/// </description>
/// </item>
/// </list>
/// <para>
/// A session belongs to one document and one thread. The class names no editor engine, so a binding drives
/// it from the events of its editor.
/// </para>
/// </remarks>
public sealed class SnippetSession
{
	private readonly List<TabstopRange> _occurrences;
	private readonly TabstopRange _final;

	private int _rangeStart;
	private int _rangeEnd;

	// The index of the tabstop that is current, or -1 while none is.
	private int _active = -1;

	private SnippetSession(List<TabstopRange> occurrences, TabstopRange final, string text)
	{
		_occurrences = occurrences;
		_final = final;
		_rangeEnd = text.Length;

		Text = text;
	}

	/// <summary>
	/// The text that the snippet inserts: the expansion's text, with every occurrence of a tabstop holding the text
	/// that names it.
	/// </summary>
	public string Text { get; private set; }

	/// <summary>Whether the session has ended, which no member undoes.</summary>
	public bool IsEnded { get; private set; }

	/// <summary>The range of the inserted text as the document holds it now.</summary>
	public TextRange Range => TextRange.FromBounds(_rangeStart, _rangeEnd);

	/// <summary>
	/// The range of the final tabstop, which is empty at the end of the text when the snippet names none.
	/// </summary>
	public TextRange FinalRange => _final.Range;

	/// <summary>The index of the current tabstop, or <see langword="null"/> while none is current.</summary>
	public int? ActiveIndex => _active > 0 ? _active : null;

	/// <summary>
	/// The occurrences of the numbered tabstops that remain, in text order, with the ranges they hold now.
	/// </summary>
	/// <remarks>
	/// A tabstop whose text an edit replaced along with its surroundings is not listed, so a binding that draws
	/// the tabstops draws this list.
	/// </remarks>
	public IReadOnlyList<SnippetPlaceholder> Placeholders
	{
		get
		{
			var placeholders = new List<SnippetPlaceholder>(_occurrences.Count);

			foreach (TabstopRange occurrence in _occurrences)
			{
				if (occurrence.IsAlive && occurrence.Index > 0)
					placeholders.Add(new SnippetPlaceholder(occurrence.Index, occurrence.Range, occurrence.Choices));
			}

			return placeholders;
		}
	}

	/// <summary>Creates the session of an inserted snippet.</summary>
	/// <param name="expansion">The expansion of the snippet.</param>
	/// <param name="startOffset">The offset of the document where the snippet's <see cref="Text"/> is inserted.</param>
	/// <returns>
	/// The session, or <see langword="null"/> when the expansion has no tabstop
	/// besides the final one, or holds a placeholder that lies outside its text or overlaps another without holding it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// The text or the placeholders of <paramref name="expansion"/> are <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="startOffset"/> is negative.</exception>
	/// <remarks>
	/// The occurrences of a tabstop copy the text of the first occurrence that has text,
	/// so <see cref="Text"/> is the text to insert, and it differs from the text of the expansion when a repeat
	/// of a tabstop has none. The caller inserts <see cref="Text"/> at <paramref name="startOffset"/> and drives
	/// the session from then on.
	/// </remarks>
	public static SnippetSession? Create(SnippetExpansion expansion, int startOffset)
	{
		ArgumentNullException.ThrowIfNull(expansion.Text);
		ArgumentNullException.ThrowIfNull(expansion.Placeholders);

		ArgumentOutOfRangeException.ThrowIfNegative(startOffset);

		string text = expansion.Text;

		if (!expansion.Placeholders.Any(static placeholder => placeholder.Index != 0))
			return null;

		List<TabstopRange> occurrences = [];
		TabstopRange? final = null;

		foreach (SnippetPlaceholder placeholder in expansion.Placeholders)
		{
			if (placeholder.Index < 0 || !placeholder.Range.FitsWithin(text.Length))
				return null;

			// The first final tabstop is where the session ends, and any other one stays plain text, as it is in the expansion.
			if (placeholder.Index == 0 && final is not null)
				continue;

			var occurrence = new TabstopRange(
				index: placeholder.Index,
				start: placeholder.Range.Offset,
				end: placeholder.Range.EndOffset,
				choices: placeholder.Choices
			);

			if (placeholder.Index == 0)
				final = occurrence;

			occurrences.Add(occurrence);
		}

		if (final is null)
		{
			final = new TabstopRange(index: 0, start: text.Length, end: text.Length, choices: null);
			occurrences.Add(final);
		}

		// An occurrence follows the ones that hold it, which the nesting check and the owner of an edit rely on.
		occurrences.Sort(static (left, right) => CompareInTextOrder(left, right));

		if (!AreNestedOrSeparate(occurrences))
			return null;

		for (int index = 0; index < occurrences.Count; index++)
			occurrences[index].Order = index;

		var session = new SnippetSession(occurrences, final, text);

		session.FillMirrors(startOffset);

		return session;
	}

	/// <summary>Makes the next tabstop current, or the final one when none follows.</summary>
	/// <returns>
	/// The range to select: the first occurrence of the tabstop that became current, or the empty
	/// caret range at the end of the final tabstop, after which <see cref="IsEnded"/> is <see langword="true"/>.
	/// A session that has ended returns the final range.
	/// </returns>
	public TextRange MoveNext()
	{
		if (IsEnded)
			return _final.Range;

		int next = int.MaxValue;

		foreach (TabstopRange occurrence in _occurrences)
		{
			if (occurrence.IsAlive && occurrence.Index > _active && occurrence.Index > 0 && occurrence.Index < next)
				next = occurrence.Index;
		}

		if (next == int.MaxValue)
		{
			IsEnded = true;
			return TextRange.FromBounds(_final.End, _final.End);
		}

		_active = next;

		return FirstOccurrenceOf(next).Range;
	}

	/// <summary>Makes the previous tabstop current, or the first one when none precedes the current one.</summary>
	/// <returns>
	/// The first occurrence of the tabstop that became current, or the final range of a session that has ended.
	/// </returns>
	public TextRange MovePrevious()
	{
		if (IsEnded)
			return _final.Range;

		int previous = -1;
		int first = int.MaxValue;

		foreach (TabstopRange occurrence in _occurrences)
		{
			if (!occurrence.IsAlive || occurrence.Index <= 0)
				continue;

			first = Math.Min(first, occurrence.Index);

			if (_active > 0 && occurrence.Index < _active)
				previous = Math.Max(previous, occurrence.Index);
		}

		// With none current, or none before the current one, the first tabstop is the one to show.
		_active = previous < 0 ? first : previous;

		return FirstOccurrenceOf(_active).Range;
	}

	/// <summary>Ends the session at the final tabstop.</summary>
	/// <returns>The offset after the text of the final tabstop, where the caret belongs.</returns>
	public int Finish()
	{
		IsEnded = true;
		return _final.End;
	}

	/// <summary>Ends the session where the caret is.</summary>
	public void End() => IsEnded = true;

	/// <summary>
	/// Reports where the caret is, which ends the session when it left the snippet and follows it to the tabstop
	/// that holds it.
	/// </summary>
	/// <param name="caretOffset">The offset of the caret.</param>
	/// <remarks>
	/// A caret inside the occurrence of the current tabstop leaves it current; a caret inside another tabstop makes
	/// that one current, and a caret in the text between the tabstops changes nothing.
	/// </remarks>
	public void HandleCaretMoved(int caretOffset)
	{
		if (IsEnded)
			return;

		if (caretOffset < _rangeStart || caretOffset > _rangeEnd)
		{
			End();
			return;
		}

		TabstopRange? holder = null;

		foreach (TabstopRange occurrence in _occurrences)
		{
			if (!occurrence.IsAlive || occurrence.Index <= 0 || occurrence.Start > caretOffset || caretOffset > occurrence.End)
				continue;

			// The tabstop that is current stays so, and otherwise the innermost one that holds the caret becomes current.
			if (occurrence.Index == _active)
				return;

			if (holder is null || occurrence.Length < holder.Length)
				holder = occurrence;
		}

		if (holder is not null)
			_active = holder.Index;
	}

	/// <summary>
	/// Moves the occurrences through the changes the document received and returns the edits that keep the repeats
	/// of a tabstop equal.
	/// </summary>
	/// <param name="changes">
	/// The changes in the order they happened, each addressing the text as the ones before it left it.
	/// </param>
	/// <param name="snapshot">The text after the changes.</param>
	/// <returns>
	/// The edits to apply to <paramref name="snapshot"/>, in descending order of their ranges, which the session
	/// already counts as applied. The list is empty when no repeat of a tabstop differs and when the changes ended
	/// the session.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="changes"/> or <paramref name="snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// An edit is owned by the occurrence that holds it: the occurrence of the current tabstop first,
	/// and otherwise the smallest one. The session ends when a change cuts across the edge of an occurrence
	/// or of the snippet, leaves the text shorter than the snippet, or drops the last tabstop. The caller applies
	/// the returned edits as part of the user's edit, and does not report them as changes again.
	/// </remarks>
	public IReadOnlyList<TextIncrementalEdit> HandleTextChanged(IReadOnlyList<TextChange> changes, ITextSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(changes);
		ArgumentNullException.ThrowIfNull(snapshot);

		if (IsEnded)
			return [];

		var touched = new HashSet<TabstopRange>();

		foreach (TextChange change in changes)
		{
			if (
				!TryFollow(
					offset: change.Offset,
					removed: change.RemovedLength,
					inserted: change.InsertedLength,
					owner: null,
					looksUpOwner: true,
					touched
				)
			)
			{
				End();
				return [];
			}
		}

		// A session with no tabstop left to visit has nothing to drive, as when an edit replaced the whole snippet.
		if (_rangeEnd > snapshot.TextLength || !_occurrences.Exists(static occurrence => occurrence.IsAlive && occurrence.Index > 0))
		{
			End();
			return [];
		}

		return Synchronize(range => snapshot.GetText(range.Offset, range.Length), touched);
	}

	// Gives every repeat of a tabstop the text of the occurrence that names it and moves the occurrences to where the text will stand in the document.
	private void FillMirrors(int startOffset)
	{
		var sources = new List<TabstopRange>();

		// The occurrence that holds text names what its repeats hold, and the first one does when none has text.
		foreach (
			IGrouping<int, TabstopRange> group in _occurrences
				.Where(static occurrence => occurrence.Index > 0)
				.GroupBy(static occurrence => occurrence.Index)
		)
		{
			sources.Add(group.FirstOrDefault(static occurrence => occurrence.Length > 0) ?? group.First());
		}

		string text = Text;

		foreach (TextIncrementalEdit edit in Synchronize(range => text.Substring(range.Offset, range.Length), sources))
			text = text.Remove(edit.Range.Offset, edit.Range.Length).Insert(edit.Range.Offset, edit.NewText);

		foreach (TabstopRange occurrence in _occurrences)
		{
			occurrence.Start += startOffset;
			occurrence.End += startOffset;
		}

		Text = text;

		_rangeStart = startOffset;
		_rangeEnd = startOffset + text.Length;
	}

	private TabstopRange FirstOccurrenceOf(int index) => _occurrences.First(occurrence => occurrence.IsAlive && occurrence.Index == index);

	// The occurrences in text order: a range before another one starts, and a range that holds another comes before it.
	private static int CompareInTextOrder(TabstopRange left, TabstopRange right)
	{
		int byStart = left.Start.CompareTo(right.Start);

		if (byStart != 0)
			return byStart;

		int byEnd = right.End.CompareTo(left.End);

		if (byEnd != 0)
			return byEnd;

		// The final tabstop comes after the numbered ones that stand at the same place, as it does in the expansion.
		if (left.Index == 0 || right.Index == 0)
			return (left.Index == 0).CompareTo(right.Index == 0);

		return left.Index.CompareTo(right.Index);
	}

	// Two occurrences either nest or lie apart; one that starts inside another and ends after it cannot be followed through an edit.
	private static bool AreNestedOrSeparate(List<TabstopRange> occurrences)
	{
		var open = new Stack<TabstopRange>();

		foreach (TabstopRange occurrence in occurrences)
		{
			while (open.Count > 0 && open.Peek().End <= occurrence.Start)
				_ = open.Pop();

			if (open.Count > 0 && occurrence.End > open.Peek().End)
				return false;

			open.Push(occurrence);
		}

		return true;
	}

	// Moves the occurrences through one change. The owner is the occurrence that the change belongs to: a change of the session's own names it,
	// and the change of an edit is looked up. A change that the session cannot follow leaves the occurrences as they were and returns false.
	private bool TryFollow(int offset, int removed, int inserted, TabstopRange? owner, bool looksUpOwner, HashSet<TabstopRange>? touched)
	{
		int end = offset + removed;
		int delta = inserted - removed;

		if (looksUpOwner)
			owner = FindOwner(offset, end);

		var relations = new EditRelationKind[_occurrences.Count];

		for (int index = 0; index < relations.Length; index++)
		{
			if (!_occurrences[index].IsAlive)
				continue;

			relations[index] = Classify(occurrence: _occurrences[index], owner, offset, end, removed);

			if (relations[index] == EditRelationKind.Straddles)
				return false;
		}

		if (!TryFollowSpan(offset, end, isOwned: owner is not null, delta))
			return false;

		for (int index = 0; index < relations.Length; index++)
		{
			TabstopRange occurrence = _occurrences[index];

			switch (relations[index])
			{
				case EditRelationKind.After:
					occurrence.Start += delta;
					occurrence.End += delta;

					break;

				case EditRelationKind.Grows:
					occurrence.End += delta;
					touched?.Add(occurrence);
					break;

				case EditRelationKind.Swallowed when occurrence.Index == 0:
					occurrence.Start = occurrence.End = offset + inserted;
					break;

				case EditRelationKind.Swallowed:
					occurrence.IsAlive = false;
					break;
			}
		}

		return true;
	}

	// The span is the inserted text. It grows with an edit that an occurrence owns or that lies inside it, and an insertion at one of its edges
	// is outside it. An edit that crosses an edge, or replaces all of it, is one the session cannot follow.
	private bool TryFollowSpan(int offset, int end, bool isOwned, int delta)
	{
		if (isOwned || (offset >= _rangeStart && end <= _rangeEnd && end > _rangeStart && offset < _rangeEnd))
		{
			_rangeEnd += delta;
			return true;
		}

		if (end <= _rangeStart)
		{
			_rangeStart += delta;
			_rangeEnd += delta;

			return true;
		}

		return offset >= _rangeEnd;
	}

	private TabstopRange? FindOwner(int offset, int end)
	{
		TabstopRange? best = null;

		foreach (TabstopRange occurrence in _occurrences)
		{
			if (!occurrence.IsAlive || occurrence.Start > offset || end > occurrence.End)
				continue;

			if (best is null || IsBetterOwner(occurrence, best))
				best = occurrence;
		}

		return best;
	}

	// The occurrence of the current tabstop owns an edit before any other, and the smaller of two occurrences owns it before the larger one.
	private bool IsBetterOwner(TabstopRange candidate, TabstopRange best)
	{
		bool isCandidateActive = candidate.Index == _active;
		bool isBestActive = best.Index == _active;

		if (isCandidateActive != isBestActive)
			return isCandidateActive;

		return candidate.Length != best.Length ? candidate.Length < best.Length : candidate.Order < best.Order;
	}

	private static EditRelationKind Classify(TabstopRange occurrence, TabstopRange? owner, int offset, int end, int removed)
	{
		if (ReferenceEquals(occurrence, owner) || (owner is not null && Encloses(occurrence, owner)))
			return EditRelationKind.Grows;

		if (occurrence.End <= offset)
		{
			// An empty occurrence where an empty owner stands is told apart by its place in the text: the ones before the owner stay in front of what
			// is typed, and the ones after it move behind.
			bool isBehind = removed == 0 && occurrence.Length == 0 && occurrence.End == offset && owner is not null && occurrence.Order > owner.Order;
			return isBehind ? EditRelationKind.After : EditRelationKind.Before;
		}

		if (occurrence.Start >= end)
			return EditRelationKind.After;

		if (offset <= occurrence.Start && occurrence.End <= end)
			return EditRelationKind.Swallowed;

		return occurrence.Start < offset && end < occurrence.End ? EditRelationKind.Grows : EditRelationKind.Straddles;
	}

	// An empty occurrence lies inside another only strictly between its edges, because one that stands at an edge touches the other and is no part of it.
	private static bool Encloses(TabstopRange outer, TabstopRange inner) =>
		inner.Length == 0 ? outer.Start < inner.Start && inner.End < outer.End : outer.Start <= inner.Start && inner.End <= outer.End;

	// Copies the text of each source into the other occurrences of its tabstop that differ, and counts the copies as applied.
	private List<TextIncrementalEdit> Synchronize(Func<TextRange, string> read, IEnumerable<TabstopRange> sources)
	{
		var copies = new List<(TabstopRange Target, string Text)>();
		var copied = new HashSet<int>();

		foreach (
			TabstopRange source in sources
				.Where(static occurrence => occurrence.IsAlive && occurrence.Index > 0)
				.OrderBy(static occurrence => occurrence.Order)
		)
		{
			if (!copied.Add(source.Index))
				continue;

			string text = read(source.Range);

			foreach (TabstopRange target in _occurrences)
			{
				if (IsCopyTarget(target, source) && !string.Equals(read(target.Range), text, StringComparison.Ordinal))
					copies.Add((target, text));
			}
		}

		// A copy into an occurrence that another copy replaces is dropped, so the outer replacement stands.
		copies.Sort(static (left, right) => CompareInTextOrder(left.Target, right.Target));

		var kept = new List<(TabstopRange Target, string Text)>(copies.Count);
		int lastEnd = -1;

		foreach ((TabstopRange target, string text) in copies)
		{
			if (target.Start < lastEnd)
				continue;

			kept.Add((target, text));

			lastEnd = target.End;
		}

		var edits = new List<TextIncrementalEdit>(kept.Count);

		// The highest edit goes first, so no applied edit moves the range of one that follows it.
		for (int index = kept.Count - 1; index >= 0; index--)
		{
			(TabstopRange target, string text) = kept[index];

			edits.Add(new TextIncrementalEdit(target.Range, text));

			_ = TryFollow(offset: target.Start, removed: target.Length, inserted: text.Length, owner: target, looksUpOwner: false, touched: null);
		}

		return edits;
	}

	// A repeat of the source's tabstop receives its text, unless the two hold each other, which no copy could make equal.
	private static bool IsCopyTarget(TabstopRange target, TabstopRange source)
	{
		return target.IsAlive
			&& !ReferenceEquals(target, source)
			&& target.Index == source.Index
			&& !(source.Start <= target.Start && target.End <= source.End)
			&& !(target.Start <= source.Start && source.End <= target.End);
	}

	private enum EditRelationKind
	{
		Before,
		After,
		Grows,
		Swallowed,
		Straddles,
	}

	private sealed class TabstopRange(int index, int start, int end, IReadOnlyList<string>? choices)
	{
		internal int Index { get; } = index;

		internal int Start { get; set; } = start;

		internal int End { get; set; } = end;

		internal IReadOnlyList<string>? Choices { get; } = choices;

		// The position among the occurrences in text order, which tells apart the ones that start where another one does.
		internal int Order { get; set; }

		internal bool IsAlive { get; set; } = true;

		internal int Length => End - Start;

		internal TextRange Range => TextRange.FromBounds(Start, End);
	}
}
