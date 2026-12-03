namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// Finds, creates and locks the file that makes one instance of an application the owner of its name.
/// </summary>
internal static class InstanceLockFolder
{
	private const string LockFolderName = "Nickelony.Toolkit.SingleInstance";

	private const UnixFileMode OwnerFolderMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
	private const UnixFileMode OwnerFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

	/// <summary>Picks the per-user folder that holds the lock file.</summary>
	/// <param name="runtimeDirectory">
	/// The runtime folder of the user (<c>XDG_RUNTIME_DIR</c>), or <see langword="null"/> where there is none.
	/// </param>
	/// <param name="localApplicationData">
	/// The local application data folder of the user, which is empty when the user has no home folder.
	/// </param>
	/// <returns>
	/// A folder below the runtime folder when there is one; otherwise, below the local application data folder.
	/// </returns>
	/// <exception cref="UnauthorizedAccessException">The user has neither folder.</exception>
	internal static string Resolve(string? runtimeDirectory, string localApplicationData)
	{
		if (!string.IsNullOrEmpty(runtimeDirectory) && Path.IsPathRooted(runtimeDirectory))
			return Path.Combine(runtimeDirectory, LockFolderName);

		if (string.IsNullOrEmpty(localApplicationData))
		{
			throw new UnauthorizedAccessException(
				"The user has no runtime folder and no local application data folder, so there is no per-user folder for the instance lock."
			);
		}

		return Path.Combine(localApplicationData, LockFolderName);
	}

	/// <summary>
	/// Creates the lock folder, readable by its owner alone on Unix, and refuses one that another user owns.
	/// </summary>
	/// <param name="folder">The folder from <see cref="Resolve"/>.</param>
	/// <exception cref="UnauthorizedAccessException">The folder cannot be created, or another user owns it.</exception>
	internal static void Ensure(string folder)
	{
		try
		{
			if (OperatingSystem.IsWindows())
				Directory.CreateDirectory(folder);
			else
				Directory.CreateDirectory(folder, OwnerFolderMode);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new UnauthorizedAccessException($"The folder '{folder}' of the instance lock cannot be created.", exception);
		}

		RestrictToOwner(folder, OwnerFolderMode);
	}

	/// <summary>Tells whether a process holds the lock of a name, without taking it or creating its file.</summary>
	/// <param name="pipeName">The name from <c>UserPipeOperations.PipeName</c> with the prefix of the gate.</param>
	/// <returns><see langword="true"/> while a process of the user owns the name.</returns>
	/// <exception cref="UnauthorizedAccessException">The user has no folder for the lock file.</exception>
	/// <remarks>
	/// The probe holds the file for an instant, so an instance that starts at that instant finds the lock
	/// taken and hands its command line to a pipe that nobody serves yet; the hand-over then ends as unavailable
	/// and the instance asks again.
	/// </remarks>
	internal static bool IsHeld(string pipeName)
	{
		string folder = Resolve(
			OperatingSystem.IsWindows() ? null : Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		);

		string path = Path.Combine(folder, $"{pipeName}.lock");

		try
		{
			using var probe = new FileStream(path, mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None);
			return false;
		}
		catch (FileNotFoundException)
		{
			return false;
		}
		catch (DirectoryNotFoundException)
		{
			return false;
		}
		catch (IOException)
		{
			return true;
		}
	}

	// The operating system holds the lock for the life of the process, whichever way the process ends. The lock sits in a folder that only its
	// owner enters, so another user can neither hold the name nor plant a file of that name.
	internal static FileStream? OpenLock(string pipeName)
	{
		string folder = Resolve(
			OperatingSystem.IsWindows() ? null : Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		);

		Ensure(folder);

		string path = Path.Combine(folder, $"{pipeName}.lock");

		var options = new FileStreamOptions
		{
			Mode = FileMode.OpenOrCreate,
			Access = FileAccess.ReadWrite,
			Share = FileShare.None,
		};

		if (!OperatingSystem.IsWindows())
			options.UnixCreateMode = OwnerFileMode;

		FileStream stream;

		try
		{
			stream = new FileStream(path, options);
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException exception)
		{
			throw new UnauthorizedAccessException($"The lock file '{path}' cannot be opened by the current user.", exception);
		}

		try
		{
			RestrictToOwner(path, OwnerFileMode);
		}
		catch
		{
			stream.Dispose();
			throw;
		}

		return stream;
	}

	// Only the owner of a file or a folder, or a privileged user, can change its mode, so a failure means that someone else owns it.
	private static void RestrictToOwner(string path, UnixFileMode mode)
	{
		if (OperatingSystem.IsWindows())
			return;

		try
		{
			File.SetUnixFileMode(path, mode);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new UnauthorizedAccessException(
				$"'{path}' belongs to another user, so it cannot hold the instance lock of the current user.",
				exception
			);
		}
	}
}
