namespace Nickelony.Toolkit.Undo;

/// <summary>Stores the depth, the byte budget and the dispatcher of one history.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record UndoHistoryOptions
{
	private readonly int _maxDepth = 100;
	private readonly long? _maxEstimatedBytes;

	/// <summary>The default options: 100 steps for each author, no byte budget and no dispatcher.</summary>
	public static UndoHistoryOptions Default { get; } = new();

	/// <summary>
	/// The largest number of steps the undo list keeps for each author; a group counts as one.
	/// <see cref="UndoHistory.MaxDepth"/> changes it later.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// <para>
	/// The history drops the oldest step of the author who has too many, which is the last one in the order of the undo calls,
	/// with the steps of others that it lies over. A step that several authors made counts for each, and leaves before an older step that one of them made alone.
	/// </para>
	/// <para>
	/// The step that an undo would take next and the one that changed last always stay, those of the history and those of the
	/// author. A group that began before the other steps and changed something after them can be the oldest step and the one
	/// that changed last. The history then keeps more steps, until a later one lets the oldest step go.
	/// </para>
	/// <para>
	/// Nothing bounds the steps of all authors together, and the steps of an author who left stay. A history with many
	/// authors gives one who returns the same name, or sets <see cref="MaxEstimatedBytes"/>, which bounds them when the
	/// entries tell their size.
	/// </para>
	/// <para>
	/// A record and the choice of the next undo take a few milliseconds at most in a history of 10,000 steps. A chain of
	/// steps, where each overlaps only the one after it, costs more: <see cref="UndoStep.FindBlockingStep"/> of its oldest
	/// step and a barrier at its newest place take a time that grows with the square of its length. That is less than 1 ms
	/// at 100 steps, about 25 ms at 1,000 and several seconds at 10,000, and every other call of the tracker waits meanwhile.
	/// </para>
	/// <para>
	/// Zero keeps nothing: every step is disposed at its record, a group at its commit, and <see cref="UndoHistory.CanUndo"/> stays
	/// <see langword="false"/>, which turns the history of one context off. An entry over this and other histories is a step
	/// of the others. It leaves them when a record here changes its places, because nothing takes that change back.
	/// </para>
	/// </remarks>
	public int MaxDepth
	{
		get => _maxDepth;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxDepth = value;
		}
	}

	/// <summary>
	/// The number of bytes that the steps of all authors may hold together, done and undone, as the entries estimate them, or
	/// <see langword="null"/> for no budget.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	/// <remarks>
	/// An entry that tells no size (<see cref="IUndoEntry.EstimatedBytes"/>) counts as nothing, so the budget drops none of
	/// them. The history drops the oldest steps beyond the budget, whoever made them. It keeps the step that an undo would take next
	/// and the one that changed last, done or undone, even when that step alone is larger. While an undo or a redo runs, all
	/// steps stay, and the end of the run brings the budget back. While the oldest step cannot leave without one of the
	/// steps that stay, as <see cref="MaxDepth"/> describes, the history is above the budget. The estimates are read at the
	/// record and after a merge or an amend.
	/// </remarks>
	public long? MaxEstimatedBytes
	{
		get => _maxEstimatedBytes;
		init
		{
			if (value is { } bytes)
				ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);

			_maxEstimatedBytes = value;
		}
	}

	/// <summary>
	/// The dispatcher that runs the entries of this history, or <see langword="null"/> to run them on the caller.
	/// </summary>
	/// <remarks>
	/// An entry that names a dispatcher of its own uses that one.
	/// </remarks>
	public IUiDispatcher? Dispatcher { get; init; }
}
