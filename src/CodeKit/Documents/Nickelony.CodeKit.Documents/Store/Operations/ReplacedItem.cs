using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// The file or folder that a replacing rename sets aside beside its destination, so the move that follows can fail
/// without losing it.
/// </summary>
/// <remarks>
/// A replacing rename
/// sets the item aside under a sibling temporary name, moves the source onto the freed path, and deletes the aside
/// copy only after the move succeeded. A failed move moves the aside copy back; when that also fails,
/// the copy stays at <see cref="AsidePath"/> and the failure names it. The delete of a settled replacement goes
/// through <see cref="IDocumentFileSystem.DeleteAsync"/> or <see cref="IDocumentFileSystem.DeleteDirectoryAsync"/>,
/// so a recoverable deletion policy applies to it.
/// </remarks>
internal sealed class ReplacedItem
{
	private readonly IDocumentFileSystem _fileSystem;
	private readonly DocumentIdentityPolicy _identityPolicy;
	private readonly string _originalPath;
	private readonly FileStamp? _fileStamp;

	private ReplacedItem(IDocumentFileSystem fileSystem, DocumentIdentityPolicy identityPolicy, string originalPath, string asidePath, FileStamp? fileStamp)
	{
		_fileSystem = fileSystem;
		_identityPolicy = identityPolicy;
		_originalPath = originalPath;

		AsidePath = asidePath;
		_fileStamp = fileStamp;
	}

	/// <summary>The sibling path that holds the replaced item until the replacement settles.</summary>
	internal string AsidePath { get; }

	/// <summary>Moves a file out of the way of a replacing rename.</summary>
	/// <param name="fileSystem">The file system that moves and deletes the file.</param>
	/// <param name="identityPolicy">The identity policy of the store, which the move applies.</param>
	/// <param name="path">The file to set aside.</param>
	/// <param name="stamp">The stamp the file had when the caller captured it; the move refuses a changed file.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>The aside item, or the failed move when the file could not be set aside.</returns>
	internal static async Task<(ReplacedItem? Item, FileMoveResult? Failed)> SetFileAsideAsync(
		IDocumentFileSystem fileSystem,
		DocumentIdentityPolicy identityPolicy,
		string path,
		FileStamp stamp,
		CancellationToken cancellationToken
	)
	{
		string asidePath = CreateAsidePath(path);

		FileMoveResult moved = await fileSystem
			.MoveAsync(sourcePath: path, destinationPath: asidePath, expectedSourceStamp: stamp, identityPolicy, cancellationToken)
			.ConfigureAwait(false);

		if (moved.Outcome != FileMoveOutcome.Moved)
			return (null, moved);

		ReplacedItem item = new(fileSystem, identityPolicy, originalPath: path, asidePath, fileStamp: moved.ObservedOnDiskStamp ?? stamp);

		return (item, null);
	}

	/// <summary>Moves a folder out of the way of a replacing rename.</summary>
	/// <param name="fileSystem">The file system that moves and deletes the folder.</param>
	/// <param name="identityPolicy">The identity policy of the store, which the move applies.</param>
	/// <param name="path">The folder to set aside.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>The aside item, or the failed move when the folder could not be set aside.</returns>
	internal static async Task<(ReplacedItem? Item, FileMoveResult? Failed)> SetFolderAsideAsync(
		IDocumentFileSystem fileSystem,
		DocumentIdentityPolicy identityPolicy,
		string path,
		CancellationToken cancellationToken
	)
	{
		string asidePath = CreateAsidePath(path);

		FileMoveResult moved = await fileSystem
			.MoveDirectoryAsync(sourcePath: path, destinationPath: asidePath, identityPolicy, cancellationToken)
			.ConfigureAwait(false);

		if (moved.Outcome != FileMoveOutcome.Moved)
			return (null, moved);

		ReplacedItem item = new(fileSystem, identityPolicy, originalPath: path, asidePath, fileStamp: null);

		return (item, null);
	}

	/// <summary>Moves the item back to its path after the replacing move failed.</summary>
	/// <returns>
	/// <see langword="null"/> when the item is back, otherwise, the failure that leaves it at <see cref="AsidePath"/>.
	/// </returns>
	internal async Task<DocumentOperationFailure?> RestoreAsync()
	{
		FileMoveResult restored;

		try
		{
			restored = _fileStamp is { } stamp
				? await _fileSystem
					.MoveAsync(
						sourcePath: AsidePath,
						destinationPath: _originalPath,
						expectedSourceStamp: stamp,
						identityPolicy: _identityPolicy,
						cancellationToken: CancellationToken.None
					)
					.ConfigureAwait(false)
				: await _fileSystem
					.MoveDirectoryAsync(
						sourcePath: AsidePath,
						destinationPath: _originalPath,
						identityPolicy: _identityPolicy,
						cancellationToken: CancellationToken.None
					)
					.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return CreateRestoreFailure(exception.Message, exception);
		}

		if (restored.Outcome == FileMoveOutcome.Moved)
			return null;

		return CreateRestoreFailure(restored.Failure?.Message ?? $"The move answered {restored.Outcome}.", restored.Failure?.Exception);
	}

