namespace Nickelony.Toolkit.FileWatching;

/// <summary>Holds the timing and buffer choices of a <see cref="FileWatcher"/>.</summary>
/// <remarks>
/// The values bound how long a burst of changes waits before it reaches the owner, how often a failed
/// dispatch is tried, how long a locked file is waited for, and how much the operating system queues for a watcher.
/// <see cref="ReportRenames"/> chooses whether a rename is one change. The <see cref="Default"/> options suit
/// an interactive host.
/// </remarks>
public sealed record FileWatcherOptions
{
	private readonly TimeSpan _dispatchDebounceDelay = TimeSpan.FromMilliseconds(250);
	private readonly TimeSpan _maxDispatchDelay = TimeSpan.FromSeconds(2);

	private readonly int _maxDispatchAttempts = 3;
	private readonly TimeSpan _maxLockedFileWait = TimeSpan.Zero;
	private readonly int _bufferSize = 64 * 1024;

	/// <summary>
	/// The options that debounce for 250 ms, dispatch at least every 2 s, try a dispatch 3 times, buffer 64 KiB
	/// and wait for no locked file.
	/// </summary>
	public static FileWatcherOptions Default { get; } = new();

	/// <summary>
	/// How long changes wait for a further change before they are dispatched as one batch; 250 ms by default.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// It is also the delay before the first retry of a failed dispatch, and each further retry doubles it.
	/// </remarks>
	public TimeSpan DispatchDebounceDelay
	{
		get => _dispatchDebounceDelay;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_dispatchDebounceDelay = value;
		}
	}

	/// <summary>How long a sustained stream of changes may postpone a dispatch; 2 s by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// A value below <see cref="DispatchDebounceDelay"/> dispatches a batch after this delay
	/// even when no further change arrives.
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

	/// <summary>
	/// How many times in a row a batch is tried before it is dropped and the owner is told; 3 by default.
	/// </summary>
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

	/// <summary>
	/// How long a created or changed file that another program holds open is waited
	/// for before it is reported as locked; zero by default.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// <para>
	/// Zero reports every change as soon as its debounce
	/// ends and never opens the file. A greater value holds a change back while the file does not open for reading,
	/// because the program that saves it may still hold it, and probes again after each
	/// <see cref="DispatchDebounceDelay"/>. The change is reported once the file opens, and a file that stays locked
	/// until the wait runs out is reported in <see cref="FileChangeBatch.Changes"/> as well, and
	/// <see cref="FileChangeBatch.LockedChanges"/> names it, so a host that reads the file finds that another program
	/// still holds it.
	/// </para>
	/// <para>
	/// The probe opens the file for reading and allows other readers, writers and deleters, so it fails
	/// only while a program holds the file without read sharing. It never opens a file that a cloud provider
	/// keeps online only, because reading it would download it.
	/// </para>
	/// </remarks>
	public TimeSpan MaxLockedFileWait
	{
		get => _maxLockedFileWait;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
			_maxLockedFileWait = value;
		}
	}

	/// <summary>
	/// Whether a rename that the watcher sees is reported as one <see cref="FileChangeKind.Renamed"/> change
	/// instead of a deletion of the old path and a creation of the new path; <see langword="false"/> by default.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host that moves an open document to the new path turns it on. A host that switches
	/// over <see cref="FileChangeKind"/> and was written for three kinds keeps working with it off.
	/// </para>
	/// <para>
	/// A renamed change is a promise, and its absence is not: the watcher reports
	/// one only for a rename that it saw as one event and whose two names both match a watch specification
	/// of the same <see cref="FileWatchSpecification.IncludeSubdirectories"/> value. A rename into the watched
	/// set is a creation and a rename out of it is a deletion, as they are with the option off. A rename that is lost
	/// to a buffer overflow, a snapshot reconciliation after a watcher failure, a watcher restart, or a change
	/// of letter case only is reported as the deletion and the creation. The changes of a debounce window coalesce
	/// around the rename, so a chain of renames reports one change from the first old path to the last new path,
	/// unless the chain crosses another pending rename, as a swap of two names does, which reports the changed files.
	/// </para>
	/// <para>
	/// A host that handles the kind expects the following. On Windows only a rename inside one folder pairs, and a move
	/// between folders arrives as a deletion and a creation. The new path can be a file the host already knows,
	/// which the rename replaced, so the host treats it as a replacement. The old path can be one the host
	/// does not know, which the host treats as a creation.
	/// </para>
	/// <para>
	/// A renamed change says that the file moved, not that it holds what the host last read. A host that keeps a
	/// document across a rename checks the new file against what it loaded (its time stamp and length), or reloads
	/// the document when it has no edits, because the host's read of the old path can come after the move.
	/// </para>
	/// </remarks>
	public bool ReportRenames { get; init; }

	/// <summary>
	/// The size in bytes of the buffer the operating system keeps for each native watcher; 64 KiB by default.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is below 4 KiB or above 64 KiB.</exception>
	/// <exception cref="ArgumentException">The value is no multiple of 4 KiB.</exception>
	/// <remarks>
	/// A larger buffer survives a burst of changes on a large folder, and a buffer that overflows is reported
	/// as a watcher failure. Windows applies the size in full, and other platforms treat it as a hint.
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
