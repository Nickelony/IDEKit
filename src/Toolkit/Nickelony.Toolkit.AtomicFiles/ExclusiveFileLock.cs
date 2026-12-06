using System.Diagnostics;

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
	private static readonly TimeSpan s_retryInterval = TimeSpan.FromMilliseconds(100.0);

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
			return new ExclusiveFileLockResult(ExclusiveFileLockOutcome.HeldByOther, HolderData: ReadHolder(full), Exception: exception);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			return new ExclusiveFileLockResult(ExclusiveFileLockOutcome.Unavailable, Exception: exception);
		}
	}

	/// <summary>
	/// Takes the lock as <see cref="Acquire"/> does, and while another process holds it or the file refuses a try, tries again
	/// with an asynchronous delay until the lock is taken or the time is up.
	/// </summary>
	/// <param name="path">The path of the lock file, whose folder is created when it is absent.</param>
	/// <param name="timeout">
	/// How long to keep trying while the lock is held or the file refuses a try; <see cref="TimeSpan.Zero"/> tries once, and
	/// <see cref="Timeout.InfiniteTimeSpan"/> tries until the token is canceled.
	/// </param>
	/// <param name="holderData">
	/// What a contender reads to learn who holds the lock, such as a JSON document with a process id and a user name; empty for none.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>
	/// The lock, as <see cref="Acquire"/> reports it. When the time is up, the result of the last attempt:
	/// <see cref="ExclusiveFileLockOutcome.HeldByOther"/> with the holder data and the error of that attempt, or
	/// <see cref="ExclusiveFileLockOutcome.Unavailable"/> with its error. A file that refuses a try is tried again, because
	/// the error can clear in a moment, as while a holder that lets go leaves the file delete-pending behind another open
	/// handle. <see cref="ExclusiveFileLockOutcome.Unavailable"/> ends the wait at once only when the folder of the lock file
	/// cannot be made, and <see cref="ExclusiveFileLockOutcome.Canceled"/> says that the token ended the wait.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="timeout"/> is negative and is not <see cref="Timeout.InfiniteTimeSpan"/>.
	/// </exception>
	/// <remarks>
	/// A timeout is a result and not an exception. Use this member where code awaits and cannot hold a thread for the wait, as it
	/// can with <c>Nickelony.Toolkit.AsyncCoordination.Threading.CrossProcessGate</c>, whose mutex belongs to the thread that
	/// took it. The first attempt runs on the calling thread before the call returns; the later ones run on a pool thread after an
	/// asynchronous delay of 100 milliseconds, which a lock between processes does not need to be shorter than. With
	/// <see cref="Timeout.InfiniteTimeSpan"/> the wait ends only when the lock is taken or the token is canceled. The call never
	/// throws for an I/O or an authorization error, and never for the token.
	/// </remarks>
	public static Task<ExclusiveFileLockResult> AcquireAsync(
		string path,
		TimeSpan timeout,
		ReadOnlyMemory<byte> holderData = default,
		CancellationToken cancellationToken = default
	)
	{
		// The arguments are checked here and not in the async body, so a bad one throws from the call and does not fault the returned task.
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		if (timeout < TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
			throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The timeout is negative and is not Timeout.InfiniteTimeSpan.");

		// The folder is made once, and a folder that cannot be made ends the wait at once, because a delay does not fix it.
		try
		{
			if (System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) is { Length: > 0 } folder)
				_ = Directory.CreateDirectory(folder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			return Task.FromResult(new ExclusiveFileLockResult(ExclusiveFileLockOutcome.Unavailable, Exception: exception));
		}

		return AcquireCoreAsync(path, timeout, holderData, cancellationToken);
	}

	/// <summary>Releases the lock and deletes the lock file; releasing again does nothing.</summary>
	public void Dispose() => _stream.Dispose();

	private static async Task<ExclusiveFileLockResult> AcquireCoreAsync(
		string path,
		TimeSpan timeout,
		ReadOnlyMemory<byte> holderData,
		CancellationToken cancellationToken
	)
	{
		long start = Stopwatch.GetTimestamp();

		while (true)
		{
			if (cancellationToken.IsCancellationRequested)
				return new ExclusiveFileLockResult(ExclusiveFileLockOutcome.Canceled);

			ExclusiveFileLockResult attempt = Acquire(path, holderData.Span);

			// Another process holds the lock, or the file refuses a try, as it does while a holder that let go is still delete-pending
			// behind another open handle; a delay fixes both, so only a lock taken ends the wait before the time is up.
			if (attempt.Outcome is ExclusiveFileLockOutcome.Acquired)
				return attempt;

			TimeSpan delay = s_retryInterval;

			if (timeout != Timeout.InfiniteTimeSpan)
			{
				TimeSpan remaining = timeout - Stopwatch.GetElapsedTime(start);

				if (remaining <= TimeSpan.Zero)
					return attempt;

				delay = remaining < delay ? remaining : delay;
			}

			try
			{
				await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return new ExclusiveFileLockResult(ExclusiveFileLockOutcome.Canceled);
			}
		}
	}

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
/// <remarks>
/// The enum can grow as the lock learns another way for an attempt to end, so a host that switches over it keeps a
/// default branch.
/// </remarks>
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

	/// <summary>The token that <see cref="ExclusiveFileLock.AcquireAsync"/> received ended the wait before the lock was taken.</summary>
	Canceled = 4,
}

/// <summary>Contains the outcome of an attempt to take an <see cref="ExclusiveFileLock"/>.</summary>
/// <param name="Outcome">How the attempt ended.</param>
/// <param name="Lock">The lock for <see cref="ExclusiveFileLockOutcome.Acquired"/>, which the caller disposes; otherwise, <see langword="null"/>.</param>
/// <param name="HolderData">
/// The bytes that the holder wrote into the file for <see cref="ExclusiveFileLockOutcome.HeldByOther"/>, or <see langword="null"/>
/// when the holder has not written yet or wrote nothing, or the lock refuses the read, as it does on a Unix-like system.
/// </param>
/// <param name="Exception">
/// The error for <see cref="ExclusiveFileLockOutcome.Unavailable"/>, or the sharing error that showed the lock held for
/// <see cref="ExclusiveFileLockOutcome.HeldByOther"/>; otherwise, <see langword="null"/>.
/// </param>
public sealed record ExclusiveFileLockResult(
	ExclusiveFileLockOutcome Outcome,
	ExclusiveFileLock? Lock = null,
	ReadOnlyMemory<byte>? HolderData = null,
	Exception? Exception = null
);
