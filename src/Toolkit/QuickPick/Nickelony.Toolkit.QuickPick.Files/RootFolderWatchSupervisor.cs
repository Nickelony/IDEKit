using Nickelony.Toolkit.FileWatching;

namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>
/// Owns the file watcher of each root folder: it starts them, replaces one that fails,
/// and starts again one that could not start.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A watcher that fails while it runs is replaced at once, and a walk of the roots follows the replacement,
/// because the changes made while the root had no watcher are unknown.
/// </description>
/// </item>
/// <item>
/// <description>
/// A watcher that cannot start is tried again by a later query, no sooner than <see cref="RetryInterval"/>
/// after the last attempt of that root.
/// </description>
/// </item>
/// <item>
/// <description>
/// A failure with the same outcome and exception as the one the root reported last is not reported again.
/// </description>
/// </item>
/// <item>
/// <description>
/// A root that does not exist when its watcher fails or cannot start is reported as missing, so its owner drops
/// the files it listed.
/// </description>
/// </item>
/// </list>
/// <para>
/// The list needs file names, its own folder filter and its bound, and it reconciles by walking
/// its roots again. It therefore does not use <see cref="FileWatchSupervisor"/>, which reconciles through a snapshot
/// tracker that fingerprints file content.
/// </para>
/// <para>
/// The supervisor holds one lock for its own state and calls its owner only outside it. The owner's callbacks may run
/// on any thread.
/// </para>
/// </remarks>
internal sealed class RootFolderWatchSupervisor : IDisposable
{
	/// <summary>The shortest time between two attempts to start the watcher of one root from a query.</summary>
	internal static TimeSpan RetryInterval { get; } = TimeSpan.FromSeconds(5.0);

	private readonly string[] _rootFolderPaths;
	private readonly FileWatcherFactory _createWatcher;
	private readonly TimeProvider _timeProvider;
	private readonly Func<FileChangeBatch, Task> _handleBatchAsync;
	private readonly Action _rescan;
	private readonly Action<int> _rootMissing;
	private readonly Func<string, bool> _directoryExists;
	private readonly Action<Exception> _reportFault;
	private readonly object _syncRoot = new();
	private readonly IFileWatcher?[] _watchers;
	private readonly bool[] _isRecovering;
	private readonly long[] _lastAttempt;
	private readonly string?[] _lastReportedFailure;

	private bool _isDisposed;

	/// <param name="rootFolderPaths">The normalized root folders.</param>
	/// <param name="createWatcher">Creates the watcher of a root.</param>
	/// <param name="timeProvider">The clock that measures the retry interval.</param>
	/// <param name="handleBatchAsync">Receives the batches of changes that the watchers report.</param>
	/// <param name="rescan">Walks the roots again after a replacement watcher started.</param>
	/// <param name="rootMissing">Receives the index of a root that does not exist and has no watcher.</param>
	/// <param name="directoryExists">
	/// Tells whether a root folder exists, which decides between a missing root and a watcher that failed.
	/// </param>
	/// <param name="reportFault">Receives each failure the supervisor contained.</param>
	internal RootFolderWatchSupervisor(
		IReadOnlyList<string> rootFolderPaths,
		FileWatcherFactory createWatcher,
		TimeProvider timeProvider,
		Func<FileChangeBatch, Task> handleBatchAsync,
		Action rescan,
		Action<int> rootMissing,
		Func<string, bool> directoryExists,
		Action<Exception> reportFault
	)
	{
		_rootFolderPaths = [.. rootFolderPaths];
		_createWatcher = createWatcher;
		_timeProvider = timeProvider;
		_handleBatchAsync = handleBatchAsync;
		_rescan = rescan;
		_rootMissing = rootMissing;
		_directoryExists = directoryExists;
		_reportFault = reportFault;
		_watchers = new IFileWatcher?[_rootFolderPaths.Length];
		_isRecovering = new bool[_rootFolderPaths.Length];
		_lastAttempt = new long[_rootFolderPaths.Length];
		_lastReportedFailure = new string?[_rootFolderPaths.Length];
	}

	/// <summary>Starts the watcher of every root, so a change made while the first walk runs is reported.</summary>
	internal void StartAll()
	{
		for (int index = 0; index < _rootFolderPaths.Length; index++)
			TryStart(index);
	}

