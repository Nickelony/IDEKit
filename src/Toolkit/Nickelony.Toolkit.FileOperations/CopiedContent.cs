namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// What a file or a folder held when it was copied, so that a delete of the copy, or of the original after a move, takes
/// only what the other one has as well.
/// </summary>
/// <remarks>
/// The state of a file is read before the file is copied. Read afterwards, the text that another program wrote into the
/// copy meanwhile would count as copied. A file with another length or write time counts as well while it has the content
/// of its counterpart, such as one whose edit was taken back.
/// <para>
/// No link is followed. An item whose place a link took is not the one that was copied, and an item that is its
/// counterpart, because a link leads from the one to the other, is the only one there is.
/// </para>
/// </remarks>
/// <param name="sourcePath">The item that was copied.</param>
internal sealed class CopiedContent(string sourcePath)
{
	// The paths start at the copied item, which has the empty one itself.
	private readonly Dictionary<string, FileState> _files = new(StringComparer.Ordinal);
	private readonly HashSet<string> _folders = new(StringComparer.Ordinal);

	/// <summary>The item that was copied.</summary>
	internal string SourcePath { get; } = sourcePath;

	/// <summary>Reads what an item holds, right before it is copied.</summary>
	internal static CopiedContent Capture(IWritableFileTreeFileSystem fileSystem, string sourcePath)
	{
		CopiedContent content = new(sourcePath);
		content.AddAll(fileSystem, sourcePath, relativePath: string.Empty);

		return content;
	}

	/// <summary>Adds one file or folder, right before it is copied.</summary>
	/// <param name="fileSystem">The file system that holds the item.</param>
	/// <param name="path">The item.</param>
	/// <param name="relativePath">The path of the item from the copied one.</param>
	/// <param name="isFolder">Whether the item is a folder.</param>
	internal void Add(IWritableFileTreeFileSystem fileSystem, string path, string relativePath, bool isFolder)
	{
		if (isFolder)
			_ = _folders.Add(relativePath);
		else
			_files[relativePath] = FileState.Read(fileSystem, path);
	}

	/// <summary>Finds each file and folder of the copy that would be lost with it.</summary>
	/// <param name="fileSystem">The file system that holds both items.</param>
	/// <param name="files">
	/// What the changes that run first leave. A file that one of them brings or writes is not judged, and neither is a changed
	/// one whose original it brings or writes.
	/// </param>
	/// <param name="path">The copy.</param>
	/// <returns>
	/// The path of each one, with the state of a file. A folder that was not copied stands for all that it holds.
	/// </returns>
	internal IEnumerable<(string Path, FileState State)> FindForeign(IWritableFileTreeFileSystem fileSystem, FileForecast files, string path) =>
		FindForeign(fileSystem, files, path, SourcePath, relativePath: string.Empty);

	/// <summary>Deletes an item except what would be lost with it, and looks at each file directly before its delete.</summary>
	/// <param name="fileSystem">The file system that holds both items.</param>
	/// <param name="path">The copy or the original.</param>
	/// <param name="counterpart">The other one of the two.</param>
	/// <returns>
	/// The path of the first file or folder that stays, with the folders above it, or <see langword="null"/> when the item is
	/// gone.
	/// </returns>
	internal string? Delete(IWritableFileTreeFileSystem fileSystem, string path, string counterpart) =>
		Delete(fileSystem, path, counterpart, relativePath: string.Empty);

