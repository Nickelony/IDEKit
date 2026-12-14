using System.Collections.ObjectModel;

namespace Nickelony.Toolkit.FileWatching;

/// <summary>Watches a root folder for configured file patterns and forwards coalesced changes to the owner.</summary>
/// <remarks>
/// A failed dispatch is retried with bounded exponential backoff; when the attempt limit
/// is reached the pending changes are dropped, the watchers stop, and the owner is notified once so it can dispose
/// this watcher and create a replacement. If creation or activation fails, this instance is disposed
/// and recovery likewise needs a replacement. Disposal is idempotent, can be initiated from any context
/// (including the callbacks), and does not wait for in-flight dispatch. The full lifecycle and its rationale live
/// in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FileWatchingGuide.md">file-watching guide</see>.
/// </remarks>
public sealed class FileWatcher : IFileWatcher, IAsyncDisposable
{
	private readonly ILogger _logger;

	// Watcher registration state.
	private readonly string _rootFolderPath;
	private readonly ReadOnlyCollection<FileWatchSpecification> _watchSpecifications;
	private readonly FileSystemWatcherSet _nativeWatchers;
	private readonly Action<FileWatcher, Exception?>? _onWatcherFailed;

	private int _watcherFailureReported;

	// Dispatch and disposal lifecycle state. Disposal marks the watcher disposed under the notification lock and
	// then stops it without waiting: the lifetime token is canceled so an in-flight dispatch can observe disposal.
	private readonly FileChangeDebouncer _changeDebouncer;
	private readonly FileChangeDispatcher _dispatcher;
	private readonly CancellationTokenSource _lifetimeCts = new();

	// Serializes disposal against the failure notification so the owner callback cannot run after disposal returned.
	private readonly object _notificationSyncRoot = new();

	private volatile bool _isDisposed;

	// 0 = not disposing, 1 = disposing.
	private int _disposeStarted;

