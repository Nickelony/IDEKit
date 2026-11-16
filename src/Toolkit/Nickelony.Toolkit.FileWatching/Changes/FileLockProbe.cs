namespace Nickelony.Toolkit.FileWatching;

/// <summary>Tells whether another program holds a file so that it does not open for reading.</summary>
/// <remarks>
/// The probe opens the file for reading and allows other readers, writers and deleters, so it fails
/// with a sharing or lock violation only while a program holds the file without read sharing. A file that is missing,
/// a directory and a file that the process may not read are not locked, because waiting does not change their answer.
/// A file that a cloud provider keeps online only is not opened either, because opening it downloads it, and it counts
/// as not locked.
/// </remarks>
internal static class FileLockProbe
{
	/// <summary>Determines whether the file exists and is held without read sharing.</summary>
	/// <param name="filePath">The path of the file to open for reading.</param>
	/// <returns>
	/// <see langword="true"/> when the open failed with a sharing
	/// or lock violation; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsLocked(string filePath) => IsLocked(filePath, File.GetAttributes);

	/// <summary>
	/// Determines whether the file exists and is held without read sharing, reading its attributes
	/// through the given function.
	/// </summary>
	/// <param name="filePath">The path of the file to open for reading.</param>
	/// <param name="getAttributes">
	/// Reads the attributes of a path, so a test supplies those of a file that a cloud provider keeps online only.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the open failed with a sharing
	/// or lock violation; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsLocked(string filePath, Func<string, FileAttributes> getAttributes)
	{
		try
		{
			if (IsUnprobed(getAttributes(filePath)))
				return false;

			using var stream = new FileStream(
				path: filePath,
				mode: FileMode.Open,
				access: FileAccess.Read,
				share: FileShare.ReadWrite | FileShare.Delete,
				bufferSize: 1
			);

			return false;
		}
		catch (IOException exception) when (SharingViolationRetry.IsSharingViolation(exception))
		{
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			// A path that cannot be opened for another reason has no lock to wait out, so the answer is the same on every attempt.
			return false;
		}
	}

	// A folder is no file to open, and a file that is online only is never opened, because opening it downloads it.
	private static bool IsUnprobed(FileAttributes attributes) =>
		(attributes & FileAttributes.Directory) != 0 || OnlineOnlyProbe.IsOnlineOnly(attributes);
}
