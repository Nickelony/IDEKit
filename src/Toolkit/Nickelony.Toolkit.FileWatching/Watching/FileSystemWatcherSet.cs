namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Owns the native file-system watchers of one <see cref="FileWatcher"/>, wires their events to its callbacks,
/// and stops them together.
/// </summary>
/// <remarks>
/// Every member takes the set's lock. The activation callbacks run under it, so a watcher
/// error that a starting watcher raises is handled only after the activation finished. The set starts one unfiltered
/// watcher per <see cref="FileWatchSpecification.IncludeSubdirectories"/> value and filters file names in managed code,
/// because each <see cref="FileSystemWatcher"/> holds its own OS handle and buffer, and before .NET 11 its own inotify
/// instance on Linux against a small per-user limit.
/// </remarks>
internal sealed class FileSystemWatcherSet
{
	private readonly string _rootFolderPath;
	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly Action<string, FileChangeKind> _queueChange;
	private readonly Action<string, string>? _queueRename;
	private readonly Action<Exception?, FileSystemWatcher> _handleError;
	private readonly Func<string, FileWatchSpecification, FileSystemWatcher> _createFileSystemWatcher;
	private readonly ILogger _logger;
	private readonly int _bufferSize;
	private readonly List<FileSystemWatcher> _watchers = [];
	private readonly object _syncRoot = new();

	/// <param name="rootFolderPath">The root folder that each watcher observes.</param>
	/// <param name="pathComparison">
	/// The comparison that decides whether file-name casing matters when an event's file name is matched.
	/// </param>
	/// <param name="queueChange">Queues one changed file for the next dispatch.</param>
	/// <param name="handleError">Handles an error that a registered watcher raised, naming the watcher.</param>
	/// <param name="createFileSystemWatcher">
	/// Creates the file-system watcher of one scope, or <see langword="null"/> for the built-in one. The set passes
	/// the scope specification: the filter <c>*</c> with the <see cref="FileWatchSpecification.IncludeSubdirectories"/>
	/// value the scope shares.
	/// </param>
	/// <param name="bufferSize">The internal buffer size in bytes that each watcher is given.</param>
	/// <param name="logger">The logger instance.</param>
	/// <param name="queueRename">
	/// Queues the rename of one file from its old path to its new path, or <see langword="null"/> to report a rename
	/// as the deletion of the old path and the creation of the new path.
	/// </param>
	internal FileSystemWatcherSet(
		string rootFolderPath,
		LocalPathComparisonPolicy pathComparison,
		Action<string, FileChangeKind> queueChange,
		Action<Exception?, FileSystemWatcher> handleError,
		Func<string, FileWatchSpecification, FileSystemWatcher>? createFileSystemWatcher,
		int bufferSize,
		ILogger logger,
		Action<string, string>? queueRename = null
	)
	{
		_bufferSize = bufferSize;
		_rootFolderPath = rootFolderPath;
		_pathComparison = pathComparison;
		_queueChange = queueChange;
		_queueRename = queueRename;
		_handleError = handleError;
		_createFileSystemWatcher = createFileSystemWatcher ?? CreateBuiltInWatcher;
		_logger = logger;
	}

	/// <summary>The number of active file-system watchers.</summary>
	internal int Count
	{
		get
		{
			lock (_syncRoot)
				return _watchers.Count;
		}
	}

	/// <summary>Reports whether a watcher belongs to the current set.</summary>
	/// <param name="watcher">The watcher that raised an error.</param>
	/// <returns>
	/// <see langword="false"/> for a watcher that a later activation or a stop superseded, because its errors belong
	/// to a set that was replaced.
	/// </returns>
	internal bool Contains(FileSystemWatcher watcher)
	{
		lock (_syncRoot)
			return _watchers.Contains(watcher);
	}

