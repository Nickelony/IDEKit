namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// The complete input that builds a <see cref="FileWatchSupervisor"/> for one root: the root,
/// its display name, the patterns, and the two factories that build its watcher and its snapshot tracker.
/// </summary>
/// <param name="RootFolderPath">The normalized root folder the supervisor owns.</param>
/// <param name="DisplayName">The name of the owner in log text.</param>
/// <param name="WatchSpecifications">The file patterns that the watcher and the tracker follow.</param>
/// <param name="FileWatcherFactory">
/// Builds the file watcher for this root, or <see langword="null"/> for the stock watcher.
/// </param>
/// <param name="FileSnapshotTrackerFactory">
/// Builds the snapshot tracker for this root, or <see langword="null"/> for the stock tracker.
/// </param>
/// <param name="RootRetryInterval">
/// The time between two starts while the root folder does not exist, or <see langword="null"/> to leave a missing root
/// unretried, so the watcher starts again only when the owner asks. The supervisor reports a missing root either way.
/// A value that is not positive is rejected by the supervisor constructor.
/// </param>
/// <param name="TimeProvider">
/// The clock that times <paramref name="RootRetryInterval"/> and the backoff of a faulted reconciliation dispatch,
/// or <see langword="null"/> for <see cref="System.TimeProvider.System"/>.
/// </param>
/// <param name="WatcherOptions">
/// The timing
/// and buffer choices of the stock watcher, or <see langword="null"/> for <see cref="FileWatcherOptions.Default"/>.
/// A watcher that <paramref name="FileWatcherFactory"/> builds keeps its own choices.
/// </param>
/// <remarks>
/// A factory
/// left <see langword="null"/> selects the stock type: a <see cref="FileWatcher"/> over the watch specifications,
/// and a <see cref="FileSnapshotTracker"/>, each with the <see cref="PathComparison"/> and the logger of the
/// supervisor. A host that observes another file view than the real file system supplies both factories, because the
/// two must agree on it, and a host that only compares paths by another rule sets <see cref="PathComparison"/> and
/// keeps both stock types. The first start and a recovery report a missing root once
/// through <see cref="FileWatchSupervisorHooks.ReportFailure"/> with the code <see cref="FileWatchFailureCodes.RootUnavailable"/>,
/// whatever the <see cref="RootRetryInterval"/> says, and the interval only decides whether the supervisor starts again on
/// its own. A later member arrives as an optional init-only property beside the positional ones, as
/// <see cref="PathComparison"/> did, so positional construction and deconstruction keep compiling.
/// </remarks>
public sealed record FileWatchSupervisorRequest(
	string RootFolderPath,
	string DisplayName,
	IReadOnlyList<FileWatchSpecification> WatchSpecifications,
	FileWatcherFactory? FileWatcherFactory = null,
	FileSnapshotTrackerFactory? FileSnapshotTrackerFactory = null,
	TimeSpan? RootRetryInterval = null,
	TimeProvider? TimeProvider = null,
	FileWatcherOptions? WatcherOptions = null
)
{
	/// <summary>
	/// The comparison that decides which paths are one file, which the stock watcher and the stock tracker share,
	/// or <see langword="null"/> for the current platform's.
	/// </summary>
	/// <remarks>
	/// A watcher or a tracker that a factory builds keeps its own comparison, so a host that supplies a factory passes
	/// the comparison to the object that the factory creates.
	/// </remarks>
	public LocalPathComparisonPolicy? PathComparison { get; init; }
}
