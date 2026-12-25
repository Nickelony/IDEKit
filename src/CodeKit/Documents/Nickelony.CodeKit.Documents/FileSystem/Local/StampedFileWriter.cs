using System.Security.Cryptography;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>
/// Replaces a local file only while it still matches the stamp the caller holds, and reports how the replacement ended.
/// </summary>
/// <remarks>
/// <see cref="AtomicFileWriter"/> stages, flushes, publishes and cleans up, so the destination holds either the old
/// content or the complete new content. This writer adds the stamp check around that publish: a stale destination
/// is rejected before staging by a metadata probe, and the probe runs again after staging and before each retry
/// of the publish. It also reads the destination again after a failure, because a failed publish leaves open
/// whether the new content reached it.
/// </remarks>
internal sealed class StampedFileWriter
{
	private readonly AtomicFileWriter _writer;

	internal StampedFileWriter(FileSystemPrimitives primitives) => _writer = new AtomicFileWriter(primitives.Atomic);

	internal async Task<FileWriteResult> WriteAsync(
		string destinationPath,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken
	)
	{
		// The hash of the bytes about to be staged is computed up front, because the success stamp records it and the
		// post-failure classification compares it with the destination's re-captured stamp.
		string contentHash = Convert.ToHexString(SHA256.HashData(content.Span));

		FileWriteResult? rejection = null;

		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			// Rejects a destination whose cheap metadata shape already disagrees with the expected stamp, before staging. The full stamps
			// cannot be equal when the kind, length, or last-write time differs, so a stale expectation never writes and flushes a
			// temporary file that it would immediately discard.
			if (FileStampReader.ShapeDiffers(destinationPath, expectedStamp))
				return await RejectStaleDestinationAsync(destinationPath, expectedStamp, cancellationToken).ConfigureAwait(false);

			var options = new AtomicWriteOptions
			{
				Mode = expectedStamp.Exists ? AtomicWriteMode.ReplaceExisting : AtomicWriteMode.CreateNew,

				CheckPreconditionAsync = async token =>
				{
					rejection = await CheckStagedDestinationAsync(destinationPath, expectedStamp, token).ConfigureAwait(false);
					return rejection is null;
				},
			};

			AtomicWriteResult result = await _writer.WriteAsync(destinationPath, content, options, cancellationToken).ConfigureAwait(false);

			switch (result.Outcome)
			{
				case AtomicWriteOutcome.Written:
					// On Windows a replace carries over what belongs to the old file, such as its named streams, and that can touch the new one.
					FileStamp stagedStamp = new(Exists: true, Length: content.Length, result.LastWriteTimeUtc, contentHash);
					FileStamp writtenStamp = await FileStampReader.CaptureOwnAsync(destinationPath, stagedStamp).ConfigureAwait(false);

					return new FileWriteResult(FileWriteOutcome.Replaced, writtenStamp);

				case AtomicWriteOutcome.Rejected when rejection is not null:
					return rejection;

				case AtomicWriteOutcome.Canceled:
					return new FileWriteResult(FileWriteOutcome.Canceled);

				default:
					return await ClassifyFailureAsync(
							exception: result.Exception
								?? throw new InvalidOperationException($"The atomic write ended as {result.Outcome} without an exception."),

							stagedFilePath: result.StagedFilePath,
							destinationPath,
							contentLength: content.Length,
							contentHash,
							expectedStamp
						)
						.ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException)
		{
			return new FileWriteResult(FileWriteOutcome.Canceled);
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			// The probe or the capture of a stale destination failed before the writer ran.
			return await ClassifyFailureAsync(
					exception,
					stagedFilePath: null,
					destinationPath,
					contentLength: content.Length,
					contentHash,
					expectedStamp
				)
				.ConfigureAwait(false);
		}
	}

	// Maps the error that ended a write to the result the host acts on, from the destination's re-captured stamp where the error alone does not
	// say what the destination holds.
	private static async Task<FileWriteResult> ClassifyFailureAsync(
		Exception exception,
		string? stagedFilePath,
		string destinationPath,
		long contentLength,
		string contentHash,
		FileStamp expectedStamp
	)
	{
		if (stagedFilePath is not null)
		{
			// File.Replace removed the destination and the staged file could not be moved into place, so the new content survives only in
			// the staged file.
			FileStamp? observedAfterMoveFailure = await FileStampReader.CaptureOrNullAsync(destinationPath).ConfigureAwait(false);

			var failure = new DocumentOperationFailure(
				DocumentOperationFailureCodes.ReplacementStateUnknown,
				$"The replace removed '{destinationPath}', and the new content stays in '{stagedFilePath}' because moving it into place failed.",
				exception
			);

			return new FileWriteResult(FileWriteOutcome.ReplacementStateUnknown, observedAfterMoveFailure, failure);
		}

		if (exception is UnauthorizedAccessException)
		{
			return new FileWriteResult(
				FileWriteOutcome.WriteFailed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.AccessDenied, exception.Message, exception)
			);
		}

		FileStamp? observedOnDiskStamp = await FileStampReader.CaptureOrNullAsync(destinationPath).ConfigureAwait(false);