	/// <summary>Reads what the original holds now, when another copy of it would be what the copy is.</summary>
	/// <param name="fileSystem">The file system that holds both items.</param>
	/// <param name="path">The copy.</param>
	/// <returns>What the original holds, or <see langword="null"/> when another copy would be a different one.</returns>
	internal CopiedContent? CaptureForAnotherCopy(IWritableFileTreeFileSystem fileSystem, string path)
	{
		try
		{
			CopiedContent original = Capture(fileSystem, SourcePath);
			CopiedContent copy = Capture(fileSystem, path);

			return original.HasItemsOf(copy, isSame: file => fileSystem.HasSameContent(Path.Join(SourcePath, file), Path.Join(path, file))) ? original : null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	/// <summary>Whether the item that was read is still as it was.</summary>
	/// <param name="fileSystem">The file system that holds the item.</param>
	internal bool IsUnchanged(IWritableFileTreeFileSystem fileSystem) => HasItemsOf(Capture(fileSystem, SourcePath), isSame: _ => false);

	private bool HasItemsOf(CopiedContent other, Func<string, bool> isSame) =>
		_folders.SetEquals(other._folders)
		&& _files.Count == other._files.Count
		&& _files.All(file => other._files.TryGetValue(file.Key, out FileState state) && (state == file.Value || isSame(file.Key)));

	private void AddAll(IWritableFileTreeFileSystem fileSystem, string path, string relativePath)
	{
		bool isFolder = fileSystem.DirectoryExists(path);
		Add(fileSystem, path, relativePath, isFolder);

		if (!isFolder)
			return;

		foreach (FileTreeEntry entry in fileSystem.ReadDirectory(path))
			AddAll(fileSystem, entry.FilePath, Path.Join(relativePath, entry.Name));
	}

	private IEnumerable<(string Path, FileState State)> FindForeign(
		IWritableFileTreeFileSystem fileSystem,
		FileForecast files,
		string path,
		string counterpart,
		string relativePath
	)
	{
		if (files.Find(path) is not { DiskPath: { } diskPath, SavedText: null })
			yield break;

		ForeseenItem? foreseen = files.Find(counterpart);
		string original = foreseen?.DiskPath ?? counterpart;

		if (IsNoLongerACopy(fileSystem, diskPath, original, relativePath))
		{
			yield return (path, default);
			yield break;
		}

		if (!fileSystem.DirectoryExists(diskPath))
		{
			bool isOriginalOpen = foreseen is { DiskPath: null } or { SavedText: not null };

			if (!(isOriginalOpen && _files.ContainsKey(relativePath)) && IsForeignFile(fileSystem, diskPath, original, relativePath))
				yield return (path, FileState.Read(fileSystem, diskPath));

			yield break;
		}

		if (!_folders.Contains(relativePath) && !fileSystem.DirectoryExists(original))
		{
			yield return (path, default);
			yield break;
		}

		// An entry that no listing shows, such as a link, was not copied either.
		HashSet<string> listed = [.. fileSystem.ReadDirectory(diskPath).Select(entry => entry.FilePath)];
		HashSet<string> unlisted = [.. fileSystem.ReadEntryPaths(diskPath).Where(entry => !listed.Contains(entry))];

		foreach (string entry in files.ListEntries(path, fileSystem.ReadEntryPaths))
		{
			string name = Path.GetFileName(entry);

			if (files.Find(entry)?.DiskPath is { } now && unlisted.Contains(now))
			{
				yield return (entry, default);
				continue;
			}

			foreach ((string, FileState) foreign in FindForeign(fileSystem, files, entry, Path.Join(counterpart, name), Path.Join(relativePath, name)))
				yield return foreign;
		}
	}

	private string? Delete(IWritableFileTreeFileSystem fileSystem, string path, string counterpart, string relativePath)
	{
		if (IsNoLongerACopy(fileSystem, path, counterpart, relativePath))
			return path;

		if (!fileSystem.DirectoryExists(path))
		{
			if (IsForeignFile(fileSystem, path, counterpart, relativePath))
				return path;

			if (fileSystem.FileExists(path))
				fileSystem.Delete(path, onlyIfEmpty: false);

			return null;
		}

		string? left = null;

		foreach (FileTreeEntry entry in fileSystem.ReadDirectory(path))
			left = Delete(fileSystem, entry.FilePath, Path.Join(counterpart, entry.Name), Path.Join(relativePath, entry.Name)) ?? left;

		left ??= fileSystem.ReadEntryPaths(path).FirstOrDefault();

		if (left is null)
			fileSystem.Delete(path, onlyIfEmpty: true);

		return left;
	}

	// Whether a link took the place of the item, or the item and its counterpart are one, so that nothing else has what it holds. The final paths of
	// the items below differ when those of the copied items do, unless a link took the place of a counterpart there.
	private static bool IsNoLongerACopy(IWritableFileTreeFileSystem fileSystem, string path, string counterpart, string relativePath)
	{
		return IsLink(fileSystem, path)
			|| (
				(relativePath.Length == 0 || IsLink(fileSystem, counterpart))
				&& HaveOneFinalPath(path, counterpart)
			);
	}

	private static bool HaveOneFinalPath(string path, string otherPath)
	{
		return LocalPath.TryGetFinalPath(path, out string finalPath)
			&& LocalPath.TryGetFinalPath(otherPath, out string otherFinalPath)
			&& LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(finalPath, otherFinalPath);
	}

	/// <summary>Whether an item is a link, whatever it leads to.</summary>
	internal static bool IsLink(IWritableFileTreeFileSystem fileSystem, string path) =>
		(fileSystem.FileExists(path) || fileSystem.DirectoryExists(path)) && fileSystem.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

	/// <summary>Whether an item is a link that leads to another item, which is no link itself.</summary>
	internal static bool IsLinkTo(IWritableFileTreeFileSystem fileSystem, string path, string targetPath) =>
		IsLink(fileSystem, path) && !IsLink(fileSystem, targetPath) && HaveOneFinalPath(path, targetPath);

	private bool IsForeignFile(IWritableFileTreeFileSystem fileSystem, string path, string counterpart, string relativePath)
	{
		if (!fileSystem.FileExists(path))
			return false;

		FileState state = FileState.Read(fileSystem, path);

		if (_files.TryGetValue(relativePath, out FileState copied) && copied == state)
			return false;

		// The comparison takes a while, so the file has to be the same one after it.
		return !fileSystem.FileExists(counterpart)
			|| !fileSystem.HasSameContent(path, counterpart)
			|| FileState.Read(fileSystem, path) != state;
	}
}
