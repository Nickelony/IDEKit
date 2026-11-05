using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Writes a state file whole through an <see cref="AtomicFileWriter"/>, or updates the document that the file holds.</summary>
/// <remarks>
/// <para>
/// Every write and update of one file takes the lock of its path, so a store that shares the path with this one, and another thread,
/// take turns inside the process. An update compares the file with what it read immediately before the publish and reads again when they differ,
/// so a write by another process in between is not lost; the residual race is a write that lands between that comparison and the publish itself.
/// </para>
/// <para>
/// A publish that removes the old file and cannot move the new content onto it leaves the content in a staged file. The writer moves it onto the file
/// in a few further attempts, and otherwise keeps it under the recovery name of <see cref="StateFileRecovery"/>, which every read honors.
/// </para>
/// </remarks>
internal sealed class StateFileWriter(AtomicFilePrimitives primitives)
{
	private const int MaxUpdateAttempts = 4;

	// The waits between the attempts to move a kept staged file onto the state file. The writer's own retry of a sharing violation precedes
	// each attempt, so the waits cover a holder that outlasts it.
	private static readonly TimeSpan[] s_recoveryDelays = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300)];

	private readonly AtomicFileWriter _writer = new(primitives);

	/// <summary>Replaces the content of a file, or creates the file and its folder.</summary>
	/// <param name="stateFolderPath">The folder of the file, which the write creates when it is missing.</param>
	/// <param name="filePath">The normalized path of the file.</param>
	/// <param name="content">The complete new content.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	internal async Task<WorkspaceStateWriteResult> WriteAsync(
		string stateFolderPath,
		string filePath,
		ReadOnlyMemory<byte> content,
		CancellationToken cancellationToken
	)
	{
		SemaphoreSlim gate = StateFileLockSet.For(filePath);

		if (!await TryEnterAsync(gate, cancellationToken).ConfigureAwait(false))
			return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled);

		try
		{
			AtomicWriteResult written = await PublishAsync(stateFolderPath, filePath, content, precondition: null, cancellationToken)
				.ConfigureAwait(false);

			return Map(written);
		}
		finally
		{
			gate.Release();
		}
	}

	/// <summary>Reads the document of a file, lets a callback change it and publishes the result whole.</summary>
	/// <param name="stateFolderPath">The folder of the file, which the update creates when it is missing.</param>
	/// <param name="filePath">The normalized path of the file.</param>
	/// <param name="typeInfo">The serialization metadata of the document.</param>
	/// <param name="update">
	/// Receives the document, or <see langword="null"/> when the file is missing, and returns the new document or <see langword="null"/>
	/// to change nothing.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the update.</param>
	/// <remarks>
	/// A file that exists and does not decode ends the update as failed without a call of <paramref name="update"/>, so the file stays
	/// as it is. A missing file whose recovery file exists passes the document of the recovery file, and the publish removes the recovery file.
	/// </remarks>
	internal async Task<WorkspaceStateWriteResult> UpdateAsync<T>(
		string stateFolderPath,
		string filePath,
		JsonTypeInfo<T> typeInfo,
		Func<T?, T?> update,
		CancellationToken cancellationToken
	)
		where T : class
	{
		SemaphoreSlim gate = StateFileLockSet.For(filePath);

		if (!await TryEnterAsync(gate, cancellationToken).ConfigureAwait(false))
			return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled);

		try
		{
			for (int attempt = 0; attempt < MaxUpdateAttempts; attempt++)
			{
				StateFileRead read = await StateFileReader.ReadAsync(filePath, cancellationToken).ConfigureAwait(false);
				WorkspaceStateReadResult<T> current = StateDocumentCodec.Decode(read.Result, typeInfo);

				switch (current.Outcome)
				{
					case WorkspaceStateReadOutcome.Canceled:
						return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled);

					case WorkspaceStateReadOutcome.Failed:
						return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Failed, current.Exception);
				}

				if (update(current.Value) is not { } next)
					return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Unchanged);

				byte[] content = StateDocumentCodec.Encode(next, typeInfo);

				if (!read.FromRecovery && read.Result.Outcome is WorkspaceStateReadOutcome.Read && read.Result.Value.Span.SequenceEqual(content))
					return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Unchanged);

				AtomicWriteResult written = await PublishAsync(
						stateFolderPath,
						filePath,
						content,
						precondition: token => StillHoldsAsync(filePath, read.Result, token),
						cancellationToken
					)
					.ConfigureAwait(false);

				// A rejection means another process wrote the file after the read, so the next pass reads its content.
				if (written.Outcome is not AtomicWriteOutcome.Rejected)
					return Map(written);
			}

			return new WorkspaceStateWriteResult(
				WorkspaceStateWriteOutcome.Failed,
				new IOException($"'{filePath}' kept changing while it was updated.")
			);
		}
		finally
		{
			gate.Release();
		}
	}

	private static async Task<bool> TryEnterAsync(SemaphoreSlim gate, CancellationToken cancellationToken)
	{
		try
		{
			await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}

	private static WorkspaceStateWriteResult Map(AtomicWriteResult written)
	{
		return written.Outcome switch
		{
			AtomicWriteOutcome.Written => new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Written),
			AtomicWriteOutcome.Canceled => new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled),

			AtomicWriteOutcome.PublishStateUnknown => new WorkspaceStateWriteResult(
				WorkspaceStateWriteOutcome.PublishStateUnknown,
				written.Exception ?? new IOException("The state file was published with an unknown effect.")
			),

			_ => new WorkspaceStateWriteResult(
				WorkspaceStateWriteOutcome.Failed,
				written.Exception ?? new IOException("The state file was not written.")
			),
		};
	}

	// The precondition runs once the content is staged, so the window it leaves is the publish itself. The file still holds what the update
	// read when it reads as the same bytes, or as missing with no recovery file, whichever the update saw.
	private static async Task<bool> StillHoldsAsync(
		string filePath,
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> baseline,
		CancellationToken cancellationToken
	)
	{
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> now = (
			await StateFileReader.ReadAsync(filePath, cancellationToken).ConfigureAwait(false)
		).Result;

		return now.Outcome switch
		{
			WorkspaceStateReadOutcome.Read => baseline.Outcome is WorkspaceStateReadOutcome.Read && now.Value.Span.SequenceEqual(baseline.Value.Span),
			WorkspaceStateReadOutcome.Missing => baseline.Outcome is WorkspaceStateReadOutcome.Missing,
			WorkspaceStateReadOutcome.Canceled => throw new OperationCanceledException(cancellationToken),
			_ => throw now.Exception ?? new IOException($"'{filePath}' could not be read."),
		};
	}

	private async Task<AtomicWriteResult> PublishAsync(
		string stateFolderPath,
		string filePath,
		ReadOnlyMemory<byte> content,
		Func<CancellationToken, Task<bool>>? precondition,
		CancellationToken cancellationToken
	)
	{
		try
		{
			Directory.CreateDirectory(stateFolderPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, exception);
		}

		AtomicWriteOptions? options = precondition is null ? null : new AtomicWriteOptions { Precondition = precondition };

		AtomicWriteResult written = await _writer.WriteAsync(destinationPath: filePath, content, options, cancellationToken).ConfigureAwait(false);

		if (written is { Outcome: AtomicWriteOutcome.PublishStateUnknown, StagedFilePath: { } stagedPath })
			return await RecoverAsync(filePath, stagedPath, written.Exception).ConfigureAwait(false);

		if (written.Outcome is AtomicWriteOutcome.Written)
			RemoveRecoveryFile(filePath);

		return written;
	}

	// The replace removed the state file and the staged file holds the only copy of the new content. The staged file is moved onto the state file
	// in a few attempts that do not observe the caller's token, because a cancellation here would leave the file missing. When that fails
	// the staged file is moved to the recovery name, which every read honors, and the result stays unknown. A file that another writer put at the
	// path meanwhile is complete, so the staged file is removed and the write is rejected.
	private async Task<AtomicWriteResult> RecoverAsync(string filePath, string stagedPath, Exception? publishException)
	{
		Exception? moveException = null;

		for (int attempt = 0; attempt <= s_recoveryDelays.Length; attempt++)
		{
			if (attempt > 0)
				await Task.Delay(s_recoveryDelays[attempt - 1], CancellationToken.None).ConfigureAwait(false);

			if (primitives.FileExists(filePath))
			{
				await DeleteBestEffortAsync(stagedPath).ConfigureAwait(false);
				return new AtomicWriteResult(AtomicWriteOutcome.Rejected);
			}

			try
			{
				await SharingViolationRetry.RunAsync(() => primitives.MoveFile(stagedPath, filePath), CancellationToken.None).ConfigureAwait(false);
				RemoveRecoveryFile(filePath);

				return new AtomicWriteResult(AtomicWriteOutcome.Written);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				moveException = exception;
			}
		}

		string recoveryPath = StateFileRecovery.PathOf(filePath);
		List<Exception> causes = [.. new[] { publishException, moveException }.OfType<Exception>()];

		try
		{
			await SharingViolationRetry
				.RunAsync(
					() =>
					{
						if (primitives.FileExists(recoveryPath))
							primitives.ReplaceFile(stagedPath, recoveryPath);
						else
							primitives.MoveFile(stagedPath, recoveryPath);
					},

					CancellationToken.None
				)
				.ConfigureAwait(false);

			return new AtomicWriteResult(
				AtomicWriteOutcome.PublishStateUnknown,

				new IOException(
					$"The replace removed '{filePath}' and the new content could not be moved onto it. The content is kept in '{recoveryPath}', which reads use while '{filePath}' is missing.",
					new AggregateException(causes)
				)
			);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			causes.Add(exception);

			return new AtomicWriteResult(
				AtomicWriteOutcome.PublishStateUnknown,

				new IOException(
					$"The replace removed '{filePath}' and the new content could not be moved onto it or to '{recoveryPath}'. The content is kept in '{stagedPath}'.",
					new AggregateException(causes)
				)
			);
		}
	}

	// The state file was published, so a recovery file beside it holds older content and must not come back if the file is deleted later.
	private void RemoveRecoveryFile(string filePath)
	{
		try
		{
			primitives.DeleteFile(StateFileRecovery.PathOf(filePath));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A recovery file that stays is harmless while the state file exists, and the next publish removes it again.
		}
	}

	private async Task DeleteBestEffortAsync(string path)
	{
		try
		{
			await SharingViolationRetry.RunAsync(() => primitives.DeleteFile(path), CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The file is a leftover that only costs space, and the result already tells the caller what happened to its write.
		}
	}
}
