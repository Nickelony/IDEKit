using System.Collections.Concurrent;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>
/// Writes a state file whole through an <see cref="AtomicFileWriter"/>, or updates the document that the file holds.
/// </summary>
/// <remarks>
/// Every write and update of one file takes the lock of its path, so a store that shares the path
/// with this one, and another thread, take turns inside the process. An update compares the file with what it read
/// immediately before the publish and reads again when they differ. A staged file that could not be moved
/// onto the file is handed to <see cref="StateFileRecovery"/>. The write that creates the state folder also applies
/// the <see cref="StateFolderMarkApplier"/> of the store, before it stages the file.
/// </remarks>
internal sealed class StateFileWriter(AtomicFilePrimitives primitives, StateFolderMarkApplier? markApplier)
{
	private const int MaxUpdateAttempts = 4;

	// The lock belongs to the path and not to a store, so two stores over the same folder, and two threads, take turns. The path is compared
	// without regard to case, so two spellings of one file share a lock on a file system that ignores case. On a file system that does not, two
	// files whose names differ only in case wait for each other, which costs a moment and never a lost update. The set keeps one semaphore for
	// each state file that the process touched, which is a handful for a workspace.
	private static readonly ConcurrentDictionary<string, SemaphoreSlim> s_locks = new(StringComparer.OrdinalIgnoreCase);

	private readonly AtomicFileWriter _writer = new(primitives);
	private readonly StateFileRecovery _recovery = new(primitives);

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
		SemaphoreSlim gate = LockOf(filePath);

		if (!await TryEnterAsync(gate, cancellationToken).ConfigureAwait(false))
			return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled);

		try
		{
			AtomicWriteResult written = await PublishAsync(stateFolderPath, filePath, content, checkPreconditionAsync: null, cancellationToken)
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
	/// Receives the document, or <see langword="null"/> when the file is missing, and returns the new document
	/// or <see langword="null"/> to change nothing.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the update.</param>
	/// <remarks>
	/// A file that exists and does not decode ends the update as undecodable without a call of <paramref name="update"/>,
	/// and a file that could not be read ends it as failed, so the file stays as it is in both cases. A missing file
	/// whose recovery file exists passes the document of the recovery file, and the publish removes the recovery file.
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
		SemaphoreSlim gate = LockOf(filePath);

		if (!await TryEnterAsync(gate, cancellationToken).ConfigureAwait(false))
			return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled);

		try
		{
			for (int attempt = 0; attempt < MaxUpdateAttempts; attempt++)
			{
				StateFileReadResult read = await StateFileReader.ReadAsync(filePath, cancellationToken).ConfigureAwait(false);
				WorkspaceStateReadResult<T> current = StateDocumentCodec.Decode(read.Result, typeInfo);

				switch (current.Outcome)
				{
					case WorkspaceStateReadOutcome.Canceled:
						return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled);

					case WorkspaceStateReadOutcome.Undecodable:
						return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Undecodable, current.Exception);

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
						checkPreconditionAsync: token => StillHoldsAsync(filePath, read.Result, token),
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

	private static SemaphoreSlim LockOf(string filePath) => s_locks.GetOrAdd(filePath, static _ => new SemaphoreSlim(1, 1));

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

	// A state folder or a state file that is a symbolic link or a junction would send the write wherever the link points, so a workspace that
	// plants one could redirect the state of its user to any file the user may write. The check runs at each write, because the link may
	// appear after the store was created.
	private static IOException? FindLinkRefusal(string stateFolderPath, string filePath)
	{
		if (StateLinkCheck.IsLink(stateFolderPath))
			return new IOException($"The state folder '{stateFolderPath}' is a symbolic link or a junction, so nothing is written through it.");

		return StateLinkCheck.IsLink(filePath)
			? new IOException($"The state file '{filePath}' is a link, so nothing is written through it.")
			: null;
	}

	// The next write must find the folder missing and mark it again, so a folder that this write created and could not mark does not stay unmarked.
	// The applier hides the folder before it writes the ignore file and deletes a half-written one, so a new folder is empty at this point. A folder
	// that holds anything else is not ours to remove.
	private static void RemoveEmptyFolder(string stateFolderPath)
	{
		try
		{
			Directory.Delete(stateFolderPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The folder is not empty or cannot be removed, and the failed write already reports the reason that matters.
		}
	}

	private async Task<AtomicWriteResult> PublishAsync(
		string stateFolderPath,
		string filePath,
		ReadOnlyMemory<byte> content,
		Func<CancellationToken, Task<bool>>? checkPreconditionAsync,
		CancellationToken cancellationToken
	)
	{
		// A file past the bound that a read accepts would fail every later read and update, so nothing is published.
		if (content.Length > StateFileReader.MaxStateFileBytes)
		{
			return new AtomicWriteResult(
				AtomicWriteOutcome.Failed,
				new IOException($"The content holds {content.Length} bytes, which is past the {StateFileReader.MaxStateFileBytes} bytes that a state file may hold.")
			);
		}

		try
		{
			if (FindLinkRefusal(stateFolderPath, filePath) is { } refusal)
				return new AtomicWriteResult(AtomicWriteOutcome.Failed, refusal);

			bool isNewFolder = !Directory.Exists(stateFolderPath);

			Directory.CreateDirectory(stateFolderPath);

			if (isNewFolder && markApplier?.Apply() is { } markFailure)
			{
				RemoveEmptyFolder(stateFolderPath);
				return new AtomicWriteResult(AtomicWriteOutcome.Failed, markFailure);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, exception);
		}

		AtomicWriteOptions? options = checkPreconditionAsync is null ? null : new AtomicWriteOptions { CheckPreconditionAsync = checkPreconditionAsync };

		AtomicWriteResult written = await _writer.WriteAsync(destinationPath: filePath, content, options, cancellationToken).ConfigureAwait(false);

		if (written is { Outcome: AtomicWriteOutcome.PublishStateUnknown, StagedFilePath: { } stagedPath })
			return await _recovery.RecoverAsync(filePath, stagedPath, written.Exception).ConfigureAwait(false);

		if (written.Outcome is AtomicWriteOutcome.Written)
			_recovery.RemoveRecoveryFile(filePath);

		return written;
	}
}
