namespace Nickelony.Toolkit.FileWatching;

/// <summary>Holds the timing and buffer choices of a <see cref="FileWatcher"/>.</summary>
/// <remarks>
/// The values bound how long a burst of changes waits before it reaches the owner, how often a failed dispatch is tried, and how much the operating
/// system queues for a watcher. The <see cref="Default"/> options suit an interactive host.
/// </remarks>
public sealed record FileWatcherOptions
{
	private readonly TimeSpan _dispatchDebounce = TimeSpan.FromMilliseconds(250);
	private readonly TimeSpan _maxDispatchDelay = TimeSpan.FromSeconds(2);

	private readonly int _maxDispatchAttempts = 3;
	private readonly int _bufferSize = 64 * 1024;

	/// <summary>The options that debounce for 250 ms, dispatch at least every 2 s, try a dispatch 3 times and buffer 64 KiB.</summary>
	public static FileWatcherOptions Default { get; } = new();

	/// <summary>How long changes wait for a further change before they are dispatched as one batch; 250 ms by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// It is also the delay before the first retry of a failed dispatch, and each further retry doubles it.
	/// </remarks>
	public TimeSpan DispatchDebounce
	{
		get => _dispatchDebounce;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_dispatchDebounce = value;
		}
	}

	/// <summary>How long a sustained stream of changes may postpone a dispatch; 2 s by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// A value below <see cref="DispatchDebounce"/> dispatches a batch after this delay even when no further change arrives.
	/// </remarks>
	public TimeSpan MaxDispatchDelay
	{
		get => _maxDispatchDelay;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_maxDispatchDelay = value;
		}
	}

	/// <summary>How many times in a row a batch is tried before it is dropped and the owner is told; 3 by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
	/// <remarks>
	/// A value of 1 tries a batch once and drops it at its first failure.
	/// </remarks>
	public int MaxDispatchAttempts
	{
		get => _maxDispatchAttempts;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxDispatchAttempts = value;
		}
	}

	/// <summary>The size in bytes of the buffer the operating system keeps for each native watcher; 64 KiB by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is below 4 KiB or above 64 KiB.</exception>
	/// <exception cref="ArgumentException">The value is no multiple of 4 KiB.</exception>
	/// <remarks>
	/// A larger buffer survives a burst of changes on a large folder, and a buffer that overflows is reported as a watcher failure.
	/// Windows applies the size in full, and other platforms treat it as a hint.
	/// </remarks>
	public int BufferSize
	{
		get => _bufferSize;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 4 * 1024);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 64 * 1024);

			if (value % (4 * 1024) != 0)
				throw new ArgumentException("The buffer size must be a multiple of 4 KiB.", nameof(value));

			_bufferSize = value;
		}
	}
}
