namespace Nickelony.Toolkit.TextDiff;

/// <summary>Tunes a three-way merge: how long the diff of each side against the base may run.</summary>
/// <remarks>
/// A merge compares lines exactly and computes no inline changes, so it takes no <see cref="DiffOptions"/>, whose
/// comparison mode and inline settings it would silently ignore.
/// </remarks>
public sealed record MergeOptions
{
	private readonly TimeSpan _maxComputationTime = TimeSpan.FromSeconds(5);

	/// <summary>The options a caller gets without choosing: a budget of five seconds for each side.</summary>
	public static MergeOptions Default { get; } = new();

	/// <summary>
	/// How long the diff of one side against the base may run before it keeps the matches it has and reports the rest
	/// as changed; defaults to five seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is zero, or negative and not <see cref="Timeout.InfiniteTimeSpan"/>.
	/// </exception>
	/// <remarks>
	/// <see cref="Timeout.InfiniteTimeSpan"/> sets no limit. The budget applies to the diff of the current side and again to the diff of the incoming side, so a merge can
	/// run for twice the value. A diff that runs out can turn a change into a larger conflict, and
	/// <see cref="MergeResult.HitTimeout"/> says so.
	/// </remarks>
	public TimeSpan MaxComputationTime
	{
		get => _maxComputationTime;
		init
		{
			if (value <= TimeSpan.Zero && value != Timeout.InfiniteTimeSpan)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The time budget is positive or infinite.");

			_maxComputationTime = value;
		}
	}
}
