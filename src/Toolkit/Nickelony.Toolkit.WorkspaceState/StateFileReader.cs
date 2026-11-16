using Microsoft.Win32.SafeHandles;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>
/// Reads the bytes of a state file and reports a missing file, an unreadable file and a canceled read as outcomes.
/// </summary>
internal static class StateFileReader
{
	/// <summary>
	/// The largest state file a read accepts, in bytes; a larger file reads as failed instead of filling memory.
	/// </summary>
	internal const long MaxStateFileBytes = 64L * 1024 * 1024;

	/// <summary>
	/// Reads a state file, or its recovery file when the state file is missing and the recovery file exists.
	/// </summary>
	/// <remarks>
	/// A recovery file exists only after a publish removed the state file and could not move
	/// the new content onto it, so it holds the newest content. A recovery file that cannot be read makes the read
	/// fail rather than report the file as missing, so no caller builds on a state that omits it. A writer may publish
	/// the state file and remove the recovery file between the two reads, so a read that finds
	/// both missing reads the state file once more. The two fallback reads probe for the file first, so a state file
	/// that was never written costs one failed open.
	/// </remarks>
	internal static async Task<StateFileReadResult> ReadAsync(string filePath, CancellationToken cancellationToken)
	{
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> file = await ReadFileAsync(filePath, cancellationToken).ConfigureAwait(false);

		if (file.Outcome is not WorkspaceStateReadOutcome.Missing)
			return new StateFileReadResult(file, FromRecovery: false);

		WorkspaceStateReadResult<ReadOnlyMemory<byte>> recovery = await ReadIfPresentAsync(StateFileRecovery.PathOf(filePath), cancellationToken)
			.ConfigureAwait(false);

		if (recovery.Outcome is not WorkspaceStateReadOutcome.Missing)
			return new StateFileReadResult(recovery, FromRecovery: true);

		return new StateFileReadResult(await ReadIfPresentAsync(filePath, cancellationToken).ConfigureAwait(false), FromRecovery: false);
	}

	// Path.Exists is true for a file and for a directory, so only an absent path skips the open and a directory still reaches the open's
	// failure. It only decides whether an open is worth attempting: a path that vanishes after the probe still ends in the open's own
	// not-found handling, so the probe adds no race.
	private static Task<WorkspaceStateReadResult<ReadOnlyMemory<byte>>> ReadIfPresentAsync(string filePath, CancellationToken cancellationToken)
	{
		if (Path.Exists(filePath))
			return ReadFileAsync(filePath, cancellationToken);

		return Task.FromResult(
			new WorkspaceStateReadResult<ReadOnlyMemory<byte>>(
				cancellationToken.IsCancellationRequested ? WorkspaceStateReadOutcome.Canceled : WorkspaceStateReadOutcome.Missing
			)
		);
	}

	/// <summary>Reads a whole file.</summary>
	/// <param name="filePath">The path of the file.</param>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <remarks>
	/// The file is opened with write and delete sharing, so a read neither blocks nor fails a publish
	/// that replaces the file meanwhile. An open that meets a sharing violation, such as a backup tool that holds
	/// the file without sharing, is retried.
	/// </remarks>
	private static async Task<WorkspaceStateReadResult<ReadOnlyMemory<byte>>> ReadFileAsync(string filePath, CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			SafeFileHandle? opened = null;

			await SharingViolationRetry
				.RunAsync(
					() =>
						opened = File.OpenHandle(
							path: filePath,
							mode: FileMode.Open,
							access: FileAccess.Read,
							share: FileShare.ReadWrite | FileShare.Delete,
							options: FileOptions.Asynchronous
						),

					cancellationToken
				)
				.ConfigureAwait(false);

			using SafeFileHandle handle = opened ?? throw new InvalidOperationException("The retry ran the open without producing a handle.");

			long length = RandomAccess.GetLength(handle);

			if (length > MaxStateFileBytes)
				throw new IOException($"'{filePath}' holds {length} bytes, which is past the {MaxStateFileBytes} bytes that a state file may hold.");

			byte[] buffer = new byte[length];
			int total = 0;

			while (total < buffer.Length)
			{
				int read = await RandomAccess
					.ReadAsync(handle, buffer: buffer.AsMemory(total), fileOffset: total, cancellationToken)
					.ConfigureAwait(false);

				if (read == 0)
					break;

				total += read;
			}

			return new WorkspaceStateReadResult<ReadOnlyMemory<byte>>(WorkspaceStateReadOutcome.Read, buffer.AsMemory(0, total));
		}
		catch (OperationCanceledException)
		{
			return new WorkspaceStateReadResult<ReadOnlyMemory<byte>>(WorkspaceStateReadOutcome.Canceled);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return new WorkspaceStateReadResult<ReadOnlyMemory<byte>>(WorkspaceStateReadOutcome.Missing);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new WorkspaceStateReadResult<ReadOnlyMemory<byte>>(WorkspaceStateReadOutcome.Failed, default, exception);
		}
	}
}
