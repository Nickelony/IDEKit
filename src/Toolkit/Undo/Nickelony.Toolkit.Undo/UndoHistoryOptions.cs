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

	/// <summary>The default options: 100 entries, no byte budget and no dispatcher.</summary>
	public static UndoHistoryOptions Default { get; } = new();

	/// <summary>The largest number of entries the undo list keeps; a group counts as one.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// The history drops the oldest entry first. Zero keeps nothing: every record is disposed
	/// at once and <see cref="UndoHistory.CanUndo"/> stays <see langword="false"/>, which turns the history
	/// of one context off. A history with zero takes no part in a spanning entry.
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
	/// The number of bytes the undo list may hold,
	/// as its entries estimate them, or <see langword="null"/> for no budget.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	/// <remarks>
	/// The history drops the oldest entries beyond the budget, and it keeps the newest entry even when that entry
	/// alone is larger. The redo list is not counted, because it holds what an undo moved there and the next record
	/// clears it.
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
