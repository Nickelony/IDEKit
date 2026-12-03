using System.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>
/// Hides the folder that a store marks and writes its ignore file, as <see cref="WorkspaceStateStoreOptions"/> asks.
/// </summary>
/// <remarks>
/// The writer calls <see cref="Apply"/> in the write that creates the state folder, so the marks are in place
/// before the first state file. The operation is idempotent: a folder that is hidden already stays so, and an ignore
/// file that exists is never opened for writing, because the create call refuses a name that is taken. It hides the
/// folder before it writes the ignore file, so a failed mark leaves a new state folder empty and the writer can remove
/// it.
/// </remarks>
internal sealed class StateFolderMarkApplier
{
	private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

	private readonly string _folderPath;
	private readonly bool _hideFolder;
	private readonly Action<string> _hide;
	private readonly string? _ignoreFilePath;
	private readonly byte[]? _ignoreContent;

	private StateFolderMarkApplier(string folderPath, bool hideFolder, Action<string> hide, string? ignoreFilePath, byte[]? ignoreContent)
	{
		_folderPath = folderPath;
		_hideFolder = hideFolder;
		_hide = hide;
		_ignoreFilePath = ignoreFilePath;
		_ignoreContent = ignoreContent;
	}

	/// <summary>
	/// Creates the marker that the options describe, after it checks that the options fit the folders.
	/// </summary>
	/// <param name="normalizedRootFolderPath">The normalized root folder of the workspace.</param>
	/// <param name="normalizedStateFolderPath">The normalized folder that holds the state files.</param>
	/// <param name="pathComparison">
	/// The policy that decides whether the marked folder contains the state folder.
	/// </param>
	/// <param name="options">The options of the store, or <see langword="null"/> for none.</param>
	/// <param name="hide">Hides a folder, or <see langword="null"/> for the hidden attribute of Windows.</param>
	/// <returns>The marker, or <see langword="null"/> when the options hide nothing and write no ignore file.</returns>
	/// <exception cref="ArgumentException">
	/// The container folder name of <paramref name="options"/> names a folder that is neither the state folder
	/// nor one of its ancestors below the root folder.
	/// </exception>
	internal static StateFolderMarkApplier? Create(
		string normalizedRootFolderPath,
		string normalizedStateFolderPath,
		LocalPathComparisonPolicy pathComparison,
		WorkspaceStateStoreOptions? options,
		Action<string>? hide = null
	)
	{
		if (options is null)
			return null;

		string folderPath = normalizedStateFolderPath;

		if (options.ContainerFolderName is { } containerName)
		{
			folderPath = Path.Combine(normalizedRootFolderPath, containerName);

			// The container is one name below the root, so it is below the root by construction, and what is left to check is that it holds the
			// state folder. A folder beside the state folder is refused, because the options would mark a folder the host did not choose for state.
			if (!LocalPath.IsFolderOrDescendant(normalizedStateFolderPath, folderPath, pathComparison))
			{
				throw new ArgumentException(
					$"The container folder '{folderPath}' is neither the state folder '{normalizedStateFolderPath}' nor a folder that contains it.",
					nameof(options)
				);
			}
		}

		if (!options.HideFolder && options.IgnoreFileContent is null)
			return null;

		return new StateFolderMarkApplier(
			folderPath,
			hideFolder: options.HideFolder,
			hide: hide ?? HideByAttribute,
			ignoreFilePath: options.IgnoreFileContent is null ? null : Path.Combine(folderPath, options.IgnoreFileName),
			ignoreContent: options.IgnoreFileContent is null ? null : s_utf8.GetBytes(options.IgnoreFileContent)
		);
	}

	/// <summary>Hides the folder and writes the ignore file when it is missing.</summary>
	/// <returns>The failure, or <see langword="null"/> when the folder is marked.</returns>
	/// <remarks>
	/// The folder must exist. A folder that is a link fails the call, as it fails a write of the state folder,
	/// because the ignore file would reach the folder that the link names.
	/// </remarks>
	internal Exception? Apply()
	{
		try
		{
			if (StateLinkCheck.IsLink(_folderPath))
				return new IOException($"The folder '{_folderPath}' is a symbolic link or a junction, so nothing is written through it.");

			// The folder is hidden first, so a failure of either step leaves a new state folder empty, and the writer removes an empty folder to mark it again with the next write.
			if (_hideFolder)
				_hide(_folderPath);

			WriteIgnoreFile();

			return null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return exception;
		}
	}

	private void WriteIgnoreFile()
	{
		if (_ignoreFilePath is null || _ignoreContent is null)
			return;

		FileStream stream;

		try
		{
			// CreateNew fails for a name that is taken, so an ignore file of the host, of the user or of another writer stays as it is.
			stream = new FileStream(path: _ignoreFilePath, mode: FileMode.CreateNew, access: FileAccess.Write, share: FileShare.None);
		}
		catch (IOException) when (File.Exists(_ignoreFilePath))
		{
			// The file exists, which is the state that the call wants.
			return;
		}

		try
		{
			using (stream)
				stream.Write(_ignoreContent);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A half-written file would keep the folder from being removed and from being marked again, so the file that this call created goes.
			DeleteQuietly(_ignoreFilePath);

			throw;
		}
	}

	private static void DeleteQuietly(string filePath)
	{
		try
		{
			File.Delete(filePath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The file stays, and the failed write already reports the reason that matters.
		}
	}

	private static void HideByAttribute(string folderPath)
	{
		// Only Windows has the attribute; elsewhere a leading dot in the name hides the folder.
		if (!OperatingSystem.IsWindows())
			return;

		FileAttributes attributes = File.GetAttributes(folderPath);

		if ((attributes & FileAttributes.Hidden) == 0)
			File.SetAttributes(folderPath, attributes | FileAttributes.Hidden);
	}
}