	/// <summary>Deletes the replaced item after the replacing move succeeded.</summary>
	/// <returns><see langword="null"/> when nothing is left, otherwise, <see cref="AsidePath"/>.</returns>
	/// <remarks>
	/// A delete that the file system refuses clears the read-only attribute of the item
	/// and of everything below it and runs once more, as a file manager does. A delete that still fails leaves
	/// the item at <see cref="AsidePath"/>, because the move already took the path and the rename has to report it.
	/// </remarks>
	internal async Task<string?> DiscardAsync()
	{
		try
		{
			FileDeleteResult deleted = await DeleteOnceAsync().ConfigureAwait(false);

			if (deleted.Outcome == FileDeleteOutcome.DeleteFailed && ClearReadOnly(AsidePath))
				deleted = await DeleteOnceAsync().ConfigureAwait(false);

			if (deleted.Outcome == FileDeleteOutcome.Deleted)
				return null;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// The replacement itself succeeded, so a delete that threw leaves a leftover, not a failed rename.
		}

		return await RemainsAsync().ConfigureAwait(false) ? AsidePath : null;
	}

	/// <summary>Settles the item after the replacing move answered something other than moved.</summary>
	/// <param name="move">The failed answer of the move.</param>
	/// <returns>
	/// <see langword="null"/> when the item is back, otherwise, the failure that leaves it at <see cref="AsidePath"/>.
	/// </returns>
	/// <remarks>
	/// A move whose final state is unknown may have taken the original path, so the item
	/// is not put back, and the failure names <see cref="AsidePath"/>.
	/// </remarks>
	internal async Task<DocumentOperationFailure?> SettleAfterFailedMoveAsync(FileMoveResult move)
	{
		if (move.Outcome != FileMoveOutcome.MoveStateUnknown)
			return await RestoreAsync().ConfigureAwait(false);

		return new DocumentOperationFailure(
			Code: move.Failure?.Code ?? DocumentOperationFailureCodes.MoveStateUnknown,
			Message: $"{move.Failure?.Message ?? "The move left its state unknown."} The replaced item remains at '{AsidePath}'.",
			move.Failure?.Exception
		);
	}

	// The aside name is short, whatever the name of the item is, so an item whose name takes the whole limit of a path
	// component can still be set aside beside itself. The leading dot hides it on Unix-like systems only, and no hidden
	// attribute is set.
	private static string CreateAsidePath(string path)
	{
		string trimmed = Path.TrimEndingDirectorySeparator(path);
		string name = "." + Guid.NewGuid().ToString("N")[..8] + ".replaced";

		return Path.GetDirectoryName(trimmed) is { Length: > 0 } directory ? Path.Combine(directory, name) : trimmed + name;
	}

	private Task<FileDeleteResult> DeleteOnceAsync()
	{
		return _fileStamp is { } stamp
			? _fileSystem.DeleteAsync(AsidePath, expectedStamp: stamp, CancellationToken.None)
			: _fileSystem.DeleteDirectoryAsync(AsidePath, CancellationToken.None);
	}

	// Whether the item is still at the aside path, so a delete that threw after it ran is not reported as a leftover.
	private async Task<bool> RemainsAsync()
	{
		try
		{
			FileStamp stamp = await _fileSystem.CaptureStampAsync(AsidePath, CancellationToken.None).ConfigureAwait(false);
			return stamp.Exists || stamp.IsDirectory;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return true;
		}
	}

	// Clears the read-only attribute of an item and of everything below it, and reports whether it cleared any. A link is left alone
	// and never followed, so the clearing cannot reach an item outside the replaced one.
	private static bool ClearReadOnly(string path)
	{
		bool cleared = false;

		try
		{
			FileAttributes attributes = File.GetAttributes(path);

			if (FileSystemLinkProbe.IsLink(path, attributes))
				return false;

			if ((attributes & FileAttributes.ReadOnly) != 0)
			{
				File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
				cleared = true;
			}

			if ((attributes & FileAttributes.Directory) != 0)
			{
				foreach (string child in Directory.EnumerateFileSystemEntries(path).ToArray())
					cleared |= ClearReadOnly(child);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The second delete reports the item that cannot be reached.
		}

		return cleared;
	}

	private DocumentOperationFailure CreateRestoreFailure(string reason, Exception? exception)
	{
		return new DocumentOperationFailure(
			Code: DocumentOperationFailureCodes.MoveStateUnknown,
			Message: $"The move failed and the replaced item could not be put back; it remains at '{AsidePath}': {reason}",
			exception
		);
	}
}
