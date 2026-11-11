namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>The payload of the event that a file operation service raises after it changed the content of folders.</summary>
public sealed class FoldersChangedEventArgs : EventArgs
{
	/// <summary>Creates the payload.</summary>
	/// <param name="folderPaths">The folders whose content changed.</param>
	/// <param name="changedPaths">The items that were created, moved or deleted, which the watcher of the tree can expect to hear about.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="folderPaths"/> or <paramref name="changedPaths"/> is <see langword="null"/>.
	/// </exception>
	public FoldersChangedEventArgs(IReadOnlyList<string> folderPaths, IReadOnlyList<string> changedPaths)
	{
		ArgumentNullException.ThrowIfNull(folderPaths);
		ArgumentNullException.ThrowIfNull(changedPaths);

		FolderPaths = folderPaths;
		ChangedPaths = changedPaths;
	}

	/// <summary>The folders whose content changed.</summary>
	public IReadOnlyList<string> FolderPaths { get; }

	/// <summary>The items that were created, moved or deleted.</summary>
	public IReadOnlyList<string> ChangedPaths { get; }
}
