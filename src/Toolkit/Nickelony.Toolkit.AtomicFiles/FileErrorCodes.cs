namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>The <see cref="Exception.HResult"/> values that the atomic write and its retry tell apart.</summary>
/// <remarks>
/// A Windows error code reaches the exception as the HRESULT form of the Win32 error. A Unix-like system reports
/// the errno itself.
/// </remarks>
internal static class FileErrorCodes
{
	/// <summary>ERROR_SHARING_VIOLATION.</summary>
	internal const int SharingViolation = unchecked((int)0x80070020);

	/// <summary>ERROR_LOCK_VIOLATION.</summary>
	internal const int LockViolation = unchecked((int)0x80070021);

	/// <summary>ERROR_UNABLE_TO_REMOVE_REPLACED.</summary>
	internal const int UnableToRemoveReplaced = unchecked((int)0x80070497);

	/// <summary>ERROR_UNABLE_TO_MOVE_REPLACEMENT.</summary>
	internal const int UnableToMoveReplacement = unchecked((int)0x80070498);

	/// <summary>ERROR_UNABLE_TO_MOVE_REPLACEMENT_2.</summary>
	internal const int UnableToMoveReplacement2 = unchecked((int)0x80070499);

	/// <summary>ERROR_ALREADY_EXISTS.</summary>
	internal const int AlreadyExists = unchecked((int)0x800700B7);

	/// <summary>ERROR_FILE_EXISTS.</summary>
	internal const int FileExists = unchecked((int)0x80070050);

	/// <summary>
	/// The Unix errno EEXIST, which the runtime reports as the exception's HResult on a Unix-like system.
	/// </summary>
	internal const int UnixAlreadyExists = 17;
}
