using Microsoft.Win32.SafeHandles;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Reads the bytes of a state file and reports a missing file, an unreadable file and a canceled read as outcomes.</summary>
internal static class StateFileReader
{
	/// <summary>Reads a whole file.</summary>
	/// <param name="filePath">The path of the file.</param>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <remarks>
	/// The file is opened with write and delete sharing, so a read neither blocks nor fails a publish that replaces the file meanwhile.
	/// </remarks>
	internal static async Task<WorkspaceStateReadResult<ReadOnlyMemory<byte>>> ReadAsync(string filePath, CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			using SafeFileHandle handle = File.OpenHandle(
				filePath,
				FileMode.Open,
				FileAccess.Read,
				FileShare.ReadWrite | FileShare.Delete,
				FileOptions.Asynchronous
			);

			byte[] buffer = new byte[RandomAccess.GetLength(handle)];
			int total = 0;

			while (total < buffer.Length)
			{
				int read = await RandomAccess.ReadAsync(handle, buffer.AsMemory(total), total, cancellationToken).ConfigureAwait(false);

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
