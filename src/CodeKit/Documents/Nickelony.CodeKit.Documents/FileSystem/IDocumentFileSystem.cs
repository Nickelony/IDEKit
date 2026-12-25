using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Provides asynchronous file-system operations required by the document store.</summary>
/// <remarks>
/// <para>
/// A write, a move, a delete and a folder creation return operation results for expected environmental failures and
/// may throw for ones they cannot translate. A read has no failure result: <see cref="ReadAsync"/> and
/// <see cref="CaptureStampAsync"/> report an I/O failure by throwing, and the store classifies the exception.
/// The paths the store supplies are normalized local paths. A cancellation token is observed
/// before any work and again before a mutation. The deletion policy is documented on <see cref="DeleteAsync"/>.
/// </para>
/// <para>
/// The store calls members from several threads and for different paths at once, so an implementation is thread-safe.
/// </para>
/// <para>
/// A host implements this interface or derives from <see cref="DocumentFileSystemDecorator"/>; the store and the other
/// consumers only call it. A member added after 1.0 comes with a default implementation, so an implementation
/// keeps compiling, and the decorator forwards it to its inner file system.
/// </para>
/// </remarks>
public interface IDocumentFileSystem
{
	/// <summary>Reads a file and captures its content stamp.</summary>
	/// <param name="path">The file path to read.</param>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>The read content or raw bytes together with the captured stamp.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The read was canceled.</exception>
	/// <exception cref="IOException">The file could not be read.</exception>
	/// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
	/// <remarks>
	/// The store classifies the two exceptions: an <see cref="UnauthorizedAccessException"/> reports
	/// <see cref="DocumentOperationFailureCodes.AccessDenied"/>, a decode failure reports
	/// <see cref="DocumentOperationFailureCodes.InvalidEncoding"/>, and anything else reports
	/// <see cref="DocumentOperationFailureCodes.LoadFailed"/> for an open and
	/// <see cref="DocumentOperationFailureCodes.ReadFailed"/> for a reload or a conflict resolution.
	/// An implementation returns
	/// <see cref="FileReadResult.FromContent"/> for content it decoded or <see cref="FileReadResult.FromBytes"/>
	/// for bytes the store decodes; missing files return <see cref="FileReadResult.Missing"/>, and a folder path
	/// must return <see cref="FileReadResult.Directory"/>.
	/// </remarks>
	Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Captures the current stamp for a file-system path.</summary>
	/// <param name="path">The file path to inspect.</param>
	/// <param name="cancellationToken">A token that can cancel the capture.</param>
	/// <returns>
	/// The current stamp, <see cref="FileStamp.Missing"/> when the file does not exist,
	/// or <see cref="FileStamp.Directory"/> when the path exists as a folder instead of a file.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The capture was canceled.</exception>
	/// <exception cref="IOException">The file could not be read.</exception>
	/// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
	/// <remarks>
	/// Capturing a stamp for an existing file reads and hashes its content, so the cost is proportional
	/// to the file size. A file that disappears or becomes inaccessible after the existence probe surfaces
	/// the underlying I/O exception. The length and hash describe one byte sequence, so a writer that changes the file
	/// mid-capture can yield a stamp matching neither the old nor the new state, which the next stamp check reports
	/// as a conflict.
	/// </remarks>
	Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Conditionally writes content to a destination file after validating its expected stamp.</summary>
	/// <param name="path">The file path to replace or create.</param>
	/// <param name="content">The bytes to write.</param>
	/// <param name="expectedStamp">The destination stamp that must still match.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The replacement outcome, including the observed destination stamp when it could be captured. After a replacement, that
	/// is the stamp of <paramref name="content"/>, and never one of a file that another program wrote since; a result
	/// without a stamp makes the store read the file back.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="path"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The implementation owns the atomic write: it stages the bytes in a temporary file beside the destination
	/// and removes that file unless the result keeps it, so the caller supplies content, never a temporary path.
	/// The local file system (<see cref="LocalDocumentFileSystem"/>) keeps the file only when it holds the only copy
	/// of the new content, which the failure names, or when another process holds it open past the cleanup's retries.
	/// The staging file is visible to a watcher on the destination folder; the local file system names it
	/// <c>.{guid}.tmp</c>, so a host watcher can filter it out by that name.
	/// </remarks>
	Task<FileWriteResult> WriteAsync(
		string path,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken = default
	);

