using System.Collections.Frozen;
using System.Text;

namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// The outcome of a three-way merge: the segments in text order and the decisions taken for its conflicts so far.
/// </summary>
/// <remarks>
/// The result is immutable. <see cref="Decide"/> and <see cref="DecideAll"/> return a new result,
/// so a host keeps one result per state of its merge view. A conflict without a decision renders as the conflict
/// markers of a text merge, the current lines between <c>&lt;&lt;&lt;&lt;&lt;&lt;&lt;</c> and <c>=======</c> and the
/// incoming lines between <c>=======</c> and <c>&gt;&gt;&gt;&gt;&gt;&gt;&gt;</c>.
/// </remarks>
public sealed class MergeResult
{
	private readonly string _lineTerminator;

	internal MergeResult(
		IReadOnlyList<MergeSegment> segments,
		IReadOnlyDictionary<int, MergeDecision> decisions,
		string lineTerminator,
		bool hitTimeout
	)
	{
		Segments = segments;
		Decisions = decisions;
		HitTimeout = hitTimeout;

		_lineTerminator = lineTerminator;
		Conflicts = [.. segments.Where(segment => segment.IsConflict)];
	}

	/// <summary>The runs of the merge in text order, including the unchanged ones.</summary>
	public IReadOnlyList<MergeSegment> Segments { get; }

	/// <summary>The segments whose sides disagree, in text order.</summary>
	public IReadOnlyList<MergeSegment> Conflicts { get; }

	/// <summary>The decision taken for each conflict, keyed by <see cref="MergeSegment.Index"/>.</summary>
	public IReadOnlyDictionary<int, MergeDecision> Decisions { get; }

	/// <summary>
	/// Whether a diff against the base stopped at its time budget, which can turn a change into a larger conflict.
	/// </summary>
	public bool HitTimeout { get; }

	/// <summary>Whether the sides disagree anywhere, decided or not.</summary>
	public bool HasConflicts => Conflicts.Count > 0;

	/// <summary>The number of conflicts that have no decision.</summary>
	public int UnresolvedCount => Conflicts.Count(conflict => !Decisions.ContainsKey(conflict.Index));

	/// <summary>Whether every conflict has a decision.</summary>
	public bool IsResolved => Conflicts.All(conflict => Decisions.ContainsKey(conflict.Index));

	/// <summary>
	/// Returns a result in which <paramref name="decision"/> settles the conflict at <paramref name="segmentIndex"/>.
	/// </summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of a conflict.</param>
	/// <param name="decision">The decision; it replaces an earlier one for the same conflict.</param>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="segmentIndex"/> is no conflict of this result.
	/// </exception>
	public MergeResult Decide(int segmentIndex, MergeDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);

		ValidateConflict(segmentIndex);

		var decisions = Decisions.ToDictionary(pair => pair.Key, pair => pair.Value);
		decisions[segmentIndex] = decision;

		return new MergeResult(Segments, decisions: decisions.ToFrozenDictionary(), lineTerminator: _lineTerminator, HitTimeout);
	}

	/// <summary>Returns a result in which the conflict at <paramref name="segmentIndex"/> has no decision.</summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of a conflict.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="segmentIndex"/> is no conflict of this result.
	/// </exception>
	public MergeResult Undecide(int segmentIndex)
	{
		ValidateConflict(segmentIndex);

		if (!Decisions.ContainsKey(segmentIndex))
			return this;

		var decisions = Decisions.Where(pair => pair.Key != segmentIndex).ToFrozenDictionary();

		return new MergeResult(Segments, decisions, lineTerminator: _lineTerminator, HitTimeout);
	}

	/// <summary>
	/// Returns a result in which <paramref name="decision"/> settles every conflict, whether it had a decision or not.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public MergeResult DecideAll(MergeDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);

		return new MergeResult(
			Segments,
			decisions: Conflicts.ToFrozenDictionary(conflict => conflict.Index, _ => decision),
			lineTerminator: _lineTerminator,
			HitTimeout
		);
	}

	/// <summary>Returns the merged lines, with conflict markers around each conflict that has no decision.</summary>
	public IReadOnlyList<string> GetLines()
	{
		var lines = new List<string>();

		foreach (MergeSegment segment in Segments)
			AddSegment(lines, segment);

		return lines;
	}

	/// <summary>
	/// Returns the merged lines of one segment, with conflict markers around a conflict that has no decision.
	/// </summary>
	/// <param name="segmentIndex">The <see cref="MergeSegment.Index"/> of any segment.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="segmentIndex"/> is no segment of this result.
	/// </exception>
	public IReadOnlyList<string> GetSegmentLines(int segmentIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(segmentIndex);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(segmentIndex, Segments.Count);

		var lines = new List<string>();
		AddSegment(lines, Segments[segmentIndex]);

		return lines;
	}

	/// <summary>Returns the merged text, with conflict markers around each conflict that has no decision.</summary>
	public string GetText()
	{
		var builder = new StringBuilder();

		foreach (string line in GetLines())
			builder.Append(line);

		return builder.ToString();
	}

	private void ValidateConflict(int segmentIndex)
	{
		if (segmentIndex < 0 || segmentIndex >= Segments.Count || !Segments[segmentIndex].IsConflict)
			throw new ArgumentOutOfRangeException(nameof(segmentIndex), segmentIndex, "The index names a conflict.");
	}

	private void AddSegment(List<string> lines, MergeSegment segment)
	{
		switch (segment.Kind)
		{
			case MergeSegmentKind.Unchanged:
				lines.AddRange(segment.BaseLines);
				break;

			case MergeSegmentKind.ChangedByCurrent:
			case MergeSegmentKind.ChangedByBoth:
				lines.AddRange(segment.CurrentLines);
				break;

			case MergeSegmentKind.ChangedByIncoming:
				lines.AddRange(segment.IncomingLines);
				break;

			default:
				AddConflict(lines, segment);
				break;
		}
	}

	private void AddConflict(List<string> lines, MergeSegment segment)
	{
		if (!Decisions.TryGetValue(segment.Index, out MergeDecision? decision))
		{
			lines.Add("<<<<<<< ours" + _lineTerminator);
			AddTerminated(lines, segment.CurrentLines);
			lines.Add("=======" + _lineTerminator);
			AddTerminated(lines, segment.IncomingLines);
			lines.Add(">>>>>>> theirs" + _lineTerminator);

			return;
		}

		switch (decision.Kind)
		{
			case MergeDecisionKind.Current:
				lines.AddRange(segment.CurrentLines);
				break;

			case MergeDecisionKind.Incoming:
				lines.AddRange(segment.IncomingLines);
				break;

			case MergeDecisionKind.Both:
				AddTerminated(lines, segment.CurrentLines);
				lines.AddRange(segment.IncomingLines);
				break;

			default:
				lines.AddRange(decision.EditedLines);
				break;
		}
	}

	// A side that ends the text has no terminator on its last line, so one is added where another line follows. The empty line after a final
	// terminator is no line to end, and takes none.
	private void AddTerminated(List<string> lines, IReadOnlyList<string> side)
	{
		for (int index = 0; index < side.Count; index++)
		{
			string line = side[index];
			bool needsTerminator = index == side.Count - 1 && line.Length > 0 && !line.EndsWith('\n') && !line.EndsWith('\r');

			lines.Add(needsTerminator ? line + _lineTerminator : line);
		}
	}
}
