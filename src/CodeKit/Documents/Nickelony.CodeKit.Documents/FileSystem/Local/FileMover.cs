using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>
/// Moves a local file or folder, and routes a case-only move on a case-insensitive volume through an intermediate path.
/// </summary>
/// <remarks>
/// A file move checks its expected stamp and a free destination before it runs, and again before each retry.
/// A case-only move on a case-insensitive volume cannot be rejected as an existing destination, because the destination
/// resolves to the source file, so the item is moved to a temporary intermediate path first. When the rollback
/// of that move also fails, the item can stay at the intermediate path and the failure is reported as an unknown
/// move state.
/// </remarks>
internal sealed class FileMover
{
	private readonly FileSystemPrimitives _primitives;

	internal FileMover(FileSystemPrimitives primitives) => _primitives = primitives;

	internal async Task<FileMoveResult> MoveAsync(
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		DocumentUriComparer comparer,
		CancellationToken cancellationToken
	)
	{
		bool isCaseOnlyMove = false;

		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			isCaseOnlyMove = IsCaseOnlyMove(sourcePath, destinationPath, comparer);

			FileMoveResult? rejected = await CheckFileMovePreconditionsAsync(
					sourcePath,
					destinationPath,
					expectedSourceStamp,
					isCaseOnlyMove,
					isRetry: false,
					cancellationToken
				)
				.ConfigureAwait(false);

			if (rejected is not null)
				return rejected;

			cancellationToken.ThrowIfCancellationRequested();

			FileMoveResult? rejectedOnRetry = await MoveWithCaseOnlyHandlingAsync(
					sourcePath,
					destinationPath,
					isCaseOnlyMove,
					move: _primitives.Atomic.MoveFile,
					pathExists: File.Exists,

					checkPreconditionsAsync: token =>
						CheckFileMovePreconditionsAsync(
							sourcePath,
							destinationPath,
							expectedSourceStamp,
							isCaseOnlyMove,
							isRetry: true,
							cancellationToken: token
						),

					cancellationToken
				)
				.ConfigureAwait(false);

			if (rejectedOnRetry is not null)
				return rejectedOnRetry;

			// The moved file keeps its bytes, so the source's content hash still holds, as the precondition check proved.
			// Only the length and last-write time are read back from the destination. Reporting the resulting stamp lets
			// the store install the true baseline; the pre-move stamp would turn a cross-volume move's new write time into
			// a spurious conflict on the next write.
			FileStamp movedStamp = expectedSourceStamp with
			{
				Length = FileStampReader.GetLength(destinationPath),
				LastWriteTimeUtc = FileStampReader.GetLastWriteTimeUtc(destinationPath),
			};

			return new FileMoveResult(FileMoveOutcome.Moved, movedStamp);
		}
		catch (Exception exception)
		{
			return MapMoveFailure(exception, isCaseOnlyMove, () => File.Exists(destinationPath) || Directory.Exists(destinationPath));
		}
	}

	// Checks a file move before it runs, and again before each retry: the source must still match its expected
	// stamp, and a destination other than the source's own case variant must be free. A null return means the
	// move may run.
	private static async Task<FileMoveResult?> CheckFileMovePreconditionsAsync(
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		bool isCaseOnlyMove,
		bool isRetry,
		CancellationToken cancellationToken
	)
	{
		// A retry reads the hash of the source only when its metadata changed, because the holder whose sharing violation
		// the retry waits out may deny reading the file as well. A change that keeps the length and the last-write time
		// goes unseen on a retry, as it does for the staged check of a write.
		if (!isRetry || FileStampReader.ShapeDiffers(sourcePath, expectedSourceStamp))
		{
			FileStamp actualSourceStamp = await FileStampReader.CaptureAsync(sourcePath, cancellationToken).ConfigureAwait(false);

			if (actualSourceStamp != expectedSourceStamp)
				return new FileMoveResult(FileMoveOutcome.ExternalFileConflict, actualSourceStamp);
		}

		if (!isCaseOnlyMove && (File.Exists(destinationPath) || Directory.Exists(destinationPath)))
			return new FileMoveResult(FileMoveOutcome.DestinationExists);

		return null;
	}

	internal async Task<FileMoveResult> MoveDirectoryAsync(
		string sourcePath,
		string destinationPath,
		DocumentUriComparer comparer,
		CancellationToken cancellationToken
	)
	{
		bool isCaseOnlyMove = false;

		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			isCaseOnlyMove = IsCaseOnlyMove(sourcePath, destinationPath, comparer);

			if (CheckDirectoryMovePreconditions(sourcePath, destinationPath, isCaseOnlyMove) is { } rejected)
				return rejected;

			cancellationToken.ThrowIfCancellationRequested();

			FileMoveResult? rejectedOnRetry = await MoveWithCaseOnlyHandlingAsync(
					sourcePath,
					destinationPath,
					isCaseOnlyMove,
					move: _primitives.MoveDirectory,
					pathExists: Directory.Exists,
					checkPreconditionsAsync: _ => Task.FromResult(CheckDirectoryMovePreconditions(sourcePath, destinationPath, isCaseOnlyMove)),
					cancellationToken
				)
				.ConfigureAwait(false);

			return rejectedOnRetry ?? new FileMoveResult(FileMoveOutcome.Moved);
		}
		catch (Exception exception)
		{
			return MapMoveFailure(exception, isCaseOnlyMove, () => Directory.Exists(destinationPath) || File.Exists(destinationPath));
		}
	}

	// Checks a folder move before it runs, and again before each retry: the source folder must exist, and a
	// destination other than the source's own case variant must be free. A null return means the move may run.
	private static FileMoveResult? CheckDirectoryMovePreconditions(string sourcePath, string destinationPath, bool isCaseOnlyMove)
	{
		if (!Directory.Exists(sourcePath))
		{
			return new FileMoveResult(
				FileMoveOutcome.MoveFailed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.MoveFailed, "The source folder does not exist.")
			);
		}

		if (!isCaseOnlyMove && (Directory.Exists(destinationPath) || File.Exists(destinationPath)))
			return new FileMoveResult(FileMoveOutcome.DestinationExists);

		return null;
	}

	// Maps a move failure onto the shared result. An I/O failure is a destination conflict only for a move that is not case-only
	// and finds the destination present, since the precondition check found it absent. A case-only move resolves to the source
	// itself, so its I/O failure, like any failure with no destination present, is a real move failure.
	private static FileMoveResult MapMoveFailure(Exception exception, bool isCaseOnlyMove, Func<bool> destinationExists)
	{
		if (exception is OperationCanceledException)
			return new FileMoveResult(FileMoveOutcome.Canceled);

		if (exception is IOException && !isCaseOnlyMove && destinationExists())
		{
			return new FileMoveResult(
				FileMoveOutcome.DestinationExists,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.DestinationExists, exception.Message, exception)
			);
		}

		if (exception is UnauthorizedAccessException)
		{
			return new FileMoveResult(
				FileMoveOutcome.MoveFailed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.AccessDenied, exception.Message, exception)
			);
		}

		if (exception is AggregateException)
		{
			return new FileMoveResult(
				FileMoveOutcome.MoveStateUnknown,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.MoveStateUnknown, exception.Message, exception)
			);
		}

		return new FileMoveResult(
			FileMoveOutcome.MoveFailed,
			Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.MoveFailed, exception.Message, exception)
		);
	}

	// A case-only move targets a path that differs from the source only in casing. On a
	// case-insensitive volume the destination resolves to the source file, so the move needs the
	// intermediate-path strategy instead of being rejected as an existing destination; on a
	// case-sensitive volume it is an ordinary move and an existing variant is a real collision.
	private static bool IsCaseOnlyMove(string sourcePath, string destinationPath, DocumentUriComparer comparer)
	{
		// The paths are normalized first, so the same move is detected even when the caller spelled the two paths differently.
		if (
			!LocalPath.TryNormalize(sourcePath, out string normalizedSource)
			|| !LocalPath.TryNormalize(destinationPath, out string normalizedDestination)
		)
		{
			return false;
		}

		// The comparer decides by the volume that holds the path.
		return !string.Equals(normalizedSource, normalizedDestination, StringComparison.Ordinal)
			&& comparer.Equals(DocumentUri.FromLocalPath(normalizedSource), DocumentUri.FromLocalPath(normalizedDestination));
	}

	// Moves a file or folder. A case-only move on a case-insensitive target goes through a temporary intermediate path, so the
	// destination can take the new spelling. The delegates keep the file and folder variants on one implementation.
	// The first move runs under the precondition check and the token, and returns the check's result when it rejects a retry.
	private static async Task<TResult?> MoveWithCaseOnlyHandlingAsync<TResult>(
		string sourcePath,
		string destinationPath,
		bool isCaseOnlyMove,
		Action<string, string> move,
		Func<string, bool> pathExists,
		Func<CancellationToken, Task<TResult?>> checkPreconditionsAsync,
		CancellationToken cancellationToken
	)
		where TResult : class
	{
		if (!isCaseOnlyMove)
		{
			return await SharingViolationRetry
				.RunAsync(() => move(sourcePath, destinationPath), checkPreconditionsAsync, cancellationToken)
				.ConfigureAwait(false);
		}

		string intermediatePath = sourcePath + "." + Guid.NewGuid().ToString("N") + ".rename";

		TResult? rejected = await SharingViolationRetry
			.RunAsync(() => move(sourcePath, intermediatePath), checkPreconditionsAsync, cancellationToken)
			.ConfigureAwait(false);

		if (rejected is not null)
			return rejected;

		// The file sits at the intermediate path now. The move to the destination and the rollback each retry a sharing or lock
		// violation in place without observing the token, because a cancellation there would strand the file under the intermediate name.
		try
		{
			await SharingViolationRetry.RunAsync(() => move(intermediatePath, destinationPath), CancellationToken.None).ConfigureAwait(false);
			return null;
		}
		catch (Exception moveException)
		{
			if (!pathExists(intermediatePath))
			{
				// The intermediate path is gone: the move may have completed before throwing, so the final
				// location cannot be established. The aggregate maps to MoveStateUnknown.
				throw new AggregateException("The case-only move failed and the file's final location could not be established.", moveException);
			}

			try
			{
				await SharingViolationRetry.RunAsync(() => move(intermediatePath, sourcePath), CancellationToken.None).ConfigureAwait(false);
			}
			catch (Exception rollbackException)
			{
				// The rollback failure must not replace the original move failure, so the aggregate keeps both causes, the move failure first.
				throw new AggregateException(
					"The case-only move failed and the source path could not be restored.",
					moveException,
					rollbackException
				);
			}

			throw;
		}
	}
}