	/// <summary>
	/// Starts again the watchers that are not running, for the roots whose retry interval has passed.
	/// </summary>
	internal void RetryUnwatched()
	{
		List<int> due = [];

		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			for (int index = 0; index < _rootFolderPaths.Length; index++)
			{
				if (_watchers[index] is null && !_isRecovering[index] && _timeProvider.GetElapsedTime(_lastAttempt[index]) >= RetryInterval)
				{
					_isRecovering[index] = true;
					due.Add(index);
				}
			}
		}

		foreach (int index in due)
			StartRecovery(index);
	}

	/// <summary>Stops every watcher.</summary>
	public void Dispose()
	{
		IFileWatcher?[] watchers;

		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;
			watchers = [.. _watchers];

			Array.Clear(_watchers);
		}

		foreach (IFileWatcher? watcher in watchers)
			DisposeWatcher(watcher);
	}

	private bool TryStart(int index)
	{
		IFileWatcher? watcher = null;

		// The attempt is timed before the factory runs, so a factory that throws is held to the retry interval as well.
		lock (_syncRoot)
			_lastAttempt[index] = _timeProvider.GetTimestamp();

		try
		{
			watcher = _createWatcher(
				_rootFolderPaths[index],
				(batch, _) => _handleBatchAsync(batch),
				(failed, exception) => HandleFailure(index, failed, exception)
			);

			// The watcher is registered before it starts, so a failure it raises while starting finds its own registration.
			lock (_syncRoot)
			{
				if (_isDisposed)
				{
					DisposeWatcher(watcher);
					return false;
				}

				_watchers[index] = watcher;
			}

			FileWatcherStartResult started = watcher.Start();

			if (started.Succeeded)
			{
				lock (_syncRoot)
					_lastReportedFailure[index] = null;

				return true;
			}

			Unregister(index, watcher);
			DisposeWatcher(watcher);
			ReportStartFailure(index, started.Outcome.ToString(), started.Exception);

			return false;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			if (watcher is not null)
			{
				Unregister(index, watcher);
				DisposeWatcher(watcher);
			}

			ReportStartFailure(index, "Created", exception);

			return false;
		}
	}

	// A root that fails to start in the same way again is not worth a second report; a different failure is.
	private void ReportStartFailure(int index, string outcome, Exception? exception)
	{
		string signature = $"{outcome}|{exception?.GetType().FullName}|{exception?.Message}";
		bool isNew;

		lock (_syncRoot)
		{
			isNew = _lastReportedFailure[index] != signature;
			_lastReportedFailure[index] = signature;
		}

		if (isNew && exception is not null)
			_reportFault(exception);
	}

	private void Unregister(int index, IFileWatcher watcher)
	{
		lock (_syncRoot)
		{
			if (ReferenceEquals(_watchers[index], watcher))
				_watchers[index] = null;
		}
	}

	private void DisposeWatcher(IFileWatcher? watcher)
	{
		if (watcher is null)
			return;

		try
		{
			watcher.Dispose();
		}
		catch (Exception exception)
		{
			_reportFault(exception);
		}
	}

	private void HandleFailure(int index, IFileWatcher watcher, Exception? exception)
	{
		bool startsRecovery;

		lock (_syncRoot)
		{
			// A failure of a watcher that was already replaced, or that a disposal stopped, is stale.
			if (_isDisposed || !ReferenceEquals(_watchers[index], watcher))
				return;

			_watchers[index] = null;
			startsRecovery = !_isRecovering[index];
			_isRecovering[index] = true;
		}

		DisposeWatcher(watcher);

		if (exception is not null)
			_reportFault(exception);

		if (startsRecovery)
			StartRecovery(index);
	}

	private void StartRecovery(int index) => _ = Task.Run(() => Recover(index));

	// The changes made while a root had no watcher are unknown, so a replacement that starts is followed by a walk, and a root that is gone loses
	// its files.
	private void Recover(int index)
	{
		try
		{
			if (TryStart(index))
				_rescan();
			else if (!_directoryExists(_rootFolderPaths[index]))
				_rootMissing(index);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_reportFault(exception);
		}
		finally
		{
			lock (_syncRoot)
				_isRecovering[index] = false;
		}
	}
}
