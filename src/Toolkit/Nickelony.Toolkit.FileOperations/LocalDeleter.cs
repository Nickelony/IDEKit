namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Deletes files and folders on the local disk, and clears the read-only attribute and removes the links of a folder
/// when either refused the delete, as a file manager does.
/// </summary>
/// <remarks>
/// A link, such as a junction or a symbolic link, is removed itself and never followed, so a delete or the clearing
/// of an attribute cannot reach an item outside the folder.
/// </remarks>
internal static class LocalDeleter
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
		catch (UnauthorizedAccessException) when (TryClearReadOnly(path))
		{
			File.Delete(path);
		}
	}

	/// <summary>Deletes a folder with its content, or a link without its target.</summary>
	/// <param name="path">The folder, or the link.</param>
	/// <exception cref="IOException">
	/// An item of the folder is held by another program; the items before it are deleted.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">
	/// An item of the folder stays read-only or is held by another program.
	/// </exception>
	internal static void DeleteFolder(string path)
	{
		if (IsLink(path))
		{
			DeleteEmptyFolder(path);
			return;
		}

		try
		{
			Directory.Delete(path, recursive: true);
		}
		catch (Exception exception) when (exception is (IOException and not DirectoryNotFoundException) or UnauthorizedAccessException)
		{
			PrepareRetry(path);
			Directory.Delete(path, recursive: true);
		}
	}

	private static bool IsLink(string path)
	{
		try
		{
			return FileSystemLinkProbe.IsLink(path, File.GetAttributes(path));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The delete reports a path that does not exist or cannot be read.
			return false;
		}
	}

	/// <summary>Deletes a folder that holds nothing, or a link without its target.</summary>
	/// <param name="path">The folder, or the link.</param>
	/// <exception cref="IOException">The folder holds something, or another program holds it.</exception>
	/// <remarks>
	/// A link is deleted as the item it is, which leaves its target alone. A recursive delete of a folder that holds a
	/// junction is refused on Windows for a process that is not elevated.
	/// </remarks>
	internal static void DeleteEmptyFolder(string path)
	{
		try
		{
			Directory.Delete(path, recursive: false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && TryClearReadOnly(path))
		{
			Directory.Delete(path, recursive: false);
		}
	}

	private static bool TryClearReadOnly(string path)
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

	// Removes the links below a folder and clears the read-only attribute of the other items. The first attempt stops
	// at a link or a read-only item, so the retry finishes what is left, and fails the same way for an item that
	// another program holds.
	private static void PrepareRetry(string folderPath)
	{
		_ = TryClearReadOnly(folderPath);

		try
		{
			foreach (FileSystemInfo entry in new DirectoryInfo(folderPath).EnumerateFileSystemInfos().ToArray())
			{
				if (FileSystemLinkProbe.IsLink(entry.FullName, entry.Attributes))
					RemoveLinkIfPossible(entry.FullName);
				else if (entry is DirectoryInfo)
					PrepareRetry(entry.FullName);
				else
					_ = TryClearReadOnly(entry.FullName);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The retry reports the item that cannot be reached.
		}
	}

	private static void RemoveLinkIfPossible(string path)
	{
		try
		{
			DeleteEmptyFolder(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The retry reports the link that cannot be removed.
		}
	}
}
