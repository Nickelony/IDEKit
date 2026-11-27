using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Sends a file or a folder to the recycle bin of Windows, with no user interface, and refuses instead of deleting
/// permanently.
/// </summary>
/// <remarks>
/// <para>
/// The shell recycles an item when its volume has a recycle bin that can take it, and otherwise deletes it for good, as for a
/// network share, a removable drive or an item larger than the bin. This type stops the operation before the shell deletes
/// anything, so an item is either in the recycle bin afterwards or untouched and an <see cref="IOException"/> says why.
/// What the user is told is the business of the host, because the operation shows no dialog, confirmation or error.
/// </para>
/// <para>
/// The shell file operation is an apartment-threaded object, so each call runs it on a thread of its own and blocks until it
/// ends. A host that calls from a UI thread uses <see cref="RecycleAsync"/>.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public static class ShellRecycleBin
{
	/// <summary>Tells whether the volume of a path is one that has a recycle bin, so a recycle there can succeed.</summary>
	/// <param name="path">A path on the volume, which need not exist.</param>
	/// <returns>
	/// <see langword="true"/> for a path on a fixed drive; <see langword="false"/> for a network share, a removable or optical
	/// drive, a path that is not rooted, and any other system than Windows.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <remarks>
	/// The answer is a prediction from the type of the drive, so a recycle of a path that it accepts can still end in an
	/// <see cref="IOException"/>, such as for an item larger than the bin, and nothing is deleted then.
	/// </remarks>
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
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="path"/> names no file and no folder.</exception>
	/// <exception cref="IOException">
	/// The shell cannot recycle the item, or the item is still there afterwards; nothing is deleted permanently.
	/// </exception>
	/// <remarks>
	/// The call blocks until the shell is done.
	/// </remarks>
	public static void Recycle(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		string full = Path.GetFullPath(path);

		if (!File.Exists(full) && !Directory.Exists(full))
			throw new FileNotFoundException($"The item '{full}' does not exist.", full);

		RunOnShellThread(full);
	}

	/// <summary>Moves a file or a folder with its content to the recycle bin, off the calling thread.</summary>
	/// <param name="path">The file or folder.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the call until the shell starts; an operation that started is not interrupted.
	/// </param>
	/// <returns>A task that completes when the item is in the recycle bin.</returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="path"/> names no file and no folder.</exception>
	/// <exception cref="IOException">The shell cannot recycle the item; nothing is deleted permanently.</exception>
	public static Task RecycleAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		return Task.Run(() => Recycle(path), cancellationToken);
	}

	private static void RunOnShellThread(string path)
	{
		Exception? failure = null;

		var thread = new Thread(() =>
		{
			try
			{
				ShellRecycleBinInterop.MoveToRecycleBin(path);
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
	}
}
