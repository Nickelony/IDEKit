namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Represents an in-progress directory rename or recursive delete that callers can wait on while it moves or removes
/// every path under its source directory, and under its destination directory for a rename.
/// </summary>
/// <param name="folderId">The normalized id of the source directory.</param>
/// <param name="destinationFolderId">
/// The normalized id of the directory a rename moves the source to, or <see langword="null"/> for a delete.
/// </param>
/// <remarks>
/// While the reservation is active, an open for a path inside either subtree waits for the directory operation
/// instead of loading a file whose location is about to change or appear. A file rename or save-as into either subtree
/// is rejected as busy. The reservation is removed before its completion task is released, so a resumed waiter
/// re-evaluates the post-operation state under the store state lock.
/// </remarks>
internal sealed class FolderOperationReservation(string folderId, string? destinationFolderId = null)
{
	/// <summary>
	/// The normalized id of the operation's source directory with any trailing separator trimmed, so the id matches
	/// the directory path and its descendants.
	/// </summary>
	internal string FolderId { get; } = folderId;

	/// <summary>
	/// The normalized id of the directory a rename moves the source to, or <see langword="null"/> for a delete.
	/// Paths beneath it are covered like the source subtree, because the move brings files there.
	/// </summary>
	internal string? DestinationFolderId { get; } = destinationFolderId;

	internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
