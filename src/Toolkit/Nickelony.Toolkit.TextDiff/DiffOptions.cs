namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// Tunes a line diff: which lines are equal, how long the search may run and what extra the result carries.
/// </summary>
public sealed record DiffOptions
{
	private readonly TimeSpan _maxComputationTime = TimeSpan.FromSeconds(5);

	/// <summary>
	/// The options a caller gets without choosing: exact comparison, five seconds, inline changes by word,
	/// no moved blocks.
	/// </summary>
	public static DiffOptions Default { get; } = new();

	/// <summary>
	/// Which differences between two lines count. The default is <see cref="LineComparisonMode.Exact"/>.
	/// </summary>
	public LineComparisonMode Comparison { get; init; } = LineComparisonMode.Exact;

	/// <summary>
	/// How long the search may run before it keeps the matches it has and reports the rest as changed;
	/// defaults to five seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative and is not <see cref="Timeout.InfiniteTimeSpan"/>.
	/// </exception>
	/// <remarks>
	/// <see cref="Timeout.InfiniteTimeSpan"/> sets no limit. Zero stops the search before it starts, so only the common
	/// start and end of the texts match.
	/// </remarks>
	public TimeSpan MaxComputationTime
	{
		get => _maxComputationTime;
		init
		{
			if (value < TimeSpan.Zero && value != Timeout.InfiniteTimeSpan)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The time budget is not negative or infinite.");

			_maxComputationTime = value;
		}
	}

	/// <summary>
	/// Whether a hunk that replaces lines with lines carries the changed words or characters.
	/// The default is <see langword="true"/>.
	/// </summary>
	public bool ComputeInlineChanges { get; init; } = true;

	/// <summary>The unit of the inline changes. The default is <see cref="InlineDiffMode.Word"/>.</summary>
	public InlineDiffMode InlineMode { get; init; } = InlineDiffMode.Word;

	/// <summary>
	/// Whether the result lists the blocks of lines that moved. The default is <see langword="false"/>.
	/// </summary>
	public bool DetectMovedBlocks { get; init; }
}
