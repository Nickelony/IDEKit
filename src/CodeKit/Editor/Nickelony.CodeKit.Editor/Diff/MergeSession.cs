using System.Text;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>
/// Tracks where each conflict of a three-way merge sits in an editable result text, and how the user's actions
/// and edits settle it.
/// </summary>
/// <remarks>
/// <para>
/// The session never holds the result text. A caller shows <see cref="InitialText"/> in an editor,
/// applies the <see cref="DiffEdit"/> that <see cref="Resolve"/> returns to that editor, and reports every other change
/// of the editor to <see cref="HandleTextChanged"/>, so the session keeps each conflict's region in step with the text.
/// </para>
/// <para>
/// A change that touches a conflict makes the session compare the conflict's text with each rendering it knows:
/// the conflict markers and the four <see cref="MergeResolution"/> values. A match restores that state,
/// so an undo that brings the markers back reopens the conflict. Other text that still has a line
/// starting with <c>&lt;&lt;&lt;&lt;&lt;&lt;&lt;</c> or <c>&gt;&gt;&gt;&gt;&gt;&gt;&gt;</c> keeps the conflict open,
/// or reopens it when it had a decision; text without such a line makes it <see cref="MergeConflictState.Edited"/>.
/// </para>
/// </remarks>
public sealed class MergeSession
{
	private static readonly MergeSide[] s_sides = [MergeSide.Base, MergeSide.Current, MergeSide.Incoming];

	private readonly List<int> _bounds = [0];
	private readonly string[] _sideTexts = new string[3];
	private readonly int[][] _sideStarts = new int[3][];

	/// <summary>
	/// Creates a session over a merge, with the decisions the merge already holds applied to <see cref="InitialText"/>.
	/// </summary>
	/// <param name="result">The merge to show.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	public MergeSession(MergeResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		Result = result;

		var text = new StringBuilder();

		foreach (MergeSegment segment in result.Segments)
		{
			text.Append(Join(result.GetSegmentLines(segment.Index)));
			_bounds.Add(text.Length);
		}

		InitialText = text.ToString();

