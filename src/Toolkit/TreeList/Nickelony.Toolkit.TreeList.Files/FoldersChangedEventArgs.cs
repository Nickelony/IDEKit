namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// The payload of the event that a file operation service raises after it changed the content of folders.
/// </summary>
public sealed class FoldersChangedEventArgs : EventArgs
{
	/// <summary>Creates the payload.</summary>
	/// <param name="folderPaths">The folders whose content changed.</param>
	/// <param name="createdPaths">
	/// The items that appeared, which the watcher of the tree can expect to hear about as created.
	/// </param>
	/// <param name="deletedPaths">
	/// The items that disappeared, which the watcher of the tree can expect to hear about as deleted.
	/// </param>
	/// <param name="steps">The steps that ran, from which the tree learns which items moved to which paths.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="folderPaths"/>, <paramref name="createdPaths"/>,
	/// <paramref name="deletedPaths"/> or <paramref name="steps"/> is <see langword="null"/>.
	/// </exception>
	public FoldersChangedEventArgs(
		IReadOnlyList<string> folderPaths,
		IReadOnlyList<string> createdPaths,
		IReadOnlyList<string> deletedPaths,
		IReadOnlyList<FileOperationStep> steps
	)
	{
		ArgumentNullException.ThrowIfNull(folderPaths);
		ArgumentNullException.ThrowIfNull(createdPaths);
		ArgumentNullException.ThrowIfNull(deletedPaths);
		ArgumentNullException.ThrowIfNull(steps);

		FolderPaths = folderPaths;
		CreatedPaths = createdPaths;
		DeletedPaths = deletedPaths;
		Steps = steps;
	}

	/// <summary>The folders whose content changed.</summary>
	public IReadOnlyList<string> FolderPaths { get; }

	/// <summary>The items that were created, or that a move or a copy brought to a new path.</summary>
	public IReadOnlyList<string> CreatedPaths { get; }

	/// <summary>The items that were deleted, or that a move took from their path.</summary>
	public IReadOnlyList<string> DeletedPaths { get; }

	/// <summary>The steps that ran, in order.</summary>
	public IReadOnlyList<FileOperationStep> Steps { get; }
}
