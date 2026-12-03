namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// A host's answer for one conflict of a three-way merge: take our lines, their lines, both, or lines the user wrote.
/// </summary>
public sealed record MergeDecision
{
	private MergeDecision(MergeDecisionKind kind, IReadOnlyList<string> editedLines)
	{
		Kind = kind;
		EditedLines = editedLines;
	}

	/// <summary>Takes our lines.</summary>
	public static MergeDecision Current { get; } = new(MergeDecisionKind.Current, []);

	/// <summary>Takes their lines.</summary>
	public static MergeDecision Incoming { get; } = new(MergeDecisionKind.Incoming, []);

	/// <summary>Takes our lines, then their lines.</summary>
	public static MergeDecision Both { get; } = new(MergeDecisionKind.Both, []);

	/// <summary>Which lines the decision takes.</summary>
	public MergeDecisionKind Kind { get; }

	/// <summary>The lines of an <see cref="MergeDecisionKind.Edited"/> decision; empty for the other kinds.</summary>
	public IReadOnlyList<string> EditedLines { get; }

	/// <summary>Takes <paramref name="lines"/> in place of both sides.</summary>
	/// <param name="lines">
	/// The lines to write, with the line terminators they should keep. An empty list removes the conflict.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="lines"/> is <see langword="null"/>.</exception>
	public static MergeDecision Edit(IReadOnlyList<string> lines)
	{
		ArgumentNullException.ThrowIfNull(lines);
		return new MergeDecision(MergeDecisionKind.Edited, [.. lines]);
	}
}