	/// <summary>
	/// Creates a watcher of the files below <paramref name="rootFolderPath"/> that match the specifications.
	/// </summary>
	/// <param name="rootFolderPath">The root folder to watch.</param>
	/// <param name="dispatchAsync">
	/// The callback that forwards coalesced changes to the owner. It runs on a thread-pool thread, one call at a time for
	/// this watcher.
	/// </param>
	/// <param name="watchSpecifications">
	/// The explicit file patterns that should be watched under the root folder. The list is copied on assignment.
	/// </param>
	/// <param name="onWatcherFailed">
	/// The callback that reports a watcher failure to the owner. It runs on a thread-pool thread under the watcher's
	/// notification lock, so it returns promptly and leaves long work to a background task.
	/// </param>
	/// <param name="options">
	/// The debounce, retry and buffer choices, or <see langword="null"/> for <see cref="FileWatcherOptions.Default"/>.
	/// </param>
	/// <param name="pathComparison">
	/// The comparison that decides whether file-name casing matters,
	/// or <see langword="null"/> for the current platform's.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/>, <paramref name="dispatchAsync"/> or <paramref name="watchSpecifications"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="watchSpecifications"/> is one of the following:
	/// <list type="bullet">
	/// <item><description>Empty.</description></item>
	/// <item>
	/// <description>
	/// A list with a filter that is <see langword="null"/>, empty, whitespace-only, <c>.</c>, <c>..</c>, rooted,
	/// or contains a directory separator.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	public FileWatcher(
		string rootFolderPath,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		IReadOnlyList<FileWatchSpecification> watchSpecifications,
		Action<FileWatcher, Exception?>? onWatcherFailed = null,
		FileWatcherOptions? options = null,
		LocalPathComparisonPolicy? pathComparison = null,
		ILogger? logger = null
	)
		: this(
			rootFolderPath,
			dispatchAsync,
			watchSpecifications,
			createFileSystemWatcher: null,
			options: options ?? FileWatcherOptions.Default,
			onWatcherFailed,
			pathComparison,
			logger
		) { }

	/// <param name="rootFolderPath">The root folder to watch.</param>
	/// <param name="dispatchAsync">The callback that forwards coalesced changes to the owner.</param>
	/// <param name="watchSpecifications">
	/// The explicit file patterns that should be watched under the root folder.
	/// </param>
	/// <param name="createFileSystemWatcher">
	/// Creates the file-system watcher of one scope from its synthesized specification, so a test can force
	/// the creation to fail.
	/// </param>
	/// <param name="options">
	/// The debounce, retry and buffer choices, or <see langword="null"/> for <see cref="FileWatcherOptions.Default"/>.
	/// </param>
	internal FileWatcher(
		string rootFolderPath,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		IReadOnlyList<FileWatchSpecification> watchSpecifications,
		Func<string, FileWatchSpecification, FileSystemWatcher> createFileSystemWatcher,
		FileWatcherOptions? options = null
	)
		: this(
			rootFolderPath,
			dispatchAsync,
			watchSpecifications,
			createFileSystemWatcher,
			options: options ?? FileWatcherOptions.Default,
			onWatcherFailed: null,
			pathComparison: null,
			logger: null
		) { }

	private FileWatcher(
		string rootFolderPath,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		IReadOnlyList<FileWatchSpecification> watchSpecifications,
		Func<string, FileWatchSpecification, FileSystemWatcher>? createFileSystemWatcher,
		FileWatcherOptions options,
		Action<FileWatcher, Exception?>? onWatcherFailed,
		LocalPathComparisonPolicy? pathComparison,
		ILogger? logger
	)
	{
		ArgumentNullException.ThrowIfNull(rootFolderPath);
		ArgumentNullException.ThrowIfNull(dispatchAsync);
		ArgumentNullException.ThrowIfNull(watchSpecifications);
		ArgumentNullException.ThrowIfNull(options);

		if (watchSpecifications.Count == 0)
			throw new ArgumentException("At least one watch specification is required.", nameof(watchSpecifications));

		for (int i = 0; i < watchSpecifications.Count; i++)
			FileWatchSpecification.Validate(watchSpecifications[i], nameof(watchSpecifications));

		_logger = logger ?? NullLogger.Instance;

		_rootFolderPath = rootFolderPath;
		_watchSpecifications = Array.AsReadOnly([.. watchSpecifications]);
		_onWatcherFailed = onWatcherFailed;

		_nativeWatchers = new FileSystemWatcherSet(
			rootFolderPath,
			pathComparison: pathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform,
			QueueChange,
			handleError: HandleWatcherFailure,
			createFileSystemWatcher,
			bufferSize: options.BufferSize,
			logger: _logger,
			queueRename: options.ReportRenames ? QueueRename : null
		);

		// Changes within the debounce delay of each other coalesce into one dispatch, but a sustained edit stream still dispatches at least once
		// per maximum dispatch delay. A failed dispatch is retried with the debounce delay as the base of its exponential backoff.
		_changeDebouncer = new FileChangeDebouncer(
			debounceDelay: options.DispatchDebounceDelay,
			maxDispatchDelay: options.MaxDispatchDelay,
			dispatchPendingChanges: () => _ = DispatchPendingChangesAsync(),
			pathComparison: pathComparison
		);

		_dispatcher = new FileChangeDispatcher(
			debouncer: _changeDebouncer,
			dispatchAsync,
			isDisposed: () => _isDisposed,
			retryBaseDelay: options.DispatchDebounceDelay,
			maxDispatchAttempts: options.MaxDispatchAttempts,
			onRetriesExhausted: HandleDispatchRetriesExhausted,
			rootFolderPath,
			logger: _logger,
			lifetimeToken: _lifetimeCts.Token,
			lockedFileGate: options.MaxLockedFileWait > TimeSpan.Zero ? new LockedFileGate(options.MaxLockedFileWait, pathComparison) : null
		);
	}

	/// <summary>
	/// The internal test hooks at the start path's nondeterministic seams, or <see cref="FileWatcherTestHooks.None"/>.
	/// </summary>
	/// <remarks>
	/// Internal and reachable only through <c>InternalsVisibleTo</c>; production leaves the default, so every hook
	/// branch is skipped.
	/// </remarks>
	internal FileWatcherTestHooks TestHooks { get; init; } = FileWatcherTestHooks.None;

	/// <summary>The number of active file-system watchers.</summary>
	/// <remarks>
	/// Internal diagnostic view; not part of the supported surface.
	/// </remarks>
	internal int ActiveWatcherCount => _nativeWatchers.Count;

	/// <remarks>
	/// A disposed watcher stops watching the root folder and cannot be restarted.
	/// </remarks>
	internal bool IsDisposed => _isDisposed;

	/// <summary>
	/// Starts watching the configured folder for external file changes and reports the startup result.
	/// </summary>
	/// <returns>
	/// The watcher startup result, carrying the outcome and the startup exception when a start failed.
	/// </returns>
	/// <remarks>
	/// Only a <see cref="FileWatcherStartOutcome.Failed"/>
	/// result disposes this watcher instance, so later retries should use a replacement watcher;
	/// a <see cref="FileWatcherStartOutcome.RootUnavailable"/> result leaves the instance startable
	/// once the root exists.
	/// </remarks>
	public FileWatcherStartResult Start()
	{
		if (_isDisposed)
			return new(FileWatcherStartOutcome.Disposed, null);

		try
		{
			if (!Directory.Exists(_rootFolderPath))
			{
				_logger.LogDebug("File watcher start skipped because '{RootFolder}' does not exist.", _rootFolderPath);
				return new(FileWatcherStartOutcome.RootUnavailable, null);
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "Failed to validate the root folder for '{RootFolder}' before starting the file watcher.", _rootFolderPath);

			Dispose();

			return new(FileWatcherStartOutcome.Failed, exception);
		}

		try
		{
			FileSystemWatcherActivationOutcome activation = _nativeWatchers.Activate(
				specifications: _watchSpecifications,
				isDisposed: () => _isDisposed,
				onRegistered: TestHooks.WatcherActivation,
				onActivated: ResetFailureTracking
			);

			switch (activation)
			{
				case FileSystemWatcherActivationOutcome.Disposed:
					return new(FileWatcherStartOutcome.Disposed, null);

				case FileSystemWatcherActivationOutcome.AlreadyRunning:
					return new(FileWatcherStartOutcome.AlreadyRunning, null);

				case FileSystemWatcherActivationOutcome.FailedDuringActivation:
					Dispose();
					return new(FileWatcherStartOutcome.Failed, null);

				default:
					return new(FileWatcherStartOutcome.Started, null);
			}
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "Failed to start the file watcher for '{RootFolder}'.", _rootFolderPath);

			Dispose();

			return new(FileWatcherStartOutcome.Failed, exception);
		}
	}

	/// <summary>Stops watching and releases the watcher without waiting for in-flight dispatch operations.</summary>
	/// <remarks>
	/// Disposal is idempotent and non-blocking: changes that are still buffered or scheduled for a retry are dropped,
	/// and the dispatch cancellation token is canceled so in-flight callbacks can observe disposal.
	/// The lifetime token source and the dispatch gate are deliberately not disposed: an in-flight dispatch
	/// may still be waiting on the gate or passing the token to its callback, and disposal must not fault
	/// it with an <see cref="ObjectDisposedException"/>. These objects become garbage together with the watcher
	/// once the in-flight operation releases them. See the class remarks for the shared disposal contract.
	/// </remarks>
	public void Dispose()
	{
		if (!TryBeginDispose())
			return;

		CancelLifetimeToken();
		_nativeWatchers.StopAll();
		_changeDebouncer.Stop();
		_changeDebouncer.Dispose();
	}

	/// <summary>Stops watching and releases the watcher without waiting for in-flight dispatch operations.</summary>
	/// <remarks>
	/// See the class remarks for the shared disposal contract.
	/// </remarks>
	public ValueTask DisposeAsync()
	{
		Dispose();
		return ValueTask.CompletedTask;
	}

	/// <summary>Queues a single file change for the next debounced dispatch.</summary>
	/// <param name="filePath">The changed file path.</param>
	/// <param name="kind">The change kind.</param>
	internal void QueueChange(string filePath, FileChangeKind kind)
	{
		if (_isDisposed)
			return;

		if (!LocalPath.TryNormalize(filePath, out string normalizedFilePath))
		{
			_logger.LogDebug("File watcher ignored a change for '{FilePath}' because the path could not be normalized.", filePath);
			return;
		}

		_changeDebouncer.Queue(normalizedFilePath, kind);
	}

	/// <summary>Queues the rename of one file as a single change for the next debounced dispatch.</summary>
	/// <param name="oldFilePath">The path the file had.</param>
	/// <param name="newFilePath">The path the file has now.</param>
	/// <remarks>
	/// A path that cannot be normalized cannot join a rename, so the endpoint
	/// that can be normalized is queued as the deletion of the old path or the creation of the new path,
	/// as without <see cref="FileWatcherOptions.ReportRenames"/>.
	/// </remarks>
	internal void QueueRename(string oldFilePath, string newFilePath)
	{
		if (_isDisposed)
			return;

		if (LocalPath.TryNormalize(oldFilePath, out string normalizedOldFilePath) && LocalPath.TryNormalize(newFilePath, out string normalizedNewFilePath))
		{
			_changeDebouncer.QueueRename(normalizedOldFilePath, normalizedNewFilePath);
			return;
		}

		QueueChange(oldFilePath, FileChangeKind.Deleted);
		QueueChange(newFilePath, FileChangeKind.Created);
	}

	/// <summary>Dispatches any currently pending changes through the watcher's dispatcher.</summary>
	/// <remarks>
	/// A root folder that is gone, because it was deleted or renamed, keeps its native watchers running,
	/// and they report changes under paths that are gone. A batch that finds the root missing is dropped and reported
	/// as a watcher failure instead, so the owner replaces the watcher.
	/// </remarks>
	internal Task DispatchPendingChangesAsync()
	{
		if (_isDisposed || _changeDebouncer.IsEmpty || Directory.Exists(_rootFolderPath))
			return _dispatcher.DispatchPendingAsync();

		_ = _changeDebouncer.DrainBatch();
		HandleWatcherFailure(new DirectoryNotFoundException($"The watched folder \"{_rootFolderPath}\" no longer exists."));

		return Task.CompletedTask;
	}

	/// <summary>Stops all active watchers and reports the failure to the owner once.</summary>
	/// <param name="exception">The watcher error, if one was provided.</param>
	/// <param name="watcher">
	/// The file-system watcher that raised the error, or <see langword="null"/> when the caller
	/// does not know it. An error raised by a watcher that is not registered is ignored, because it belongs
	/// to a watcher set that was superseded or stopped.
	/// </param>
	internal void HandleWatcherFailure(Exception? exception, FileSystemWatcher? watcher = null)
	{
		if (_isDisposed)
			return;

		if (watcher is not null && !_nativeWatchers.Contains(watcher))
			return;

		_nativeWatchers.StopAll();

		if (_isDisposed)
			return;

		if (Interlocked.Exchange(ref _watcherFailureReported, 1) != 0)
			return;

		_logger.LogWarning(
			exception,
			"File watcher encountered an internal error for '{RootFolder}' and stopped watching until the owner handles recovery.",
			_rootFolderPath
		);

		RaiseWatcherFailure(exception);
	}

	/// <summary>
	/// Clears the failure latch and the dispatch failure count once a start succeeded, under the set's lock.
	/// </summary>
	/// <remarks>
	/// A failure that the new watchers raise is handled only after the activation released that lock,
	/// so it cannot be cleared by this reset.
	/// </remarks>
	private void ResetFailureTracking()
	{
		Interlocked.Exchange(ref _watcherFailureReported, 0);
		_dispatcher.ResetFailureCount();

		_logger.LogDebug("Started file watcher for '{RootFolder}' with {Count} watcher(s).", _rootFolderPath, _nativeWatchers.Count);
	}

	/// <summary>Stops watching and notifies the owner once, after a batch used up its dispatch attempts.</summary>
	/// <param name="exception">The last dispatch failure.</param>
	/// <param name="consecutiveDispatchFailures">The number of consecutive dispatch failures.</param>
	/// <param name="droppedChangeCount">The number of pending changes that were dropped.</param>
	private void HandleDispatchRetriesExhausted(Exception exception, int consecutiveDispatchFailures, int droppedChangeCount)
	{
		// Delivery does not wait on an owner reaction: the batch is dropped and the watchers stop; the
		// owner callback fires only once per failure sequence because a watcher error that runs concurrently
		// may already have reported the same sequence.
		_nativeWatchers.StopAll();

		if (Interlocked.Exchange(ref _watcherFailureReported, 1) == 0)
		{
			_logger.LogWarning(
				exception,
				"File watcher dispatch failed for '{RootFolder}' {FailureCount} times in a row; the {Count} pending change(s) were dropped and the owner is notified so the watcher can be replaced.",
				_rootFolderPath,
				consecutiveDispatchFailures,
				droppedChangeCount
			);

			RaiseWatcherFailure(exception);
		}
		else
		{
			_logger.LogWarning(
				exception,
				"File watcher dispatch failed for '{RootFolder}' {FailureCount} times in a row; the {Count} pending change(s) were dropped and the owner was already notified for this watcher, so no new notification is raised.",
				_rootFolderPath,
				consecutiveDispatchFailures,
				droppedChangeCount
			);
		}
	}

	/// <summary>Raises the watcher failure notification and dispatches any pending batch afterwards.</summary>
	/// <param name="exception">The watcher error, if one was provided.</param>
	/// <remarks>
	/// The notification runs under the notification lock, so disposal that starts
	/// afterwards waits for a running callback and no callback can start once disposal returned; the owner may dispose
	/// this watcher from inside the callback because disposal never waits for dispatch operations.
	/// The callback therefore must not block on lengthy work such as a full enumeration of the root folder:
	/// an owner that needs one offloads it to a background task so a concurrent disposal is not held
	/// behind the notification lock.
	/// </remarks>
	private void RaiseWatcherFailure(Exception? exception)
	{
		lock (_notificationSyncRoot)
		{
			if (_isDisposed)
				return;

			try
			{
				_onWatcherFailed?.Invoke(this, exception);
			}
			catch (Exception callbackException)
			{
				_logger.LogWarning(callbackException, "File watcher failure handler threw.");
			}
		}

		// Give changes that were still pending when the failure occurred one delivery attempt after the owner
		// reacted; a disposed or replaced watcher drops them in the dispatch admission check.
		if (!_isDisposed && !_changeDebouncer.IsEmpty)
			_ = DispatchPendingChangesAsync();
	}

	/// <summary>Marks the watcher disposed once, serialized against the failure notification.</summary>
	/// <returns><see langword="true"/> when this call started disposal; otherwise, <see langword="false"/>.</returns>
	private bool TryBeginDispose()
	{
		// Setting the disposed flag under the notification lock guarantees that once disposal returned, no owner
		// failure callback is still running or can start afterwards.
		lock (_notificationSyncRoot)
		{
			if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
				return false;

			_isDisposed = true;
			return true;
		}
	}

	/// <summary>Cancels the lifetime token so in-flight dispatch operations can observe disposal.</summary>
	private void CancelLifetimeToken()
	{
		// A cancellation failure must not keep disposal from completing.
		CallbackContainment.TryCancel(
			_lifetimeCts,

			exception =>
				_logger.LogDebug(
					exception,
					"File watcher lifetime cancellation for '{RootFolder}' reported one or more callback failures.",
					_rootFolderPath
				)
		);
	}
}
