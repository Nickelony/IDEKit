namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Deletes files and folders on the local disk, and clears the read-only attribute and retries once when that attribute
/// is what refused the delete, as a file manager does.
/// </summary>
/// <remarks>
/// A link inside a folder is never followed, so clearing the attribute cannot reach an item outside the folder.
/// </remarks>
internal static class LocalDeletion
{
	/// <summary>Deletes a file.</summary>
	/// <param name="path">The file.</param>
	/// <exception cref="UnauthorizedAccessException">
	/// The file stays read-only or is held by another program.
	/// </exception>
	internal static void DeleteFile(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (UnauthorizedAccessException) when (ClearReadOnly(path))
		{
			File.Delete(path);
		}
	}

	/// <summary>Deletes a folder with its content.</summary>
	/// <param name="path">The folder.</param>
	/// <exception cref="IOException">
	/// An item of the folder is held by another program; the items before it are deleted.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">
	/// An item of the folder stays read-only or is held by another program.
	/// </exception>
	internal static void DeleteFolder(string path)
	{
		try
		{
			Directory.Delete(path, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && ClearReadOnlyBelow(path))
		{
			Directory.Delete(path, recursive: true);
		}
	}

	private static bool ClearReadOnly(string path)
	{
		try
		{
			FileAttributes attributes = File.GetAttributes(path);

			if ((attributes & FileAttributes.ReadOnly) == 0)
				return false;

			File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static bool ClearReadOnlyBelow(string folderPath)
	{
		bool cleared = ClearReadOnly(folderPath);

		try
		{
			foreach (FileSystemInfo entry in new DirectoryInfo(folderPath).EnumerateFileSystemInfos())
			{
				if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
					continue;

				if (entry is DirectoryInfo)
					cleared |= ClearReadOnlyBelow(entry.FullName);
				else
					cleared |= ClearReadOnly(entry.FullName);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The retry reports the item that cannot be reached.
		}

		return cleared;
	}
}