		if (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			// A FileNotFoundException means the destination file was removed after the stamp check, and a write that expected a
			// free destination finds a file there. Both are destination changes that the host re-baselines against, so both report
			// an external conflict with the re-captured stamp.
			if (exception is FileNotFoundException || (!expectedStamp.Exists && observedOnDiskStamp is { Exists: true }))
				return new FileWriteResult(FileWriteOutcome.ExternalFileConflict, observedOnDiskStamp);

			// A missing destination folder is a genuine write failure: nothing was published and no tracked destination changed.
			return new FileWriteResult(
				FileWriteOutcome.WriteFailed,
				Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.WriteFailed, exception.Message, exception)
			);
		}

		if (exception is IOException ioException && SharingViolationRetry.IsSharingViolation(ioException))
		{
			// Every attempt, or the precondition check's own capture, met a sharing or lock violation, which leaves both files under their
			// own names, so nothing was published. The re-capture is evidence only: a holder that denies reading makes it fail, and the
			// outcome stays a failed write.
			return new FileWriteResult(
				FileWriteOutcome.WriteFailed,
				observedOnDiskStamp,
				new DocumentOperationFailure(DocumentOperationFailureCodes.WriteFailed, exception.Message, exception)
			);
		}

		return ResolveFailedReplacement(
			temporaryLength: contentLength,
			temporaryContentHash: contentHash,
			destinationPath,
			expectedStamp,
			observedOnDiskStamp,
			exception
		);
	}

	// Checks the destination once the temporary file is staged, and again before each retry of the publish. A shape that still
	// agrees means the destination was not written, so a successful write never hashes the file it replaces. A metadata
	// difference, the only change a probe sees, falls back to the full capture. A null return means the publish may run.
	private static async Task<FileWriteResult?> CheckStagedDestinationAsync(
		string destinationPath,
		FileStamp expectedStamp,
		CancellationToken cancellationToken
	)
	{
		if (FileStampReader.ShapeDiffers(destinationPath, expectedStamp))
		{
			FileStamp observedStamp = await FileStampReader.CaptureAsync(destinationPath, cancellationToken).ConfigureAwait(false);

			if (EvaluateExpectedStamp(observedStamp, expectedStamp) is { } rejected)
				return rejected;
		}

		// The destination is expected to be absent; a folder occupying the path cannot receive the temporary file, and the missing-file
		// stamp shape does not distinguish it from a free path.
		if (!expectedStamp.Exists && Directory.Exists(destinationPath))
			return CreateDestinationDirectoryResult();

		return null;
	}

	// The shared expected-stamp decision: a folder where the caller expected no file is the deterministic destination-exists result, and
	// every other difference is an external conflict that carries the observed stamp. A null return means the destination still matches the
	// expected stamp, so the write may publish.
	private static FileWriteResult? EvaluateExpectedStamp(FileStamp observedStamp, FileStamp expectedStamp)
	{
		if (observedStamp.IsDirectory && !expectedStamp.Exists)
			return CreateDestinationDirectoryResult();

		if (observedStamp != expectedStamp)
			return new FileWriteResult(FileWriteOutcome.ExternalFileConflict, observedStamp);

		return null;
	}

	// Reports the conflict for a destination the shape probe already proved different, without having staged a temporary file. The full
	// capture carries the observed stamp the host re-baselines against. A destination that changed back to the expected stamp between the
	// probe and the capture is still reported as an external conflict, because it did change under the write.
	private static async Task<FileWriteResult> RejectStaleDestinationAsync(
		string destinationPath,
		FileStamp expectedStamp,
		CancellationToken cancellationToken
	)
	{
		FileStamp observedStamp = await FileStampReader.CaptureAsync(destinationPath, cancellationToken).ConfigureAwait(false);

		return EvaluateExpectedStamp(observedStamp, expectedStamp)
			?? new FileWriteResult(FileWriteOutcome.ExternalFileConflict, observedStamp);
	}

	// The destination path is occupied by a folder where a missing file was expected: the temporary file cannot be moved onto it, and
	// the conflict is deterministic.
	private static FileWriteResult CreateDestinationDirectoryResult()
	{
		return new(
			FileWriteOutcome.DestinationExists,
			Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.IsDirectory, "The destination path exists as a directory.")
		);
	}

	// Resolves the result of a failed or partially applied replacement from the re-captured destination stamp, which is the only
	// evidence left after the exception.
	private static FileWriteResult ResolveFailedReplacement(
		long temporaryLength,
		string temporaryContentHash,
		string destinationPath,
		FileStamp expectedStamp,
		FileStamp? observedOnDiskStamp,
		Exception exception
	)
	{
		// A folder that occupies the expected free destination is a deterministic conflict.
		if (!expectedStamp.Exists && Directory.Exists(destinationPath))
			return CreateDestinationDirectoryResult();

		// A destination that appeared after the stamp check reported it missing is a deterministic conflict.
		if (!expectedStamp.Exists && observedOnDiskStamp is { Exists: true })
			return new FileWriteResult(FileWriteOutcome.ExternalFileConflict, observedOnDiskStamp);

		if (observedOnDiskStamp is { } stamp)
		{
			// An unchanged destination means the failed operation did not alter it.
			if (stamp == expectedStamp)
			{
				return new FileWriteResult(
					FileWriteOutcome.WriteFailed,
					observedOnDiskStamp,
					new DocumentOperationFailure(DocumentOperationFailureCodes.WriteFailed, exception.Message, exception)
				);
			}

			// A destination that already carries the intended content means the replacement completed.
			if (stamp.Length == temporaryLength && string.Equals(stamp.ContentHash, temporaryContentHash, StringComparison.Ordinal))
				return new FileWriteResult(FileWriteOutcome.Replaced, observedOnDiskStamp);
		}

		// Only a failed capture or an unrecognized state stays indeterminate.
		return new FileWriteResult(
			FileWriteOutcome.ReplacementStateUnknown,
			observedOnDiskStamp,
			Failure: new DocumentOperationFailure(DocumentOperationFailureCodes.ReplacementStateUnknown, exception.Message, exception)
		);
	}
}
