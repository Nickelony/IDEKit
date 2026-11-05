using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Writes a state file whole through an <see cref="AtomicFileWriter"/>, or updates the document that the file holds.</summary>
/// <remarks>
/// Every write and update of one file takes the lock of its path, so a store that shares the path with this one, and another thread, take turns
/// inside the process. An update compares the file with what it read immediately before the publish and reads again when they differ, so a write by
/// another process in between is not lost; the residual race is a write that lands between that comparison and the publish itself.
/// </remarks>
internal sealed class StateFileWriter(AtomicFileWriter writer)
{
	private const int MaxUpdateAttempts = 4;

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
			AtomicWriteResult written = await PublishAsync(stateFolderPath, filePath, content, precondition: null, cancellationToken).ConfigureAwait(false);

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
	/// <param name="update">Receives the document, or <see langword="null"/> when the file is missing, and returns the new document or <see langword="null"/> to change nothing.</param>
	/// <param name="cancellationToken">A token that can cancel the update.</param>
	/// <remarks>
	/// A file that exists and does not decode ends the update as failed without a call of <paramref name="update"/>, so the file stays as it is.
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
				WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await StateFileReader.ReadAsync(filePath, cancellationToken).ConfigureAwait(false);
				WorkspaceStateReadResult<T> current = StateDocumentCodec.Decode(read, typeInfo);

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
				bool existed = read.Outcome is WorkspaceStateReadOutcome.Read;

				if (existed && read.Value.Span.SequenceEqual(content))
					return new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Unchanged);

				ReadOnlyMemory<byte> readBytes = read.Value;

				AtomicWriteResult written = await PublishAsync(
						stateFolderPath,
						filePath,
						content,
						token => StillHoldsAsync(filePath, existed, readBytes, token),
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

	private static WorkspaceStateWriteResult Map(AtomicWriteResult written) =>
		written.Outcome switch
		{
			AtomicWriteOutcome.Written => new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Written),
			AtomicWriteOutcome.Canceled => new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Canceled),
			_ => new WorkspaceStateWriteResult(WorkspaceStateWriteOutcome.Failed, written.Exception ?? new IOException("The state file was not written.")),
		};

	// The precondition runs once the content is staged, so the window it leaves is the publish itself.
	private static async Task<bool> StillHoldsAsync(string filePath, bool existed, ReadOnlyMemory<byte> readBytes, CancellationToken cancellationToken)
	{
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> now = await StateFileReader.ReadAsync(filePath, cancellationToken).ConfigureAwait(false);

		return now.Outcome switch
		{
			WorkspaceStateReadOutcome.Read => existed && now.Value.Span.SequenceEqual(readBytes.Span),
			WorkspaceStateReadOutcome.Missing => !existed,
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

		return await writer.WriteAsync(filePath, content, options, cancellationToken).ConfigureAwait(false);
	}
}
