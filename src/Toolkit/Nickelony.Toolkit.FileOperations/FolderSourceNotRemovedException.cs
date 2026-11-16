namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The copy of a folder that a move made stays in place, because the original could not be removed, so the move keeps
/// the copy and cannot put back what it replaced.
/// </summary>
/// <param name="message">The message, which names both folders.</param>
/// <param name="innerException">The failure of the delete of the original.</param>
internal sealed class FolderSourceNotRemovedException(string message, Exception innerException) : IOException(message, innerException);
