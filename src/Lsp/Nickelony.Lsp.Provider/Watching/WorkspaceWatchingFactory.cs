namespace Nickelony.Lsp.Provider;

/// <summary>
/// Creates the file watcher and the snapshot tracker of a workspace root: from the replacement factory
/// when one is given, otherwise the framework default.
/// </summary>
internal sealed class WorkspaceWatchingFactory(
	LanguageServerFeatureProviderOptions options,
	IReadOnlyList<FileWatchSpecification> watchSpecifications,
	FileWatcherFactory? workspaceFileWatcherFactory,
	FileSnapshotTrackerFactory? workspaceSnapshotTrackerFactory,
	ILogger logger
)
{
	/// <summary>Creates the workspace file watcher for one workspace root.</summary>
	/// <param name="workspaceRootDirectoryPath">The normalized workspace root directory to watch.</param>
	/// <param name="dispatchAsync">The callback that forwards coalesced file changes to the owning coordinator.</param>
	/// <param name="onWatcherFailed">The callback that reports a watcher failure to the owning coordinator.</param>
	/// <returns>The watcher from the replacement factory when one was given; otherwise, the default.</returns>
	internal IFileWatcher CreateFileWatcher(
		string workspaceRootDirectoryPath,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		Action<IFileWatcher, Exception?> onWatcherFailed
	)
	{
		return CreateFileWatcher(folderPath: workspaceRootDirectoryPath, specifications: watchSpecifications, dispatchAsync, onWatcherFailed);
	}

	/// <summary>
	/// Creates the file watcher of a folder for the patterns that the server's registered watchers need.
	/// </summary>
	/// <param name="folderPath">The normalized folder to watch.</param>
	/// <param name="specifications">The file patterns to watch below the folder.</param>
	/// <param name="dispatchAsync">The callback that forwards coalesced file changes to the owning coordinator.</param>
	/// <param name="onWatcherFailed">The callback that reports a watcher failure to the owning coordinator.</param>
	/// <returns>
	/// The watcher from the replacement factory when one was given,
	/// which watches what it was built for; otherwise, the default.
	/// </returns>
	internal IFileWatcher CreateFileWatcher(
		string folderPath,
		IReadOnlyList<FileWatchSpecification> specifications,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		Action<IFileWatcher, Exception?> onWatcherFailed
	)
	{
		return workspaceFileWatcherFactory?.Invoke(folderPath, dispatchAsync, onWatcherFailed)
			?? new FileWatcher(
				rootFolderPath: folderPath,
				dispatchAsync,
				watchSpecifications: specifications,
				onWatcherFailed,
				pathComparison: options.DocumentIdentity.FileDefault,
				logger,
				options: options.FileWatching
			);
	}

	/// <summary>Creates the workspace snapshot tracker for one workspace root.</summary>
	/// <param name="workspaceRootDirectoryPath">
	/// The normalized workspace root directory whose files are captured.
	/// </param>
	/// <param name="trackedSpecifications">The file patterns that participate in the tracked snapshot.</param>
	/// <returns>The tracker from the replacement factory when one was given; otherwise, the default.</returns>
	internal IFileSnapshotTracker CreateSnapshotTracker(
		string workspaceRootDirectoryPath,
		IReadOnlyList<FileWatchSpecification> trackedSpecifications
	)
	{
		return workspaceSnapshotTrackerFactory?.Invoke(workspaceRootDirectoryPath, trackedSpecifications)
			?? new FileSnapshotTracker(
				rootFolderPath: workspaceRootDirectoryPath,
				watchSpecifications: trackedSpecifications,
				pathComparison: options.DocumentIdentity.FileDefault,
				logger
			);
	}
}