	/// <summary>Moves a file after validating its expected source stamp.</summary>
	/// <param name="sourcePath">The file path to move.</param>
	/// <param name="destinationPath">The destination path.</param>
	/// <param name="expectedSourceStamp">The source stamp that must still match.</param>
	/// <param name="identityPolicy">
	/// The identity policy of the store that asks, which decides whether a destination that differs from the source
	/// only by case names the same file.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>
	/// The move outcome, including the source stamp observed when a conflict was detected or the resulting destination
	/// stamp after a successful move, when available.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="sourcePath"/>, <paramref name="destinationPath"/> or <paramref name="identityPolicy"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A move that fails after its destination may have been touched
	/// reports <see cref="FileMoveOutcome.MoveStateUnknown"/> when its final state cannot be established,
	/// for example a case-only move whose rollback move also failed; a successful move reports the resulting
	/// destination stamp in <see cref="FileMoveResult.ObservedOnDiskStamp"/>, which the store takes as the baseline when its
	/// content hash is the one of <paramref name="expectedSourceStamp"/>.
	/// </remarks>
	Task<FileMoveResult> MoveAsync(
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		DocumentIdentityPolicy identityPolicy,
		CancellationToken cancellationToken = default
	);

	/// <summary>Creates a folder and every missing folder above it.</summary>
	/// <param name="path">The folder path to create.</param>
	/// <param name="cancellationToken">A token that can cancel the creation.</param>
	/// <returns>
	/// <see cref="FileDirectoryCreationOutcome.Created"/>, or <see cref="FileDirectoryCreationOutcome.AlreadyExists"/>
	/// when the folder is present;
	/// a path that exists as a file reports <see cref="FileDirectoryCreationOutcome.CreateFailed"/>
	/// with <see cref="DocumentOperationFailureCodes.NotDirectory"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The store never calls it: a save or a save-as into a missing folder fails with the write failure, so a host
	/// provisions the folder through this member first when its file system is not the local disk.
	/// </remarks>
	Task<FileDirectoryCreationResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Moves a folder without a source-stamp precondition.</summary>
	/// <param name="sourcePath">The folder path to move.</param>
	/// <param name="destinationPath">The destination folder path.</param>
	/// <param name="identityPolicy">
	/// The identity policy of the store that asks, which decides whether a destination that differs from the source
	/// only by case names the same folder.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>
	/// The move outcome, including the unknown state of a failed case-only move that could not be rolled back.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="sourcePath"/>, <paramref name="destinationPath"/> or <paramref name="identityPolicy"/>
	/// is <see langword="null"/>.
	/// </exception>
	Task<FileMoveResult> MoveDirectoryAsync(
		string sourcePath,
		string destinationPath,
		DocumentIdentityPolicy identityPolicy,
		CancellationToken cancellationToken = default
	);

	/// <summary>Deletes a file after validating its expected stamp.</summary>
	/// <param name="path">The file path to delete.</param>
	/// <param name="expectedStamp">The file stamp that must still match.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>
	/// The deletion outcome; a path that is absent after a matching
	/// stamp reports <see cref="FileDeleteOutcome.Deleted"/>, and a path that exists as a folder reports
	/// <see cref="FileDeleteOutcome.DeleteFailed"/> with <see cref="DocumentOperationFailureCodes.IsDirectory"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Deletion is permanent unless the implementation
	/// chooses a recoverable policy, such as a trash folder or the shell recycle bin, and documents it on its own type.
	/// The local file system (<see cref="LocalDocumentFileSystem"/>) removes the file with
	/// <see cref="File.Delete(string)"/>, which does not use the recycle bin. <see cref="DeleteDirectoryAsync"/> follows the
	/// same policy, and a host that needs recoverable deletion overrides <see cref="DeleteAsync"/> and
	/// <see cref="DeleteDirectoryAsync"/> in a <see cref="DocumentFileSystemDecorator"/> subclass.
	/// </remarks>
	Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default);

	/// <summary>Deletes a folder recursively.</summary>
	/// <param name="path">The folder path to delete.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>
	/// The deletion outcome; a path that is absent reports <see cref="FileDeleteOutcome.Deleted"/>,
	/// and a path that exists as a file reports <see cref="FileDeleteOutcome.DeleteFailed"/>
	/// with <see cref="DocumentOperationFailureCodes.NotDirectory"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default);
}
