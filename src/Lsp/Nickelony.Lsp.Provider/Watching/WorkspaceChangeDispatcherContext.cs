namespace Nickelony.Lsp.Provider;

/// <summary>
/// The workspace-change inputs a <see cref="WorkspaceChangeDispatcher"/> is built from; an empty watch-specification
/// list disables workspace watching for all roots.
/// </summary>
/// <remarks>
/// The <c>WorkspaceRootFolderPathsDisplayText</c> member is the comma-joined normalized root paths used in log text,
/// or the folderless marker when there are none. The <c>TimeProvider</c> member is the clock of the retry that starts
/// the watcher of a missing root again.
/// </remarks>
internal sealed record WorkspaceChangeDispatcherContext(
	IReadOnlyList<string> WorkspaceRootFolderPaths,
	string WorkspaceRootFolderPathsDisplayText,
	string ProviderDisplayName,
	string ServerDisplayName,
	IReadOnlyList<FileWatchSpecification> WatchSpecifications,
	FileWatcherFactory FileWatcherFactory,
	RegisteredFileWatcherFactory RegisteredFileWatcherFactory,
	FileSnapshotTrackerFactory FileSnapshotTrackerFactory,
	WorkspaceChangeSender Sender,
	WorkspaceChangeOwnerContext Owner,
	Action<Task, string> ObserveBackgroundTask,
	LanguageServerFeatureProviderOptions Options,
	TimeProvider TimeProvider,
	ILogger Logger
);
