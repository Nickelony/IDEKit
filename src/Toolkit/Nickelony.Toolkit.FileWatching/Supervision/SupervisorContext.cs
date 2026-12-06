namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// What the steps of one <see cref="FileWatchSupervisor"/> need from their surroundings: the root, the owner's hooks
/// and the engines.
/// </summary>
internal sealed class SupervisorContext
{
	// The tracker is created on first use, not in the constructor: the owner may construct the supervisor
	// from its own constructor, and the tracker factory can be a supplied delegate, so nothing reads the tracker
	// during construction and no supplied code runs before the owner is fully constructed.
	private readonly Lazy<IFileSnapshotTracker> _snapshotTracker;

	internal SupervisorContext(
		FileWatchSupervisorRequest request,
		FileWatchSupervisorHooks hooks,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		Action<IFileWatcher, Exception?> onWatcherFailed,
		CancellationTokenSource lifetime,
		ILogger logger
	)
	{
		// The stock watcher and the stock tracker share one comparison, so they cannot disagree on which paths are one file.
		LocalPathComparisonPolicy pathComparison = request.PathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform;

		RootFolderPath = request.RootFolderPath;
		DisplayName = request.DisplayName;

		FileWatcherFactory =
			request.FileWatcherFactory
			?? CreateStockWatcher(watchSpecifications: request.WatchSpecifications, options: request.WatcherOptions, pathComparison, logger);

		IsEnabled = hooks.IsEnabled;
		IsOwnerDisposed = hooks.IsDisposed;
		ReportFailure = hooks.ReportFailure;
		DispatchAsync = dispatchAsync;
		OnWatcherFailed = onWatcherFailed;
		LifetimeToken = lifetime.Token;
		Logger = logger;
		TimeProvider = request.TimeProvider ?? TimeProvider.System;

		ObserveBackgroundTask = hooks.ObserveBackgroundTask ?? LogBackgroundFault;

		FileSnapshotTrackerFactory snapshotTrackerFactory = request.FileSnapshotTrackerFactory ?? CreateStockTracker(pathComparison, logger);

		_snapshotTracker = new Lazy<IFileSnapshotTracker>(() => snapshotTrackerFactory(request.RootFolderPath, request.WatchSpecifications));
	}

	internal string RootFolderPath { get; }

	internal string DisplayName { get; }

	internal FileWatcherFactory FileWatcherFactory { get; }

	internal Func<bool> IsEnabled { get; }

	internal Func<bool> IsOwnerDisposed { get; }

	internal Action<FileWatchFailure> ReportFailure { get; }

	/// <summary>Forwards a batch to the owner, naming the supervisor that delivers it.</summary>
	internal Func<FileChangeBatch, CancellationToken, Task> DispatchAsync { get; }

	/// <summary>The failure callback that the supervisor hands to the watcher factory.</summary>
	internal Action<IFileWatcher, Exception?> OnWatcherFailed { get; }

	internal Action<Task, string> ObserveBackgroundTask { get; }

	/// <summary>
	/// The token that disposal cancels, so a capture that is walking the root folder stops instead of finishing
	/// for a supervisor nobody reads.
	/// </summary>
	/// <remarks>
	/// It is copied before its source is disposed, because a token of a disposed source stays valid but its source
	/// does not.
	/// </remarks>
	internal CancellationToken LifetimeToken { get; }

	/// <summary>The clock that times the root retry and the backoff of a faulted reconciliation dispatch.</summary>
	internal TimeProvider TimeProvider { get; }

	/// <summary>
	/// The timer that starts the watcher again while its root is missing, or <see langword="null"/> when the owner
	/// did not opt in.
	/// </summary>
	internal RootRetryTimer? RootRetry { get; set; }

	internal ILogger Logger { get; }

	internal IFileSnapshotTracker SnapshotTracker => _snapshotTracker.Value;

	private static FileWatcherFactory CreateStockWatcher(
		IReadOnlyList<FileWatchSpecification> watchSpecifications,
		FileWatcherOptions? options,
		LocalPathComparisonPolicy pathComparison,
		ILogger logger
	)
	{
		return (rootFolderPath, dispatchAsync, onWatcherFailed) =>
			new FileWatcher(rootFolderPath, dispatchAsync, watchSpecifications, onWatcherFailed, options, pathComparison, logger);
	}

	private static FileSnapshotTrackerFactory CreateStockTracker(LocalPathComparisonPolicy pathComparison, ILogger logger)
	{
		return (rootFolderPath, watchSpecifications) =>
			new FileSnapshotTracker(rootFolderPath, watchSpecifications, pathComparison, logger);
	}

	internal void DisposeWatcher(IFileWatcher? watcher, string message)
	{
		if (watcher is null)
			return;

		try
		{
			watcher.Dispose();
		}
		catch (Exception exception)
		{
			Logger.LogDebug(exception, "{Message}", message);
		}
	}

	/// <summary>
	/// Logs the fault of a background task as a warning, which is what an owner without an observer hook gets.
	/// </summary>
	/// <param name="task">The background task of the supervisor.</param>
	/// <param name="description">What the task does, as the owner reads it in a log line.</param>
	private void LogBackgroundFault(Task task, string description) =>
		_ = TaskFaultObserver.ObserveAsync(task, exception => Logger.LogWarning(exception, "{Description} failed.", description));
}
