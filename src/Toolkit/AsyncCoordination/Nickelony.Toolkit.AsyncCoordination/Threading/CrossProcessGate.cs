using System.Security.Cryptography;
using System.Text;

namespace Nickelony.Toolkit.AsyncCoordination.Threading;

/// <summary>Lets one process at a time through a section, by a named mutex of the operating system.</summary>
/// <remarks>
/// <para>
/// Two processes that work in one folder, such as two builds that copy files into the folder of a tool and read its log, take
/// turns through a gate of the same name. A process that ends or is killed while it holds the turn gives it back, and the next
/// caller takes it, because the operating system reports the mutex as abandoned and this type takes it over.
/// </para>
/// <para>
/// A mutex belongs to the thread that took it, so the thread that calls <see cref="Enter"/> also disposes the turn, which a
/// synchronous section does naturally. The wait is cancelable. Only Windows can wait for a named mutex and a token
/// together, so elsewhere the wait looks at the token every 50 milliseconds.
/// </para>
/// <para>
/// The gate has no awaitable form, because a mutex cannot move between threads, so an awaitable wait would need a thread of
/// its own. A caller that takes turns across processes from asynchronous code, and cannot keep one thread through the
/// section, uses <c>ExclusiveFileLock.AcquireAsync</c> of <c>Nickelony.Toolkit.AtomicFiles</c>, which retries with an
/// asynchronous delay and reports a timeout through its result.
/// </para>
/// </remarks>
public sealed class CrossProcessGate
{
	// How long a cancellation can stay unseen where the system cannot wait for the mutex and the token together.
	private static readonly TimeSpan s_slice = TimeSpan.FromMilliseconds(50);

	private readonly string _name;

	/// <summary>Creates a gate over the mutex with a name.</summary>
	/// <param name="name">
	/// The name of the mutex, which every process that takes turns uses; on Windows, a name that starts with <c>Local\</c> is
	/// visible to the processes of one logon session, and <see cref="NameForPath"/> builds one.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
	public CrossProcessGate(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		_name = name;
	}

	/// <summary>Builds the name of a gate for a path, the same for every spelling of the path and for every process of the session.</summary>
	/// <param name="prefix">The start of the name, which tells the gates of one feature from another, such as <c>MyApp.Build</c>.</param>
	/// <param name="path">The path that the gate guards, which need not exist.</param>
	/// <returns>The name, which starts with <c>Local\</c> and ends with a hash of the full path without regard to case.</returns>
	/// <exception cref="ArgumentException"><paramref name="prefix"/> or <paramref name="path"/> is blank.</exception>
	/// <remarks>
	/// The path is made full, stripped of a trailing separator and upper-cased with the invariant culture before it is hashed, so
	/// <c>C:\Tools\</c> and <c>c:\tools</c> name one gate. A host on a file system that tells case apart accepts that two paths
	/// that differ in case share a gate.
	/// </remarks>
	public static string NameForPath(string prefix, string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		string normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).ToUpperInvariant();

		return $@"Local\{prefix}.{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))}";
	}

	/// <summary>Waits for the turn, which may be held by this process or by another one.</summary>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>
	/// The turn, which the thread that took it disposes when the section is done; disposing it again does nothing, and a
	/// dispose on another thread throws <see cref="InvalidOperationException"/> and keeps the turn.
	/// </returns>
	/// <exception cref="OperationCanceledException">The token was canceled before the turn came.</exception>
	/// <exception cref="WaitHandleCannotBeOpenedException">The name belongs to an object of another kind, such as an event or a file mapping.</exception>
	/// <exception cref="UnauthorizedAccessException">The mutex of the name exists and the caller may not use it, such as one that another user created.</exception>
	/// <exception cref="IOException">The system could not create or open the mutex.</exception>
	/// <remarks>
	/// The three exceptions after cancellation come from the creation of the mutex and leave no turn held. They are
	/// environmental, and no result carries them, so a caller that cannot let them escape catches them around the call.
	/// </remarks>
	public IDisposable Enter(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		var mutex = new Mutex(initiallyOwned: false, _name);

		try
		{
			if (!Wait(mutex, cancellationToken))
				cancellationToken.ThrowIfCancellationRequested();

			return new TurnHandle(mutex);
		}
		catch
		{
			mutex.Dispose();

			throw;
		}
	}

	// True when the turn was taken; false when the token was canceled first.
	private static bool Wait(Mutex mutex, CancellationToken cancellationToken)
	{
		try
		{
			if (OperatingSystem.IsWindows())
				return WaitHandle.WaitAny([mutex, cancellationToken.WaitHandle]) == 0;

			while (!mutex.WaitOne(s_slice))
			{
				if (cancellationToken.IsCancellationRequested)
					return false;
			}

			return true;
		}
		catch (AbandonedMutexException)
		{
			// A process that held the turn ended without giving it back, so the turn is this caller's now.
			return true;
		}
	}

	private sealed class TurnHandle(Mutex mutex) : IDisposable
	{
		private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;

		private int _isReleased;

		// Only the owner thread can release the mutex, so a dispose on another thread throws and leaves the turn to a dispose on the owner
		// thread; marking it released first would keep the turn until the owner thread ends.
		public void Dispose()
		{
			if (Volatile.Read(ref _isReleased) != 0)
				return;

			if (Environment.CurrentManagedThreadId != _ownerThreadId)
				throw new InvalidOperationException("The turn of a cross-process gate is released by the thread that entered it.");

			if (Interlocked.Exchange(ref _isReleased, 1) != 0)
				return;

			mutex.ReleaseMutex();
			mutex.Dispose();
		}
	}
}