	/// <summary>Creates, registers and activates the file-system watchers that cover the specifications.</summary>
	/// <param name="specifications">The specifications to watch.</param>
	/// <param name="isDisposed">Reports whether the owner is disposed, which ends the activation.</param>
	/// <param name="onRegistered">
	/// Invoked for each watcher after it is registered and before it starts raising events, or <see langword="null"/>.
	/// </param>
	/// <param name="onActivated">Invoked under the set's lock once every watcher is active.</param>
	/// <returns>How the activation ended.</returns>
	/// <remarks>
	/// Each watcher is registered before it starts raising events: the error handler ignores errors from watchers
	/// that are not registered, so activating a not-yet-registered watcher could drop its failure and leave a dead
	/// registration behind.
	/// </remarks>
	internal FileSystemWatcherActivationOutcome Activate(
		IReadOnlyList<FileWatchSpecification> specifications,
		Func<bool> isDisposed,
		Action<FileSystemWatcher>? onRegistered,
		Action onActivated
	)
	{
		lock (_syncRoot)
		{
			if (isDisposed())
				return FileSystemWatcherActivationOutcome.Disposed;

			if (_watchers.Count > 0)
				return FileSystemWatcherActivationOutcome.AlreadyRunning;

			List<WatchScope> scopes = BuildScopes(specifications);

			// The recursive watcher runs first, so a root-only watcher never leaves a name to a watcher that is not raising yet.
			if (_queueRename is not null)
				scopes = [.. scopes.OrderByDescending(static scope => scope.Native.IncludeSubdirectories)];

			for (int i = 0; i < scopes.Count; i++)
			{
				FileSystemWatcher watcher = CreateWatcher(scopes[i]);

				_watchers.Add(watcher);
				onRegistered?.Invoke(watcher);
				watcher.EnableRaisingEvents = true;

				// A watcher error raised while it was starting already stopped and cleared the set and notified
				// the owner; stop starting scopes instead of resurrecting a set the owner was told failed.
				if (_watchers.Count == 0)
					return FileSystemWatcherActivationOutcome.FailedDuringActivation;
			}

			// Disposal marks the owner disposed under its notification lock and then waits for this lock, so it can
			// win the race after the entry check; report the disposal instead of claiming a start that the disposal
			// tears down as soon as this lock is released.
			if (isDisposed())
				return FileSystemWatcherActivationOutcome.Disposed;

			onActivated();
			return FileSystemWatcherActivationOutcome.Started;
		}
	}

	/// <summary>Stops and disposes all active file-system watchers.</summary>
	/// <remarks>
	/// Disposing the watchers synchronously from an error callback is safe
	/// on .NET 8: <see cref="FileSystemWatcher"/> raises <c>Error</c> on a thread-pool callback that <c>Dispose</c>
	/// does not join. The stop stays synchronous so the owner's failure callback always observes an already-stopped set
	/// and can recreate it immediately.
	/// </remarks>
	internal void StopAll()
	{
		List<FileSystemWatcher> watchersToDispose;

		lock (_syncRoot)
		{
			if (_watchers.Count == 0)
				return;

			watchersToDispose = [.. _watchers];
			_watchers.Clear();
		}

		for (int i = watchersToDispose.Count - 1; i >= 0; i--)
			DisposeBestEffort(watchersToDispose[i]);
	}

	/// <summary>Creates and configures a file-system watcher for one scope without starting it.</summary>
	/// <param name="scope">
	/// The native specification and the specifications that decide which events are forwarded.
	/// </param>
	/// <returns>The configured, not yet activated file-system watcher.</returns>
	/// <remarks>
	/// The notify filter and buffer size are applied on every platform but interpreted with full
	/// fidelity only on Windows; on other platforms they are best-effort hints, and a native overflow or watch
	/// failure still surfaces through <see cref="FileSystemWatcher.Error"/>. Correctness never depends on the buffer
	/// size because a reported failure resynchronizes the root folder, and the caller registers the watcher
	/// before activating it so a failure raised while it starts is never treated as an unknown (superseded) watcher.
	/// </remarks>
	private FileSystemWatcher CreateWatcher(WatchScope scope)
	{
		FileSystemWatcher watcher = _createFileSystemWatcher(_rootFolderPath, scope.Native);

		try
		{
			watcher.IncludeSubdirectories = scope.Native.IncludeSubdirectories;

			watcher.NotifyFilter =
				NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.DirectoryName | NotifyFilters.Size;

			// A larger buffer gives the internal change buffer headroom for bursty writes on large folders; the watcher reports
			// a buffer overflow through its Error event, which is handled as a watcher failure.
			watcher.InternalBufferSize = _bufferSize;

			watcher.Created += (_, e) => QueueMatching(scope, e.FullPath, FileChangeKind.Created);
			watcher.Changed += (_, e) => QueueMatching(scope, e.FullPath, FileChangeKind.Changed);
			watcher.Deleted += (_, e) => QueueMatching(scope, e.FullPath, FileChangeKind.Deleted);

			// The raising instance is captured so an error callback that was already queued when this watcher was
			// superseded cannot stop a replacement watcher set created by a later Start call.
			watcher.Error += (_, e) => _handleError(e.GetException(), watcher);

			watcher.Renamed += (_, e) =>
			{
				// The unfiltered watcher raises every rename in its scope; forward only the endpoints that a specification
				// of the scope matches, so a rename out of the watched set cannot forward an unmatched create. The check
				// uses the same simple wildcard grammar as the snapshot walk.
				bool oldMatches = scope.Matches(e.OldFullPath, _pathComparison);
				bool newMatches = scope.Matches(e.FullPath, _pathComparison);

				// With renames on, the root-only watcher leaves each name that the recursive watcher matches to that watcher,
				// so a covered name has one complete stream. A rename with one covered name reports its other name as a deletion
				// or a creation, because the recursive watcher reports the covered name alone.
				oldMatches &= !IsCovered(scope, e.OldFullPath);
				newMatches &= !IsCovered(scope, e.FullPath);

				// A rename that both names match is one change when the owner asked for it. A rename of letter case only
				// stays the deletion and the creation, which the buffer keeps observable.
				if (oldMatches && newMatches && _queueRename is not null && !_pathComparison.Comparer.Equals(e.OldFullPath, e.FullPath))
				{
					_queueRename(e.OldFullPath, e.FullPath);
					return;
				}

				if (oldMatches)
					_queueChange(e.OldFullPath, FileChangeKind.Deleted);

				if (newMatches)
					_queueChange(e.FullPath, FileChangeKind.Created);
			};

			return watcher;
		}
		catch
		{
			// A watcher that failed configuration is not registered yet; dispose it here so a partially
			// constructed instance cannot leak its 64 KiB internal buffer.
			DisposeBestEffort(watcher);
			throw;
		}
	}

