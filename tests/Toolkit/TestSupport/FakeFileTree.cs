using Nickelony.Toolkit.FileEnumeration;

namespace Nickelony.Toolkit.Testing;

/// <summary>
/// A file tree held in memory under a root that need not exist on disk, which a test reads
/// through <see cref="IFileTreeFileSystem"/>.
/// </summary>
/// <remarks>
/// Paths compare ordinally. A folder exists once a file below it was added, and <see cref="AddLink"/> adds an entry
/// that a walk must not follow. The tree counts the folders it was asked to read, so a test can tell that a walk
/// did not enter a folder.
/// </remarks>
internal sealed class FakeFileTree : IFileTreeFileSystem
{
	private readonly object _syncRoot = new();
	private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

	private readonly HashSet<string> _folders = new(StringComparer.Ordinal);
	private readonly HashSet<string> _links = new(StringComparer.Ordinal);

	private readonly Dictionary<string, FileAttributes> _attributes = new(StringComparer.Ordinal);

	private readonly List<string> _readDirectories = [];
	private readonly List<string> _textReads = [];

	/// <param name="root">The absolute path of the root folder.</param>
	public FakeFileTree(string root)
	{
		Root = root;
		_folders.Add(root);
	}

	/// <summary>The absolute path of the root folder.</summary>
	public string Root { get; }

	/// <summary>The folders a read was asked for, in order.</summary>
	public IReadOnlyList<string> ReadDirectories
	{
		get
		{
			lock (_syncRoot)
				return [.. _readDirectories];
		}
	}

	/// <summary>The files whose text a read was asked for, in order.</summary>
	public IReadOnlyList<string> TextReads
	{
		get
		{
			lock (_syncRoot)
				return [.. _textReads];
		}
	}

	/// <summary>Gets the full path of a path below the root.</summary>
	public string PathOf(string relativePath) => Path.GetFullPath(Path.Combine(Root, relativePath));

	/// <summary>Adds a file with its text, and the folders above it.</summary>
	/// <returns>The full path of the file.</returns>
	public string AddFile(string relativePath, string text = "")
	{
		string path = PathOf(relativePath);

		lock (_syncRoot)
		{
			_files[path] = text;
			AddFoldersAbove(path);
		}

		return path;
	}

	/// <summary>
	/// Adds a link below the root, which a folder read leaves out and the attributes mark as a reparse point.
	/// </summary>
	public string AddLink(string relativePath)
	{
		string path = PathOf(relativePath);

		lock (_syncRoot)
		{
			_links.Add(path);
			AddFoldersAbove(path);
		}

		return path;
	}

	/// <summary>
	/// Gives a file or a folder attributes, which the listing and <see cref="GetAttributes"/> report.
	/// </summary>
	public void SetAttributes(string relativePath, FileAttributes attributes)
	{
		lock (_syncRoot)
			_attributes[PathOf(relativePath)] = attributes;
	}

	/// <summary>Removes a file.</summary>
	public void RemoveFile(string relativePath)
	{
		lock (_syncRoot)
			_files.Remove(PathOf(relativePath));
	}

	/// <inheritdoc/>
	public IReadOnlyList<FileTreeEntry> ReadDirectory(string folderPath)
	{
		lock (_syncRoot)
		{
			_readDirectories.Add(folderPath);

			if (!_folders.Contains(folderPath))
				throw new DirectoryNotFoundException(folderPath);

			List<FileTreeEntry> entries = [];

			entries.AddRange(
				_files
					.Keys.Where(path => ParentOf(path) == folderPath)
					.Select(path => new FileTreeEntry(path, Path.GetFileName(path), IsDirectory: false)
					{
						Attributes = _attributes.GetValueOrDefault(path),
					})
			);

			entries.AddRange(
				_folders
					.Where(path => path != folderPath && ParentOf(path) == folderPath)
					.Select(path => new FileTreeEntry(path, Path.GetFileName(path), IsDirectory: true)
					{
						Attributes = _attributes.GetValueOrDefault(path),
					})
			);

			return entries;
		}
	}

	/// <inheritdoc/>
	public FileAttributes GetAttributes(string path)
	{
		lock (_syncRoot)
		{
			if (_links.Contains(path))
				return FileAttributes.ReparsePoint;

			if (_folders.Contains(path))
				return FileAttributes.Directory | _attributes.GetValueOrDefault(path);

			if (!_files.ContainsKey(path))
				throw new FileNotFoundException(path);

			FileAttributes set = _attributes.GetValueOrDefault(path);

			return set == FileAttributes.None ? FileAttributes.Normal : set;
		}
	}

	/// <inheritdoc/>
	public bool DirectoryExists(string path)
	{
		lock (_syncRoot)
			return _folders.Contains(path);
	}

	/// <inheritdoc/>
	public string GetPathOnDisk(string folderPath, string name) => Path.Combine(folderPath, name);

	/// <inheritdoc/>
	public string? ReadText(string filePath)
	{
		lock (_syncRoot)
		{
			_textReads.Add(filePath);
			return _files.GetValueOrDefault(filePath);
		}
	}

	private static string? ParentOf(string path) => Path.GetDirectoryName(path);

	private void AddFoldersAbove(string path)
	{
		string? folder = ParentOf(path);

		while (folder is not null && folder.Length >= Root.Length && _folders.Add(folder))
			folder = ParentOf(folder);
	}
}
