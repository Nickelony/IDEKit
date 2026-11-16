namespace Nickelony.Lsp.Provider;

/// <summary>
/// Creates the file watcher of a folder that the server's registered watchers need, for the patterns of that watch.
/// </summary>
/// <param name="folderPath">The normalized folder to watch.</param>
/// <param name="specifications">The file patterns to watch below the folder.</param>
/// <param name="dispatchAsync">The callback that forwards coalesced file changes to the owner.</param>
/// <param name="onWatcherFailed">The callback that reports a watcher failure to the owner.</param>
internal delegate IFileWatcher RegisteredFileWatcherFactory(
	string folderPath,
	IReadOnlyList<FileWatchSpecification> specifications,
	Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
	Action<IFileWatcher, Exception?> onWatcherFailed
);
