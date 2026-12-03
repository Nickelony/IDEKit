using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Watches a folder and reloads each tracked document whose file changes on disk
/// through a <see cref="FileReloadCoordinator{TDecision}"/>.
/// </summary>
/// <remarks>
/// A <see cref="FileWatchSupervisor"/> owns each watcher, so a watcher
/// error restarts the watching and replays the changes it missed. The watcher queues the changed paths and starts
/// a pass without waiting for it, because a conflict prompt would stall the watcher and a failing pass would count
/// as a failed dispatch. The coordinator serializes the passes and drains every path queued while one runs.
/// </remarks>
internal sealed class SampleFileReloader : IAsyncDisposable
{
	private readonly FileReloadCoordinator<DocumentConflictResolutionMode?> _reloads;
	private readonly IDocumentReader _documents;
	private readonly Func<string, Task> _reportAsync;
	private readonly FileWatcherFactory _watcherFactory;
	private readonly string? _ignoredFolderPath;
	private readonly ILogger _logger;
	private readonly List<FileWatchSupervisor> _supervisors = [];
	private readonly CancellationTokenSource _lifetime = new();

	private Task _lastPass = Task.CompletedTask;
	private volatile bool _isDisposed;

	/// <param name="documents">
	/// The store whose documents the hooks reload, whose path comparison the watchers share.
	/// </param>
	/// <param name="hooks">Reload a document, resolve a conflict and report a failed reload.</param>
	/// <param name="reportAsync">
	/// Reports a pass that failed outside the hooks, and a watcher that could not be restarted.
	/// </param>
	/// <param name="watcherFactory">
	/// Creates the watcher of a folder, or <see langword="null"/> for a <see cref="FileWatcher"/> over every file.
	/// </param>
	/// <param name="ignoredFolderPath">
	/// The normalized folder whose changes neither reload a document nor raise <see cref="FilesChanged"/>,
	/// such as the folder that holds the state of the watched folder, or <see langword="null"/> to react
	/// to every change.
	/// </param>
	/// <param name="logger">
	/// Receives what the watchers and the supervisor log, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleFileReloader(
		IDocumentReader documents,
		FileReloadHooks<DocumentConflictResolutionMode?> hooks,
		Func<string, Task> reportAsync,
		FileWatcherFactory? watcherFactory = null,
		string? ignoredFolderPath = null,
		ILogger? logger = null
	)
	{
		_reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(documents, hooks);
		_documents = documents;
		_reportAsync = reportAsync;
		_watcherFactory = watcherFactory ?? CreateWatcher;
		_ignoredFolderPath = ignoredFolderPath;
		_logger = logger ?? NullLogger.Instance;
	}

	/// <summary>Raised on a background thread after each batch of changes the watcher saw.</summary>
	internal event EventHandler? FilesChanged;

	/// <summary>
	/// Watches every file of a folder and its subfolders, and queues a tracked one for a reload when it changes
	/// on disk.
	/// </summary>
	/// <exception cref="IOException">The folder cannot be watched.</exception>
	internal async Task WatchFolderAsync(string folder)
	{
		FileWatchFailure? startFailure = null;

		var supervisor = new FileWatchSupervisor(
			new FileWatchSupervisorRequest(
				RootFolderPath: LocalPath.Normalize(folder),
				DisplayName: "Sample",
				// The watcher coalesces a burst of events into one batch, so the sample needs no timer of its own.
				WatchSpecifications: [new FileWatchSpecification("*", IncludeSubdirectories: true)],
				FileWatcherFactory: _watcherFactory,
				FileSnapshotTrackerFactory: CreateTracker
			),

			new FileWatchSupervisorHooks
			{
				IsEnabled = () => true,
				IsDisposed = () => _isDisposed,

				ReportFailure = failure =>
				{
					startFailure = failure;
					_ = _reportAsync($"{failure.RootFolderPath} is not watched ({failure.Code}), so changes on disk are not reloaded.");
				},

				DispatchAsync = DispatchAsync,

				ObserveBackgroundTask = (task, description) =>
					_ = TaskFaultObserver.ObserveAsync(task, exception => _ = _reportAsync($"{description} failed: {exception.Message}")),
			},

			_logger
		);

		_supervisors.Add(supervisor);
		await supervisor.EnsureWatcherStartedAsync(_lifetime.Token);

		if (!supervisor.IsWatcherActive)
			throw new IOException($"{folder} could not be watched: {startFailure?.Code ?? "the folder is missing"}.", startFailure?.Exception);
	}

	public async ValueTask DisposeAsync()
	{
		_isDisposed = true;
		await _lifetime.CancelAsync();

		foreach (FileWatchSupervisor supervisor in _supervisors)
			supervisor.Dispose();

		await _lastPass;
		_lifetime.Dispose();
	}

	private FileWatcher CreateWatcher(
		string folder,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		Action<IFileWatcher, Exception?> onWatcherFailed
	)
	{
		return new(
			rootFolderPath: folder,
			dispatchAsync,
			watchSpecifications: [new FileWatchSpecification("*", IncludeSubdirectories: true)],
			onWatcherFailed,
			pathComparison: _documents.Options.IdentityPolicy.DefaultPathComparison,
			logger: _logger
		);
	}

	private FileSnapshotTracker CreateTracker(string folder, IReadOnlyList<FileWatchSpecification> specifications)
	{
		return new(
			rootFolderPath: folder,
			watchSpecifications: specifications,
			pathComparison: _documents.Options.IdentityPolicy.DefaultPathComparison,
			logger: _logger
		);
	}

	private Task DispatchAsync(FileWatchSupervisor supervisor, FileChangeBatch batch, CancellationToken cancellationToken)
	{
		if (_isDisposed)
			return Task.CompletedTask;

		FileChange[] relevant = [.. batch.Changes.Where(change => !IsIgnored(change.FilePath))];

		if (relevant.Length > 0)
		{
			FilesChanged?.Invoke(this, EventArgs.Empty);

			// The helper skips a deleted file, which has no content to reload, and the coordinator drops a path the store does not track.
			_reloads.QueueFileChanges(new FileChangeBatch(relevant));
			_lastPass = RunPassAsync();
		}

		// The supervisor reconciles a restart against the changes applied to its snapshot, which keeps the ignored folder too, so the snapshot
		// stays the disk as it is.
		supervisor.ApplyTrackedChanges(batch.Changes);

		return Task.CompletedTask;
	}

	private bool IsIgnored(string filePath)
	{
		return _ignoredFolderPath is not null
			&& LocalPath.IsFolderOrDescendant(filePath, _ignoredFolderPath, _documents.Options.IdentityPolicy.DefaultPathComparison);
	}

	private async Task RunPassAsync()
	{
		try
		{
			await _reloads.ProcessQueuedFilesAsync(_lifetime.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Disposal stops the pass with its queue intact.
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			await _reportAsync($"Reload failed: {exception.Message}");
		}
	}
}
