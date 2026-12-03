namespace Nickelony.Lsp.Client;

/// <summary>Describes one change of the workspace folders of a client.</summary>
/// <remarks>
/// <see cref="ILanguageServerClient.WorkspaceFoldersChanged"/> raises it after the change applied
/// and before the server is told, so a handler that follows the folders, as a file watcher does, starts no later
/// than the notification.
/// </remarks>
public sealed class WorkspaceFoldersChangedEventArgs : EventArgs
{
	/// <param name="previous">The folders before the change.</param>
	/// <param name="snapshot">The folders after the change.</param>
	/// <param name="addedRootFolderPaths">The normalized paths of the folders that joined.</param>
	/// <param name="removedRootFolderPaths">The normalized paths of the folders that left.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="previous"/>, <paramref name="snapshot"/>,
	/// <paramref name="addedRootFolderPaths"/> or <paramref name="removedRootFolderPaths"/> is <see langword="null"/>.
	/// </exception>
	public WorkspaceFoldersChangedEventArgs(
		WorkspaceFoldersSnapshot previous,
		WorkspaceFoldersSnapshot snapshot,
		IReadOnlyList<string> addedRootFolderPaths,
		IReadOnlyList<string> removedRootFolderPaths
	)
	{
		ArgumentNullException.ThrowIfNull(previous);
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(addedRootFolderPaths);
		ArgumentNullException.ThrowIfNull(removedRootFolderPaths);

		Previous = previous;
		Snapshot = snapshot;
		AddedRootFolderPaths = addedRootFolderPaths;
		RemovedRootFolderPaths = removedRootFolderPaths;
	}

	/// <summary>The folders before the change.</summary>
	public WorkspaceFoldersSnapshot Previous { get; }

	/// <summary>The folders after the change.</summary>
	public WorkspaceFoldersSnapshot Snapshot { get; }

	/// <summary>The normalized paths of the folders that joined.</summary>
	public IReadOnlyList<string> AddedRootFolderPaths { get; }

	/// <summary>The normalized paths of the folders that left.</summary>
	public IReadOnlyList<string> RemovedRootFolderPaths { get; }
}
