using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.RecycleBin;

/// <summary>
/// Sends a file or a folder to the recycle bin of Windows, with no user interface, and refuses instead of deleting
/// permanently.
/// </summary>
/// <remarks>
/// <para>
/// The shell recycles an item when its volume has a recycle bin that can take it, and otherwise deletes it for good, as for a
/// network share, a removable drive or an item larger than the bin. This type stops the operation before the shell deletes
/// anything, so an item is either in the recycle bin afterwards or untouched and an <see cref="IOException"/> says why. The
/// one other ending is a shell that gives no readable place for the item after it left its place: that is an
/// <see cref="IOException"/> too, and the call cannot tell where the item is. The message says when the shell reported the item
/// as deleted without a place in the recycle bin, which means it may be deleted for good.
/// What the user is told is the business of the host, because the operation shows no dialog, confirmation or error.
/// </para>
/// <para>
/// The shell file operation is an apartment-threaded object, so each call runs it on a thread of its own and blocks until it
/// ends. A host that calls from a UI thread uses <see cref="RecycleAsync"/>.
/// </para>
/// <para>
/// The send is available on Windows only in this version. <see cref="Recycle"/> and <see cref="RecycleAsync"/> are marked for
/// Windows, and <see cref="CanRecycle"/> is the guard that the platform analyzer reads, so a host that asks first compiles
/// without a warning on every system.
/// </para>
/// </remarks>
public static class ShellRecycleBin
{
	/// <summary>Tells whether the volume of a path is one that has a recycle bin, so a recycle there can succeed.</summary>
	/// <param name="path">A path on the volume, which need not exist.</param>
	/// <returns>
	/// <see langword="true"/> for a path on a fixed drive of Windows; <see langword="false"/> for a network share, a removable or
	/// optical drive, a path that is not rooted, and a system that this version cannot recycle on (today every system other than
	/// Windows).
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <remarks>
	/// The answer is a prediction from the type of the drive, so a recycle of a path that it accepts can still end in an
	/// <see cref="IOException"/>, such as for an item larger than the bin, and nothing is deleted then.
	/// </remarks>
	[SupportedOSPlatformGuard("windows")]
	public static bool CanRecycle(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		if (!OperatingSystem.IsWindows())
			return false;

		try
		{
			string full = Path.GetFullPath(path);
			string? root = Path.GetPathRoot(full);

			return !string.IsNullOrEmpty(root) && !root.StartsWith(@"\\", StringComparison.Ordinal) && new DriveInfo(root).DriveType == DriveType.Fixed;
		}
		catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	/// <summary>Moves a file or a folder with its content to the recycle bin.</summary>
	/// <param name="path">The file or folder.</param>
	/// <returns>
	/// The full path of the item inside the recycle bin, as the shell reports it, which a host keeps as the token that its
	/// restore takes.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="PlatformNotSupportedException">The system is not Windows; nothing is touched.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="path"/> names no file and no folder.</exception>
	/// <exception cref="IOException">
	/// The shell cannot recycle the item, the item is still there afterwards, or the shell gives no readable place for it in the
	/// recycle bin. The item stays in its place in the first two cases. In the last it has left its place and the call cannot
	/// tell where it is: it is most likely in the recycle bin, and the message says when the shell reported it as deleted
	/// without a place there.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The checks run in this order: the blank path, the system, then the existence of the item, so the system is refused whatever
	/// the path names.
	/// </para>
	/// <para>The call blocks until the shell is done.</para>
	/// </remarks>
	[SupportedOSPlatform("windows")]
	public static string Recycle(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ThrowIfNotWindows();

		string full = Path.GetFullPath(path);

		if (!File.Exists(full) && !Directory.Exists(full))
			throw new FileNotFoundException($"The item '{full}' does not exist.", full);

		return RunOnShellThread(full);
	}

	/// <summary>Moves a file or a folder with its content to the recycle bin, off the calling thread.</summary>
	/// <param name="path">The file or folder.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the call until the shell starts; an operation that started is not interrupted.
	/// </param>
	/// <returns>
	/// A task that completes with the full path of the item inside the recycle bin, as <see cref="Recycle"/> returns it, when the
	/// item is in the recycle bin.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="PlatformNotSupportedException">The system is not Windows; nothing is touched.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="path"/> names no file and no folder.</exception>
	/// <exception cref="IOException">
	/// The shell cannot recycle the item, or gives no readable place for it in the recycle bin; <see cref="Recycle"/> says what is
	/// left.
	/// </exception>
	/// <remarks>
	/// The blank path and the system are refused by the call itself, before the task starts; the other exceptions end the task.
	/// </remarks>
	[SupportedOSPlatform("windows")]
	public static Task<string> RecycleAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ThrowIfNotWindows();

		return Task.Run(() => Recycle(path), cancellationToken);
	}

	private static void ThrowIfNotWindows()
	{
		if (!OperatingSystem.IsWindows())
			throw new PlatformNotSupportedException("The recycle bin can be used on Windows only in this version.");
	}

	[SupportedOSPlatform("windows")]
	private static string RunOnShellThread(string path)
	{
		string? recycledPath = null;
		Exception? failure = null;

		var thread = new Thread(() =>
		{
			try
			{
				recycledPath = ShellRecycleBinInterop.MoveToRecycleBin(path);
			}
			catch (Exception exception)
			{
				failure = exception;
			}
		})
		{
			IsBackground = true,
			Name = "Recycle bin",
		};

		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		thread.Join();

		if (failure is not null)
			ExceptionDispatchInfo.Throw(failure);

		return recycledPath ?? throw new IOException($"The shell did not report where the item '{path}' went in the recycle bin.");
	}
}
