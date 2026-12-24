using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Deletes a local file under its expected stamp, or a folder recursively.</summary>
/// <remarks>
/// A path that is absent after a matching stamp counts as deleted, because the requested end state already holds.
/// A folder passed to a file delete and a file passed to a folder delete fail instead of succeeding silently.
/// </remarks>
internal sealed class FileDeleter
{
	private readonly FileSystemPrimitives _primitives;

	internal FileDeleter(FileSystemPrimitives primitives) => _primitives = primitives;

	internal async Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (await CheckFileDeletePreconditionsAsync(path, expectedStamp, isRetry: false, cancellationToken).ConfigureAwait(false) is { } rejected)
				return rejected;

			cancellationToken.ThrowIfCancellationRequested();

			FileDeleteResult? rejectedOnRetry = await SharingViolationRetry
				.RunAsync(
					() =>
					{
						if (File.Exists(path))
							_primitives.Atomic.DeleteFile(path);
					},

					token => CheckFileDeletePreconditionsAsync(path, expectedStamp, isRetry: true, cancellationToken: token),
					cancellationToken
				)
				.ConfigureAwait(false);

			return rejectedOnRetry ?? new FileDeleteResult(FileDeleteOutcome.Deleted);
		}
		catch (OperationCanceledException)
		{
			return new FileDeleteResult(FileDeleteOutcome.Canceled);
		}
		catch (UnauthorizedAccessException exception)
		{
			return new FileDeleteResult(
				FileDeleteOutcome.DeleteFailed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.AccessDenied, exception.Message, exception)
			);
		}
		catch (Exception exception)
		{
			return new FileDeleteResult(
				FileDeleteOutcome.DeleteFailed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.DeleteFailed, exception.Message, exception)
			);
		}
	}

	// Checks a file delete before it runs, and again before each retry: the path must not be a folder, and the
	// file must still match its expected stamp. A retry reads the hash only when the metadata changed, for the
	// reason FileMover gives. The read of a large file takes a while, so the metadata is compared once more at the end, and
	// the delete follows that look directly. A null return means the delete may run.
	private async Task<FileDeleteResult?> CheckFileDeletePreconditionsAsync(
		string path,
		FileStamp expectedStamp,
		bool isRetry,
		CancellationToken cancellationToken
	)
	{
		// A folder is not a file that is already absent: reporting it as deleted would claim a
		// completed delete while the folder still occupies the path.
		if (Directory.Exists(path))
		{
			return new FileDeleteResult(
				FileDeleteOutcome.DeleteFailed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.IsDirectory, "The path exists as a directory.")
			);
		}

		for (bool isRead = isRetry; !isRead || FileStampReader.ShapeDiffers(path, expectedStamp); isRead = true)
		{
			FileStamp observedStamp = await _primitives.CaptureStampAsync(path, cancellationToken).ConfigureAwait(false);

			if (observedStamp != expectedStamp)
				return new FileDeleteResult(FileDeleteOutcome.ExternalFileConflict, observedStamp);
		}

		return null;
	}

	internal static Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			// A file is not a folder that is already absent: reporting it as deleted would claim a
			// completed delete while the file still occupies the path.
			if (File.Exists(path))
			{
				return Task.FromResult(
					new FileDeleteResult(
						FileDeleteOutcome.DeleteFailed,
						Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.NotDirectory, "The path exists as a file.")
					)
				);
			}

			cancellationToken.ThrowIfCancellationRequested();

			if (Directory.Exists(path))
				Directory.Delete(path, recursive: true);

			return Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		}
		catch (OperationCanceledException)
		{
			return Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Canceled));
		}
		catch (UnauthorizedAccessException exception)
		{
			return Task.FromResult(
				new FileDeleteResult(
					FileDeleteOutcome.DeleteFailed,
					Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.AccessDenied, exception.Message, exception)
				)
			);
		}
		catch (Exception exception)
		{
			return Task.FromResult(
				new FileDeleteResult(
					FileDeleteOutcome.DeleteFailed,
					Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.DeleteFailed, exception.Message, exception)
				)
			);
		}
	}
}