		foreach (MergeSide side in s_sides)
		{
			var sideText = new StringBuilder();
			var starts = new List<int> { 0 };

			foreach (MergeSegment segment in result.Segments)
			{
				sideText.Append(Join(GetSideLines(segment, side)));
				starts.Add(sideText.Length);
			}

			_sideTexts[(int)side] = sideText.ToString();
			_sideStarts[(int)side] = [.. starts];
		}
	}

	/// <summary>The merge with the decisions taken so far.</summary>
	public MergeResult Result { get; private set; }

	/// <summary>The text of the result when the session was created.</summary>
	public string InitialText { get; }

	/// <summary>The number of conflicts that have no decision.</summary>
	public int UnresolvedCount => Result.Conflicts.Count(conflict => !Result.Decisions.ContainsKey(conflict.Index));

	/// <summary>Whether every conflict has a decision.</summary>
	public bool IsResolved => Result.IsResolved;

	/// <summary>
	/// Returns the text of one side, which is the concatenation of that side's lines of every segment.
	/// </summary>
	/// <param name="side">The side.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> is not a defined value.</exception>
	public string GetSideText(MergeSide side)
	{
		ThrowUnlessDefined(side);
		return _sideTexts[(int)side];
	}

	/// <summary>Returns the offsets that a segment occupies in the text of one side.</summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of any segment.</param>
	/// <param name="side">The side.</param>
	/// <exception cref="ArgumentOutOfRangeException">An argument is out of range.</exception>
	public TextRange GetSideRange(int segmentIndex, MergeSide side)
	{
		ThrowUnlessSegment(segmentIndex);
		ThrowUnlessDefined(side);

		int[] starts = _sideStarts[(int)side];
		return new TextRange(starts[segmentIndex], starts[segmentIndex + 1] - starts[segmentIndex]);
	}

	/// <summary>Returns the offsets that a segment occupies in the result text now.</summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of any segment.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="segmentIndex"/> is no segment of the merge.
	/// </exception>
	public TextRange GetResultRange(int segmentIndex)
	{
		ThrowUnlessSegment(segmentIndex);
		return new TextRange(_bounds[segmentIndex], _bounds[segmentIndex + 1] - _bounds[segmentIndex]);
	}

	/// <summary>Returns the conflicts with their offsets in the result text and their states, in text order.</summary>
	public IReadOnlyList<MergeRegion> GetConflictRegions() =>
		[.. Result.Conflicts.Select(conflict => new MergeRegion(conflict.Index, GetResultRange(conflict.Index), GetState(conflict.Index)))];

	/// <summary>Returns how a conflict stands.</summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of a conflict.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="segmentIndex"/> is no conflict of the merge.
	/// </exception>
	public MergeConflictState GetState(int segmentIndex)
	{
		ThrowUnlessConflict(segmentIndex);

		if (!Result.Decisions.TryGetValue(segmentIndex, out MergeDecision? decision))
			return MergeConflictState.Unresolved;

		return decision.Kind switch
		{
			MergeDecisionKind.Current => MergeConflictState.Current,
			MergeDecisionKind.Incoming => MergeConflictState.Incoming,
			MergeDecisionKind.Both => MergeConflictState.Both,
			_ => Join(decision.EditedLines) == Join(Result.Segments[segmentIndex].BaseLines) ? MergeConflictState.Ignored : MergeConflictState.Edited,
		};
	}

	/// <summary>Finds the conflict whose lines hold an offset of the result text.</summary>
	/// <param name="offset">
	/// An offset of the result text. The end of the text belongs to the last region that is not empty.
	/// </param>
	/// <returns>
	/// The <see cref="MergeSegment.Index"/> of the conflict; <c>-1</c> when the offset lies outside every conflict.
	/// </returns>
	public int FindConflictAt(int offset)
	{
		int total = _bounds[^1];

		foreach (MergeSegment conflict in Result.Conflicts)
		{
			int start = _bounds[conflict.Index];
			int end = _bounds[conflict.Index + 1];

			if (end > start && start <= offset && (offset < end || (offset == end && end == total)))
				return conflict.Index;
		}

		return -1;
	}

	/// <summary>
	/// Finds the first conflict without a decision that starts after an offset, and wraps to the first one in the text
	/// when none does.
	/// </summary>
	/// <param name="offset">An offset of the result text, such as the caret.</param>
	/// <returns>
	/// The <see cref="MergeSegment.Index"/> of the conflict; <c>-1</c> when every conflict has a decision.
	/// </returns>
	public int FindNextUnresolved(int offset)
	{
		int first = -1;

		foreach (MergeSegment conflict in Result.Conflicts)
		{
			if (Result.Decisions.ContainsKey(conflict.Index))
				continue;

			if (_bounds[conflict.Index] > offset)
				return conflict.Index;

			if (first < 0)
				first = conflict.Index;
		}

		return first;
	}

	/// <summary>
	/// Finds the last conflict without a decision that starts before an offset, and wraps to the last one in the text
	/// when none does.
	/// </summary>
	/// <param name="offset">An offset of the result text, such as the caret.</param>
	/// <returns>
	/// The <see cref="MergeSegment.Index"/> of the conflict; <c>-1</c> when every conflict has a decision.
	/// </returns>
	public int FindPreviousUnresolved(int offset)
	{
		int last = -1;
		int before = -1;

		foreach (MergeSegment conflict in Result.Conflicts)
		{
			if (Result.Decisions.ContainsKey(conflict.Index))
				continue;

			last = conflict.Index;

			if (_bounds[conflict.Index] < offset)
				before = conflict.Index;
		}

		return before >= 0 ? before : last;
	}

	/// <summary>Settles a conflict and returns the replacement that the result text needs for it.</summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of a conflict.</param>
	/// <param name="resolution">The lines to write.</param>
	/// <returns>
	/// The edit to apply to the result text. The session counts it as applied, so the caller must not report
	/// it to <see cref="HandleTextChanged"/>.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="segmentIndex"/> is no conflict of the merge,
	/// or <paramref name="resolution"/> is not a defined value.
	/// </exception>
	public DiffEdit Resolve(int segmentIndex, MergeResolution resolution)
	{
		ThrowUnlessConflict(segmentIndex);

		MergeDecision decision = resolution switch
		{
			MergeResolution.AcceptCurrent => MergeDecision.Current,
			MergeResolution.AcceptIncoming => MergeDecision.Incoming,
			MergeResolution.AcceptBoth => MergeDecision.Both,
			MergeResolution.Ignore => MergeDecision.Edit(Result.Segments[segmentIndex].BaseLines),
			_ => throw new ArgumentOutOfRangeException(nameof(resolution), resolution, "The resolution is not defined."),
		};

		return Replace(segmentIndex, Result.Decide(segmentIndex, decision));
	}

	/// <summary>
	/// Reopens a conflict and returns the replacement that puts its conflict markers back into the result text.
	/// </summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of a conflict.</param>
	/// <returns>The edit to apply to the result text; the session counts it as applied.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="segmentIndex"/> is no conflict of the merge.
	/// </exception>
	public DiffEdit Reopen(int segmentIndex)
	{
		ThrowUnlessConflict(segmentIndex);
		return Replace(segmentIndex, Result.Undecide(segmentIndex));
	}

	/// <summary>
	/// Moves the regions for a change of the result text and settles the conflicts the change touched.
	/// </summary>
	/// <param name="offset">The offset of the change.</param>
	/// <param name="removedLength">The number of characters the change removed.</param>
	/// <param name="insertedLength">The number of characters the change inserted at <paramref name="offset"/>.</param>
	/// <param name="readText">Reads a range of the result text as it is after the change.</param>
	/// <returns>
	/// <see langword="true"/> when the state of a conflict changed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="readText"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">An offset or a length is negative.</exception>
	/// <remarks>
	/// <para>
	/// The inserted text belongs to the region that held <paramref name="offset"/> before the change, or to the last
	/// region when the change appends to the text.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A conflict that holds no text there takes the inserted text when it is one of its renderings,
	/// which is what an undo of its removal inserts.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Whole lines inserted at a conflict's first character belong to the region before it, or to the text ahead
	/// of the first region when the conflict is the first one.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The part of an insertion that makes a rendering of the conflict with its lines stays with the conflict,
	/// as does an insertion that holds conflict marker lines.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A change that removes text touches every region it overlaps, and a change in a region that is no conflict moves
	/// the regions behind it and settles nothing.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public bool HandleTextChanged(int offset, int removedLength, int insertedLength, Func<TextRange, string> readText)
	{
		ArgumentNullException.ThrowIfNull(readText);

		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegative(removedLength);
		ArgumentOutOfRangeException.ThrowIfNegative(insertedLength);

		int regionCount = Result.Segments.Count;

		if (regionCount == 0)
			return false;

		(int target, int lead) = FindTargetRegion(offset, removedLength, insertedLength, readText);
		int removalEnd = offset + removedLength;

		var touched = new SortedSet<int>();

		if (target >= 0)
			touched.Add(target);

		if (lead > 0 && target > 0)
			touched.Add(target - 1);

		for (int index = 0; index < regionCount && removedLength > 0; index++)
		{
			if (_bounds[index] < removalEnd && offset < _bounds[index + 1])
				touched.Add(index);
		}

		for (int index = 0; index < _bounds.Count; index++)
		{
			int position = _bounds[index];

			if (position > removalEnd)
				position -= removedLength;
			else if (position > offset)
				position = offset;

			if (index > target)
				position += insertedLength;
			else if (index == target && lead > 0)
				position += lead;

			_bounds[index] = position;
		}

		bool changed = false;

		foreach (int index in touched)
		{
			if (!Result.Segments[index].IsConflict)
				continue;

			MergeConflictState before = GetState(index);
			string text = readText(GetResultRange(index));

			Result = Decide(index, Classify(index, text));

			changed |= GetState(index) != before;
		}

		return changed;
	}

	private static string Join(IReadOnlyList<string> lines) => lines.Count == 1 ? lines[0] : string.Concat(lines);

	private static IReadOnlyList<string> GetSideLines(MergeSegment segment, MergeSide side)
	{
		return side switch
		{
			MergeSide.Base => segment.BaseLines,
			MergeSide.Current => segment.CurrentLines,
			_ => segment.IncomingLines,
		};
	}

	private static MergeDecision CreateEdit(string text)
	{
		var lines = new List<string>();
		var enumerator = new TextLineEnumerator(text);

		while (enumerator.MoveNext())
		{
			int length = enumerator.Content.Length + enumerator.Terminator.Length;

			if (length > 0)
				lines.Add(text.Substring(enumerator.StartOffset, length));
		}

		return MergeDecision.Edit(lines);
	}

	private static bool HasConflictMarker(string text)
	{
		var enumerator = new TextLineEnumerator(text);

		while (enumerator.MoveNext())
		{
			if (
				enumerator.Content.StartsWith("<<<<<<<", StringComparison.Ordinal)
				|| enumerator.Content.StartsWith(">>>>>>>", StringComparison.Ordinal)
			)
			{
				return true;
			}
		}

		return false;
	}

	private static void ThrowUnlessDefined(MergeSide side)
	{
		if (side is < MergeSide.Base or > MergeSide.Incoming)
			throw new ArgumentOutOfRangeException(nameof(side), side, "The side is not defined.");
	}

	private DiffEdit Replace(int segmentIndex, MergeResult updated)
	{
		string text = Join(updated.GetSegmentLines(segmentIndex));

		int start = _bounds[segmentIndex];
		int length = _bounds[segmentIndex + 1] - start;
		int delta = text.Length - length;

		for (int index = segmentIndex + 1; index < _bounds.Count; index++)
			_bounds[index] += delta;

		Result = updated;

		return new DiffEdit(start, length, text);
	}

	private MergeResult Decide(int segmentIndex, MergeDecision? decision) =>
		decision is null ? Result.Undecide(segmentIndex) : Result.Decide(segmentIndex, decision);

	// The decision whose rendering is the given text. The current decision comes first, so an unchanged text keeps its state.
	private MergeDecision? Classify(int segmentIndex, string text)
	{
		if (TryFindRendering(segmentIndex, text, out MergeDecision? known))
			return known;

		return HasConflictMarker(text) ? null : CreateEdit(text);
	}

	private bool TryFindRendering(int segmentIndex, string text, out MergeDecision? decision)
	{
		MergeSegment segment = Result.Segments[segmentIndex];

		if (Result.Decisions.TryGetValue(segmentIndex, out MergeDecision? current) && Render(segmentIndex, current) == text)
		{
			decision = current;
			return true;
		}

		decision = null;

		if (Render(segmentIndex, null) == text)
			return true;

		foreach (
			MergeDecision candidate in (MergeDecision[])
				[MergeDecision.Current, MergeDecision.Incoming, MergeDecision.Both, MergeDecision.Edit(segment.BaseLines)]
		)
		{
			if (Render(segmentIndex, candidate) != text)
				continue;

			decision = candidate;
			return true;
		}

		return false;
	}

	private string Render(int segmentIndex, MergeDecision? decision) => Join(Decide(segmentIndex, decision).GetSegmentLines(segmentIndex));

	private bool BelongsToConflict(int segmentIndex, string text) => TryFindRendering(segmentIndex, text, out _) || HasConflictMarker(text);

	// The inserted text belongs to the region that holds the offset. An empty conflict at the offset takes it only when the text is one
	// of its renderings or has conflict marker lines, which is what an undo of its removal inserts.
	private (int Target, int Lead) FindTargetRegion(int offset, int removedLength, int insertedLength, Func<TextRange, string> readText)
	{
		// Lines inserted at the start of a conflict lie before its first line, so they belong to the region before it, or to the text ahead
		// of the first region when the conflict is the first one. Lead is how many characters of the inserted text go to the region before
		// the target.
		if (offset < _bounds[0])
			return (-1, 0);

		for (int index = 0; index < _bounds.Count - 1; index++)
		{
			if (_bounds[index] <= offset && offset < _bounds[index + 1])
			{
				int lead = GetLeadLength(index, offset, removedLength, insertedLength, readText);
				return lead == insertedLength && lead > 0 ? (index - 1, 0) : (index, lead);
			}

			bool isEmptyConflictAtOffset = _bounds[index] == offset && _bounds[index + 1] == offset && Result.Segments[index].IsConflict;

			if (isEmptyConflictAtOffset && insertedLength > 0 && BelongsToConflict(index, readText(new TextRange(offset, insertedLength))))
				return (index, 0);
		}

		return (_bounds.Count - 2, 0);
	}

	// Whole lines typed at column 1 of a conflict's first line sit before that line. The text from the first line start of the insertion
	// that leaves a rendering of the conflict stays with the conflict, so an undo that brings back a deleted first line, or marker lines,
	// restores it.
	private int GetLeadLength(int index, int offset, int removedLength, int insertedLength, Func<TextRange, string> readText)
	{
		if (offset != _bounds[index] || removedLength > 0 || insertedLength == 0 || !Result.Segments[index].IsConflict)
			return 0;

		int conflictLength = _bounds[index + 1] - _bounds[index];

		string combined = readText(new TextRange(offset, insertedLength + conflictLength));
		string inserted = combined[..insertedLength];

		if (inserted[^1] is not ('\n' or '\r'))
			return 0;

		var lines = new TextLineEnumerator(inserted);

		// The first line start that leaves a rendering decides the lead, so an undo that spans from the line before keeps that line out.
		while (lines.MoveNext())
		{
			if (TryFindRendering(index, combined[lines.StartOffset..], out _))
				return lines.StartOffset;
		}

		if (TryFindRendering(index, combined[insertedLength..], out _))
			return insertedLength;

		// Without such a start, text that holds marker lines stays with the conflict and other whole lines go before it.
		return HasConflictMarker(inserted) ? 0 : insertedLength;
	}

	private void ThrowUnlessSegment(int segmentIndex)
	{
		if (segmentIndex < 0 || segmentIndex >= Result.Segments.Count)
			throw new ArgumentOutOfRangeException(nameof(segmentIndex), segmentIndex, "The index names a segment of the merge.");
	}

	private void ThrowUnlessConflict(int segmentIndex)
	{
		if (segmentIndex < 0 || segmentIndex >= Result.Segments.Count || !Result.Segments[segmentIndex].IsConflict)
			throw new ArgumentOutOfRangeException(nameof(segmentIndex), segmentIndex, "The index names a conflict of the merge.");
	}
}
