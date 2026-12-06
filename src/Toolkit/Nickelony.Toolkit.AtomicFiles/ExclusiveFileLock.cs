namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Holds a lock file that only one process can hold at a time, and that goes away when the lock is released or the process ends.</summary>
/// <remarks>
/// <para>
/// The file is opened without sharing for writing and with the delete-on-close option, so another process cannot open it for
/// writing while this handle lives, and a process that crashes or is killed leaves no lock behind, because the system closes
/// its handles. A contender that fails to take the lock reads the holder data that the holder wrote into the file,
/// such as its process id and its user name, to tell the person who has the folder.
/// </para>
/// <para>
/// The lock does not stop a process that ignores the lock file, and it guards a folder only among processes that agree to look.
/// </para>
/// <para>
/// On a Unix-like system the lock is the advisory exclusive lock that .NET takes for a file opened without sharing, so it holds
/// among the processes that use this type. That lock also refuses the read of a contender, so a contender there learns that
/// the lock is held and gets no holder data. A process that crashes leaves the file behind there, without its lock, and
/// the next caller takes it.
/// </para>
/// </remarks>
public sealed class ExclusiveFileLock : IDisposable
{
	private readonly FileStream _stream;

	private ExclusiveFileLock(string path, FileStream stream)
	{
		FilePath = path;
		_stream = stream;
	}

	/// <summary>The full path of the lock file.</summary>
	public string FilePath { get; }

	/// <summary>Takes the lock when no other process holds it, and records the holder in the file.</summary>
	/// <param name="path">The path of the lock file, whose folder is created when it is absent.</param>
	/// <param name="holderData">
	/// What a contender reads to learn who holds the lock, such as a JSON document with a process id and a user name; empty for none.
	/// </param>
	/// <returns>
	/// The lock; or who holds it; or why no lock could be made, as a refused folder or a file system that has no share modes.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <remarks>
	/// The call never throws for an I/O or an authorization error, which it reports as <see cref="ExclusiveFileLockOutcome.Unavailable"/>.
	/// </remarks>
	public static ExclusiveFileLockResult Acquire(string path, ReadOnlySpan<byte> holderData = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		string full = System.IO.Path.GetFullPath(path);

		try
		{
			if (System.IO.Path.GetDirectoryName(full) is { Length: > 0 } folder)
				_ = Directory.CreateDirectory(folder);

			// Windows enforces the share mode, so a contender may still read the holder. A Unix-like system takes a shared advisory lock for any
			// share mode but None, and two shared locks do not exclude each other, so only None makes the lock exclusive there.
			FileShare share = OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;
			var stream = new FileStream(full, FileMode.OpenOrCreate, FileAccess.ReadWrite, share, bufferSize: 1, FileOptions.DeleteOnClose);

			try
			{
				stream.SetLength(0);
				stream.Write(holderData);
				stream.Flush();

				return new ExclusiveFileLockResult(ExclusiveFileLockOutcome.Acquired, new ExclusiveFileLock(full, stream));
			}
			catch
			{
				stream.Dispose();

				throw;
			}
		}
		catch (IOException exception) when (SharingViolationRetry.IsSharingViolation(exception) || (!OperatingSystem.IsWindows() && File.Exists(full)))
		{
			return new ExclusiveFileLockResult(ExclusiveFileLockOutcome.HeldByOther, HolderData: ReadHolder(full));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			return new ExclusiveFileLockResult(ExclusiveFileLockOutcome.Unavailable, Exception: exception);
		}
	}

	/// <summary>Releases the lock and deletes the lock file; releasing again does nothing.</summary>
	public void Dispose() => _stream.Dispose();

	private static ReadOnlyMemory<byte>? ReadHolder(string path)
	{
		try
		{
			using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using var buffer = new MemoryStream();

			stream.CopyTo(buffer);

			// A holder that wrote nothing, or has not written yet, leaves an empty file, which reads as no data and not as empty data.
			if (buffer.Length == 0)
				return null;

			return buffer.ToArray();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The holder has the file but has not written yet, or the file is being deleted, so the lock is held all the same.
			return null;
		}
	}
}

/// <summary>Classifies how an attempt to take an <see cref="ExclusiveFileLock"/> ended.</summary>
public enum ExclusiveFileLockOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The caller holds the lock.</summary>
	Acquired = 1,

	/// <summary>Another process holds the lock.</summary>
	HeldByOther = 2,

	/// <summary>No lock could be made, such as for a folder that refuses a new file.</summary>
	Unavailable = 3,
}

/// <summary>Contains the outcome of an attempt to take an <see cref="ExclusiveFileLock"/>.</summary>
/// <param name="Outcome">How the attempt ended.</param>
/// <param name="Lock">The lock for <see cref="ExclusiveFileLockOutcome.Acquired"/>, which the caller disposes; otherwise, <see langword="null"/>.</param>
/// <param name="HolderData">
/// The bytes that the holder wrote into the file for <see cref="ExclusiveFileLockOutcome.HeldByOther"/>, or <see langword="null"/>
/// when the holder has not written yet or wrote nothing, or the lock refuses the read, as it does on a Unix-like system.
/// </param>
/// <param name="Exception">The error for <see cref="ExclusiveFileLockOutcome.Unavailable"/>; otherwise, <see langword="null"/>.</param>
public sealed record ExclusiveFileLockResult(
	ExclusiveFileLockOutcome Outcome,
	ExclusiveFileLock? Lock = null,
	ReadOnlyMemory<byte>? HolderData = null,
	Exception? Exception = null
);