	private void QueueMatching(WatchScope scope, string fullPath, FileChangeKind kind)
	{
		if (scope.Matches(fullPath, _pathComparison) && !IsCovered(scope, fullPath))
			_queueChange(fullPath, kind);
	}

	// A recursive watcher also sees the root, and the two watchers raise their events on their own threads, so a name that
	// both report can arrive twice and out of order. With renames on, the root-only watcher leaves such a name to the
	// recursive one; with renames off the set keeps both streams as it always did.
	private bool IsCovered(WatchScope scope, string fullPath) =>
		_queueRename is not null && scope.Covering is { } covering && covering.Matches(fullPath, _pathComparison);

	private static List<WatchScope> BuildScopes(IReadOnlyList<FileWatchSpecification> specifications)
	{
		var scopes = new List<WatchScope>();

		foreach (IGrouping<bool, FileWatchSpecification> group in specifications.GroupBy(static specification => specification.IncludeSubdirectories))
			scopes.Add(new WatchScope(new FileWatchSpecification("*", group.Key), [.. group]));

		WatchScope? recursiveScope = scopes.Find(static scope => scope.Native.IncludeSubdirectories);

		// The root-only scope knows the recursive scope that covers it, so a rename that both report is queued once.
		return recursiveScope is null
			? scopes
			: [.. scopes.Select(scope => scope.Native.IncludeSubdirectories ? scope : scope with { Covering = recursiveScope })];
	}

	private static FileSystemWatcher CreateBuiltInWatcher(string rootFolderPath, FileWatchSpecification specification) =>
		new(rootFolderPath, specification.Filter);

	private void DisposeBestEffort(FileSystemWatcher watcher)
	{
		try
		{
			watcher.Dispose();
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "Failed to dispose file watcher resource '{ResourceName}'.", nameof(FileSystemWatcher));
		}
	}

	/// <summary>
	/// One native watcher: the specification it is created with and the specifications whose file names it forwards.
	/// </summary>
	/// <param name="Native">The specification the native watcher is created with.</param>
	/// <param name="Members">The specifications that decide which events of the watcher are forwarded.</param>
	private sealed record WatchScope(FileWatchSpecification Native, FileWatchSpecification[] Members)
	{
		/// <summary>
		/// The recursive scope that sees
		/// every event of this root-only scope too, or <see langword="null"/> for a recursive scope and when the set
		/// has no recursive scope.
		/// </summary>
		internal WatchScope? Covering { get; init; }

		internal bool Matches(string filePath, LocalPathComparisonPolicy pathComparison)
		{
			for (int i = 0; i < Members.Length; i++)
			{
				if (Members[i].MatchesFileName(filePath, pathComparison))
					return true;
			}

			return false;
		}
	}
}

/// <summary>Classifies how the activation of a <see cref="FileSystemWatcherSet"/> ended.</summary>
internal enum FileSystemWatcherActivationOutcome
{
	/// <summary>Every watcher is active.</summary>
	Started,

	/// <summary>The owner was disposed before or during the activation.</summary>
	Disposed,

	/// <summary>The set already holds active watchers.</summary>
	AlreadyRunning,

	/// <summary>A watcher error raised during the activation already stopped the set and notified the owner.</summary>
	FailedDuringActivation,
}
