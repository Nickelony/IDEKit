namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// What the steps of one <see cref="FileWatchSupervisor"/> need from their surroundings: the root, the owner's hooks and the engines.
/// </summary>
internal sealed class SupervisorContext
{
	// The tracker is created on first use, not in the constructor: the owner may construct the supervisor
	// from its own constructor, and the tracker factory can be a supplied delegate, so nothing reads the tracker
	// during construction and no supplied code runs before the owner is fully constructed.
	private readonly Lazy<IFileSnapshotTracker> _snapshotTracker;

	internal SupervisorContext(
		FileWatchSupervisorSpecification specification,
		FileWatchSupervisorHooks hooks,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		Action<IFileWatcher, Exception?> onWatcherFailed,
		CancellationTokenSource lifetime,
		ILogger logger
	)
	{
		RootFolderPath = specification.RootFolderPath;
		DisplayName = specification.DisplayName;
		FileWatcherFactory = specification.FileWatcherFactory;
		IsEnabled = hooks.IsEnabled;
		IsOwnerDisposed = hooks.IsDisposed;
		ReportFailure = hooks.ReportFailure;
		DispatchAsync = dispatchAsync;
		OnWatcherFailed = onWatcherFailed;
		LifetimeToken = lifetime.Token;
		Logger = logger;

		ObserveBackgroundTask = hooks.ObserveBackgroundTask ?? LogBackgroundFault;

		_snapshotTracker = new Lazy<IFileSnapshotTracker>(() =>
			specification.FileSnapshotTrackerFactory(specification.RootFolderPath, specification.WatchSpecifications)
		);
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
	/// The token that disposal cancels, so a capture that is walking the root folder stops instead of finishing for a supervisor nobody reads.
	/// It is copied before its source is disposed, because a token of a disposed source stays valid but its source does not.
	/// </summary>
	internal CancellationToken LifetimeToken { get; }

	internal TimeProvider Clock { get; set; } = TimeProvider.System;

	internal ILogger Logger { get; }

	internal IFileSnapshotTracker SnapshotTracker => _snapshotTracker.Value;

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

	/// <summary>Logs the fault of a background task as a warning, which is what an owner without an observer hook gets.</summary>
	/// <param name="task">The background task of the supervisor.</param>
	/// <param name="description">What the task does, as the owner reads it in a log line.</param>
	private void LogBackgroundFault(Task task, string description) =>
		_ = TaskFaultObserver.ObserveAsync(task, exception => Logger.LogWarning(exception, "{Description} failed.", description));
}
