using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Asks the system whether an item could be moved or deleted, without doing it.</summary>
internal static class HeldItemInterop
{
	private const uint DeleteAccess = 0x00010000;
	private const uint AddFileAccess = 0x2;
	private const uint AddSubfolderAccess = 0x4;
	private const uint ShareAll = 0x7;
	private const uint OpenExisting = 3;

	// A folder opens only with the first flag, and a link is opened itself with the second one.
	private const uint BackupSemantics = 0x02000000;
	private const uint OpenReparsePoint = 0x00200000;

	private const int ErrorAccessDenied = 5;
	private const int ErrorSharingViolation = 32;
	private const int ErrorLockViolation = 33;

	private const int WriteAndSearch = 2 | 1;

	// The error numbers EPERM, EACCES and EROFS, which are the same on Linux and macOS.
	private const int OperationNotPermitted = 1;
	private const int PermissionDenied = 13;
	private const int ReadOnlyFileSystem = 30;

	/// <summary>Determines whether Windows refuses to open an item for a delete.</summary>
	/// <param name="path">The path of the file, the folder or the link.</param>
	/// <param name="canPass">Whether another program refuses it, which can end at any moment.</param>
	/// <returns><see langword="false"/> also for an item that is not there and for any error that says nothing about the right.</returns>
	[SupportedOSPlatform("windows")]
	internal static bool IsHeld(string path, out bool canPass)
	{
		using SafeFileHandle handle = Open(path, DeleteAccess, OpenReparsePoint);

		int error = handle.IsInvalid ? Marshal.GetLastWin32Error() : 0;
		canPass = error is ErrorSharingViolation or ErrorLockViolation;

		return canPass || error == ErrorAccessDenied;
	}

	/// <summary>Determines whether this process may add a file or a folder to a folder of Windows.</summary>
	/// <param name="path">The path of the folder.</param>
	/// <returns><see langword="true"/> also for a folder that is not there and for any error that says nothing about the right.</returns>
	[SupportedOSPlatform("windows")]
	internal static bool CanAddTo(string path)
	{
		return !IsDenied(AddFileAccess) || !IsDenied(AddSubfolderAccess);

		bool IsDenied(uint access)
		{
			using SafeFileHandle handle = Open(path, access);
			return handle.IsInvalid && Marshal.GetLastWin32Error() == ErrorAccessDenied;
		}
	}

	/// <summary>Determines whether this process may add and remove the entries of a folder of a Unix-like system.</summary>
	/// <param name="path">The path of the folder.</param>
	/// <returns><see langword="true"/> also when the system gives an answer that says nothing about the right.</returns>
	internal static bool CanChangeFolder(string path)
	{
		try
		{
			return Access(path, WriteAndSearch) == 0 || Marshal.GetLastWin32Error() is not (OperationNotPermitted or PermissionDenied or ReadOnlyFileSystem);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return true;
		}
	}

	[SupportedOSPlatform("windows")]
	private static SafeFileHandle Open(string path, uint access, uint flags = 0) => CreateFile(
		fileName: ReparseTagInterop.ToExtendedLengthPath(Path.GetFullPath(path)),
		desiredAccess: access,
		shareMode: ShareAll,
		securityAttributes: IntPtr.Zero,
		creationDisposition: OpenExisting,
		flagsAndAttributes: BackupSemantics | flags,
		template: IntPtr.Zero
	);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(
		string fileName,
		uint desiredAccess,
		uint shareMode,
		IntPtr securityAttributes,
		uint creationDisposition,
		uint flagsAndAttributes,
		IntPtr template
	);

	[DllImport("libc", EntryPoint = "access", SetLastError = true)]
	private static extern int Access([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int mode);
}
