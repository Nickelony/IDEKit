using System.Buffers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Reads a local file together with its stamp, and captures the stamp of a path.</summary>
/// <remarks>
/// The stamp of a read is built from the bytes that the read returned, so its length and hash describe the content
/// the caller holds even when a concurrent writer changes the file meanwhile. Its write time comes from the open file
/// before the first byte is read, so a write during the read or after it leaves another time than the stamp has. A folder
/// and a missing file are reported as states of their own, never as an empty file. The hash covers the whole file, where
/// the content fingerprint of a watcher's <c>FileSnapshotEntry</c> samples a large one, because the store compares stamps
/// before it overwrites a file and a missed change there would lose data.
/// </remarks>
internal static class FileStampReader
{
	internal static async Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// A folder is not a missing file: reporting it as missing would let the store track a
		// folder path as a new empty document whose later writes and deletes fail.
		if (Directory.Exists(path))
			return FileReadResult.Directory;

		if (!File.Exists(path))
			return FileReadResult.Missing;

		try
		{
			(byte[] bytes, FileStamp stamp) = await ReadBytesAsync(path, cancellationToken).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			return FileReadResult.FromBytes(bytes, stamp);
		}
		catch (FileNotFoundException)
		{
			// The file vanished between the existence probe and the open. The requested end state, no
			// file, still holds, so a missing file is reported instead of a load failure.
			return FileReadResult.Missing;
		}
		catch (DirectoryNotFoundException)
		{
			return FileReadResult.Missing;
		}
	}

	internal static async Task<FileStamp> CaptureAsync(string path, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// A folder is not a missing file: reporting it as missing would let the store treat a path
		// occupied by a folder as absent and retarget a document onto it. The folder stamp mirrors
		// the folder read result so both capture paths surface the same state distinctly.
		if (Directory.Exists(path))
			return FileStamp.Directory;

		if (!File.Exists(path))
			return FileStamp.Missing;

		return await CaptureProbedFileAsync(path, cancellationToken).ConfigureAwait(false);
	}

	// Captures the stamp of a path that an existence probe found. The file can vanish between the probe and the open; the requested
	// end state, no file, still holds, so a missing stamp is reported instead of a failure.
	internal static async Task<FileStamp> CaptureProbedFileAsync(string path, CancellationToken cancellationToken)
	{
		try
		{
			return await CaptureStampFromFileAsync(path, cancellationToken).ConfigureAwait(false);
		}
		catch (FileNotFoundException)
		{
			return FileStamp.Missing;
		}
		catch (DirectoryNotFoundException)
		{
			return FileStamp.Missing;
		}
	}

	// A cheap metadata probe that only proves a mismatch: when the kind, the existence, the length or the last-write time
	// of the path differs from the expected stamp, the full stamps cannot be equal. An agreement proves nothing, because the
	// content hash is not part of the probe, so a write still checks again after staging.
	internal static bool ShapeDiffers(string path, FileStamp expectedStamp)
	{
		if (Directory.Exists(path) != expectedStamp.IsDirectory)
			return true;

		if (expectedStamp.IsDirectory)
			return false;

		bool fileExists = File.Exists(path);

		if (fileExists != expectedStamp.Exists)
			return true;

		if (!fileExists)
			return false;

		// The probe reads only metadata, so it costs a few stat calls instead of a full read and hash, and it succeeds while
		// another process holds the file open without read sharing.
		try
		{
			return GetLength(path) != expectedStamp.Length || GetLastWriteTimeUtc(path) != expectedStamp.LastWriteTimeUtc;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The file changed or became unreadable between the existence probe and the metadata
			// read: report a difference so the rejection path captures the observed state.
			return true;
		}
	}

	// A symbolic link reports the length and the last-write time of the file it finally points at, because a stamp describes
	// the bytes a read returns, and Windows reports the length of the link itself, zero. SymbolicLinkResolver resolves the path,
	// as AtomicFileWriter does to pick the file it replaces.
	internal static long GetLength(string path) => new FileInfo(SymbolicLinkResolver.Resolve(path)).Length;

	internal static DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(SymbolicLinkResolver.Resolve(path));

	// Reads the file into a pre-sized buffer instead of growing a MemoryStream and copying it again
	// with ToArray, and hashes the bytes while reading so the content is scanned once; a concurrent
	// writer can make the final length differ from the initial one.
	private static async Task<(byte[] Bytes, FileStamp Stamp)> ReadBytesAsync(string path, CancellationToken cancellationToken)
	{
		FileStream stream = new(
			path,
			mode: FileMode.Open,
			access: FileAccess.Read,
			share: FileShare.ReadWrite | FileShare.Delete,
			bufferSize: 64 * 1024,
			options: FileOptions.Asynchronous | FileOptions.SequentialScan
		);

		await using ConfiguredAsyncDisposable streamDisposal = stream.ConfigureAwait(false);

		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(stream.SafeFileHandle);
		long fileLength = stream.Length;

		if (fileLength > int.MaxValue)
			throw new IOException($"The file '{path}' is {fileLength} bytes and is too large to read into memory.");

		byte[] bytes = new byte[(int)fileLength];
		int offset = 0;

		while (offset < bytes.Length)
		{
			int read = await stream.ReadAsync(bytes.AsMemory(offset), cancellationToken).ConfigureAwait(false);

			if (read == 0)
				break;

			hash.AppendData(bytes, offset, read);
			offset += read;
		}

		return (offset == bytes.Length ? bytes : bytes[..offset], CreateStamp(length: offset, lastWriteTimeUtc, hash));
	}

	// Streams the file once and hashes while reading so the length and hash describe the same byte
	// sequence without buffering the whole file in memory.
	private static async Task<FileStamp> CaptureStampFromFileAsync(string path, CancellationToken cancellationToken)
	{
		FileStream stream = new(
			path,
			mode: FileMode.Open,
			access: FileAccess.Read,
			share: FileShare.ReadWrite | FileShare.Delete,
			bufferSize: 64 * 1024,
			options: FileOptions.Asynchronous | FileOptions.SequentialScan
		);

		await using ConfiguredAsyncDisposable streamDisposal = stream.ConfigureAwait(false);

		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

		DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(stream.SafeFileHandle);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
		long length = 0;

		try
		{
			int read;

			while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				hash.AppendData(buffer, 0, read);
				length += read;
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}

		return CreateStamp(length, lastWriteTimeUtc, hash);
	}

	private static FileStamp CreateStamp(long length, DateTime lastWriteTimeUtc, IncrementalHash hash) =>
		new(Exists: true, length, lastWriteTimeUtc, ContentHash: Convert.ToHexString(hash.GetHashAndReset()));

	// Returns the stamp of a file that the caller wrote or moved itself. The file can have another time than the caller knows, and then
	// only the hash tells whether the caller or another program gave it that. The stamp of another program is not returned, because the
	// caller would take the text of that program for its own and overwrite it with the next write.
	internal static async Task<FileStamp> CaptureOwnAsync(string path, FileStamp ownStamp)
	{
		if (!ShapeDiffers(path, ownStamp))
			return ownStamp;

		return await CaptureOrNullAsync(path).ConfigureAwait(false) is { } stamp && HasSameContent(stamp, ownStamp) ? stamp : ownStamp;
	}

	internal static bool HasSameContent(FileStamp first, FileStamp second) =>
		string.Equals(first.ContentHash, second.ContentHash, StringComparison.Ordinal);

	internal static async Task<FileStamp?> CaptureOrNullAsync(string path)
	{
		try
		{
			if (!File.Exists(path))
				return FileStamp.Missing;

			return await CaptureStampFromFileAsync(path, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			return null;
		}
	}
}
