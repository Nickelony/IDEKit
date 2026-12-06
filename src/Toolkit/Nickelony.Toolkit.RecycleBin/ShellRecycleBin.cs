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
/// anything, so an item is either in the recycle bin afterwards (<see cref="RecycleOutcome.Recycled"/>) or untouched, and
/// the result says why (<see cref="RecycleOutcome.Refused"/>, <see cref="RecycleOutcome.Failed"/>, or
/// <see cref="RecycleOutcome.Canceled"/> for a token that <see cref="RecycleAsync"/> saw canceled before the shell started).
/// The one other ending is a shell that gives no readable place for the item after it left its place
/// (<see cref="RecycleOutcome.LocationUnknown"/>): the call cannot tell where the item is, and
/// <see cref="RecycleResult.Failure"/> says when the shell reported the item as deleted without a place in the recycle bin,
/// which means it may be deleted for good. An expected ending is a result and never an exception; only a blank path, a
/// missing item and a system that is not Windows throw.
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
	/// <see langword="true"/> for a path on a fixed drive of Windows, and for a relative path when the current
	/// directory is on one; <see langword="false"/> for a network share, a removable or optical drive, a
	/// <see langword="null"/> or blank path, and a system that this version cannot recycle on (today every system other
	/// than Windows).
	/// </returns>
	/// <remarks>
	/// The answer is a prediction from the type of the drive, so a recycle of a path that it accepts can still end as
	/// <see cref="RecycleOutcome.Refused"/>, such as for an item larger than the bin, and nothing is deleted then.
	/// </remarks>
	[SupportedOSPlatformGuard("windows")]
	public static bool CanRecycle(string? path)
	{
		if (string.IsNullOrWhiteSpace(path) || !OperatingSystem.IsWindows())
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
	/// The result: <see cref="RecycleOutcome.Recycled"/> with the full path of the item inside the recycle bin, as the shell
	/// reports it, which a host keeps as the token that its restore takes. The item stays in its place for
	/// <see cref="RecycleOutcome.Refused"/> and <see cref="RecycleOutcome.Failed"/>. For <see cref="RecycleOutcome.LocationUnknown"/>
	/// the item has left its place and the call cannot tell where it is: it is most likely in the recycle bin.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="PlatformNotSupportedException">The system is not Windows; nothing is touched.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="path"/> names no file and no folder.</exception>
	/// <remarks>
	/// <para>
	/// The checks run in this order: the blank path, the system, then the existence of the item, so the system is refused whatever
	/// the path names.
	/// </para>
	/// <para>The call blocks until the shell is done.</para>
	/// </remarks>
	[SupportedOSPlatform("windows")]
	public static RecycleResult Recycle(string path)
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
	/// A token that the task checks once, when it starts and before it looks at the item: a token that is canceled by then
	/// completes the task with <see cref="RecycleOutcome.Canceled"/>, and one that is canceled later does not stop the call.
	/// </param>
	/// <returns>
	/// A task that completes with the result that <see cref="Recycle"/> returns, or with <see cref="RecycleOutcome.Canceled"/>
	/// when <paramref name="cancellationToken"/> was already canceled when the task started.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="PlatformNotSupportedException">The system is not Windows; nothing is touched.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="path"/> names no file and no folder.</exception>
	/// <remarks>
	/// The blank path and the system are refused by the call itself, before the task starts; the missing item ends the task.
	/// The task checks the token once, when it starts and before it looks at the item, so a token that is already canceled ends
	/// it with <see cref="RecycleOutcome.Canceled"/> and never with an exception, and the item is not looked at then. A token
	/// that is canceled after that check does not stop the call, which completes with the result of the shell.
	/// </remarks>
	[SupportedOSPlatform("windows")]
	public static Task<RecycleResult> RecycleAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ThrowIfNotWindows();

		// The task starts with no token, so a cancellation before the shell starts is a result and never a canceled task.
		return Task.Run(
			() => cancellationToken.IsCancellationRequested ? new RecycleResult(RecycleOutcome.Canceled) : Recycle(path),
			CancellationToken.None
		);
	}

	private static void ThrowIfNotWindows()
	{
		if (!OperatingSystem.IsWindows())
			throw new PlatformNotSupportedException("The recycle bin can be used on Windows only in this version.");
	}

	[SupportedOSPlatform("windows")]
	private static RecycleResult RunOnShellThread(string path)
	{
		RecycleResult? result = null;
		Exception? failure = null;

		var thread = new Thread(() =>
		{
			try
			{
				result = ShellRecycleBinInterop.MoveToRecycleBin(path);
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

		// A shell that raised an error before it could start the operation left the item where it was, which is a failed send.
		if (failure is not null)
			return new RecycleResult(RecycleOutcome.Failed, Failure: failure);

		return result ?? new RecycleResult(RecycleOutcome.Failed, Failure: new IOException($"The shell did not report how the item '{path}' ended."));
	}
}
