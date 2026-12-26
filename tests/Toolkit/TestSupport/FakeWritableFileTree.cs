namespace Nickelony.Toolkit.Testing;

/// <summary>
/// A file tree in memory that reads and changes like a disk, with a case rule and failures that a test injects.
/// </summary>
internal sealed class FakeWritableFileTree : IWritableFileTreeFileSystem
{
	private readonly Dictionary<string, Entry> _entries;
	private readonly LocalPathComparisonPolicy _pathComparison;

	private long _clock;
	private int _readCount;

	public FakeWritableFileTree(string root, bool ignoreCase = false)
	{
		_pathComparison = new LocalPathComparisonPolicy(ignoreCase);
		_entries = new Dictionary<string, Entry>(_pathComparison.Comparer);

		Root = LocalPath.Normalize(root);
		_entries[Root] = new Entry(Path.GetFileName(Root), IsDirectory: true, 0);
	}

	public string Root { get; }

	public List<string> Log { get; } = [];

	/// <summary>How many times a folder was listed, which shows whether a call touched the disk.</summary>
	public int ReadCount => Volatile.Read(ref _readCount);

	/// <summary>
	/// Makes an operation fail: it receives the verb and the path, and returns whether to throw
	/// an <see cref="IOException"/>.
	/// </summary>
	public Func<string, string, bool>? FailWhen { get; set; }

	/// <summary>The path of an item that another program holds, so no move and no delete takes it away.</summary>
	public string? HeldItem { get; set; }

	/// <summary>Whether the drive of the tree is away, so nothing is found on it.</summary>
	public bool IsAway { get; set; }

	public string PathOf(string relative) => LocalPath.Normalize(Path.Combine(Root, relative));

	public string AddFolder(string relative)
	{
		string path = PathOf(relative);
		EnsureFolders(path);

		return path;
	}

	public string AddFile(string relative, long length = 0)
	{
		string path = PathOf(relative);
		EnsureFolders(Path.GetDirectoryName(path)!);
		_entries[path] = new Entry(Path.GetFileName(path), IsDirectory: false, length) { WriteTime = NextWriteTime() };

		return path;
	}

	/// <summary>
	/// Changes the write time of a file without changing its length, as an edit that keeps the size does.
	/// </summary>
	public void Touch(string relative)
	{
		string path = PathOf(relative);
		_entries[path] = _entries[path] with { WriteTime = NextWriteTime() };
	}

	public IReadOnlyList<string> Paths()
	{
		return
		[
			.. _entries
				.Keys.Select(path => Path.GetRelativePath(Root, path).Replace('\\', '/'))
				.Where(path => path != ".")
				.Order(StringComparer.Ordinal),
		];
	}

	public IReadOnlyList<FileTreeEntry> ReadDirectory(string path)
	{
		_ = Interlocked.Increment(ref _readCount);

		string folder = LocalPath.Normalize(path);

		if (!_entries.TryGetValue(folder, out Entry? entry) || !entry.IsDirectory)
			throw new DirectoryNotFoundException(path);

		return
		[
			.. _entries
				.Where(pair => pair.Key != folder && _pathComparison.Comparer.Equals(Path.GetDirectoryName(pair.Key), folder))
				.Select(pair => new FileTreeEntry(pair.Key, pair.Value.Name, pair.Value.IsDirectory)),
		];
	}

	public FileAttributes GetAttributes(string path)
	{
		return _entries.TryGetValue(LocalPath.Normalize(path), out Entry? entry)
			? entry.IsDirectory
				? FileAttributes.Directory
				: FileAttributes.Normal
			: throw new FileNotFoundException(path);
	}

	public bool DirectoryExists(string path) => !IsAway && (path == Path.GetPathRoot(path) || Find(path) is { IsDirectory: true });

	public string GetPathOnDisk(string folderPath, string name) => LocalPath.Normalize(Path.Combine(folderPath, name));

	public string? ReadText(string path) => null;

	public bool FileExists(string path) => !IsAway && Find(path) is { IsDirectory: false };

	public long GetFileLength(string path) => _entries[LocalPath.Normalize(path)].Length;

	public DateTime GetLastWriteTimeUtc(string path) => _entries[LocalPath.Normalize(path)].WriteTime;

	public string? FindHeldItem(string path) => HeldItem is { } held && IsSelfOrBelow(held, LocalPath.Normalize(path)) ? held : null;

	public void CreateDirectory(string path)
	{
		Guard("create-folder", path);
		string normalized = LocalPath.Normalize(path);
		RequireParent(normalized);
		RequireFree(normalized);
		_entries[normalized] = new Entry(Path.GetFileName(normalized), IsDirectory: true, 0);
		Log.Add($"create-folder {Relative(normalized)}");
	}

	public void CreateFile(string path)
	{
		Guard("create-file", path);
		string normalized = LocalPath.Normalize(path);
		RequireParent(normalized);
		RequireFree(normalized);
		_entries[normalized] = new Entry(Path.GetFileName(normalized), IsDirectory: false, 0) { WriteTime = NextWriteTime() };
		Log.Add($"create-file {Relative(normalized)}");
	}

	public void Move(string sourcePath, string destinationPath, bool overwrite)
	{
		Guard("move", sourcePath);

		string source = LocalPath.Normalize(sourcePath);
		string destination = LocalPath.Normalize(destinationPath);

		RequireExists(source);
		RequireNotHeld(source);
		RequireParent(destination);

		if (_entries.ContainsKey(destination) && !overwrite && !_pathComparison.Comparer.Equals(source, destination))
			throw new IOException($"{destination} exists");

		if (overwrite)
			RemoveSubtree(destination);

		foreach ((string key, Entry value) in _entries.Where(pair => IsSelfOrBelow(pair.Key, source)).ToList())
		{
			_ = _entries.Remove(key);
			string moved = destination + key[source.Length..];
			_entries[moved] = key.Length == source.Length ? value with { Name = Path.GetFileName(moved) } : value;
		}

		Log.Add($"move {Relative(source)} -> {Relative(destination)}");
	}

	public void Copy(string sourcePath, string destinationPath, bool overwrite)
	{
		Guard("copy", sourcePath);

		string source = LocalPath.Normalize(sourcePath);
		string destination = LocalPath.Normalize(destinationPath);

		RequireExists(source);
		RequireParent(destination);

		if (_entries.ContainsKey(destination) && !overwrite)
			throw new IOException($"{destination} exists");

		if (overwrite)
			RemoveSubtree(destination);

		foreach ((string key, Entry value) in _entries.Where(pair => IsSelfOrBelow(pair.Key, source)).ToList())
		{
			string copied = destination + key[source.Length..];
			_entries[copied] = key.Length == source.Length ? value with { Name = Path.GetFileName(copied) } : value;
		}

		Log.Add($"copy {Relative(source)} -> {Relative(destination)}");
	}

	public void Delete(string path, bool onlyIfEmpty)
	{
		Guard("delete", path);
		string normalized = LocalPath.Normalize(path);
		RequireExists(normalized);
		RequireNotHeld(normalized);
		Entry entry = _entries[normalized];

		if (onlyIfEmpty && (entry.IsDirectory ? ReadDirectory(normalized).Count > 0 : entry.Length > 0))
			throw new IOException($"{normalized} is not empty");

		RemoveSubtree(normalized);
		Log.Add($"delete {Relative(normalized)}");
	}

	private string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

	private void Guard(string verb, string path)
	{
		if (FailWhen?.Invoke(verb, path) == true)
			throw new IOException($"{verb} failed for {path}");
	}

	private bool IsSelfOrBelow(string candidate, string folder) =>
		_pathComparison.Comparer.Equals(candidate, folder) || LocalPath.IsFolderOrDescendant(candidate, folder, _pathComparison);

	private void RemoveSubtree(string path)
	{
		foreach (string key in _entries.Keys.Where(key => IsSelfOrBelow(key, path)).ToList())
			_ = _entries.Remove(key);
	}

	private void EnsureFolders(string path)
	{
		if (_entries.ContainsKey(path))
			return;

		if (Path.GetDirectoryName(path) is { } parent)
			EnsureFolders(parent);

		_entries[path] = new Entry(Path.GetFileName(path), IsDirectory: true, 0);
	}

	private DateTime NextWriteTime() => DateTime.UnixEpoch.AddSeconds(++_clock);

	private void RequireExists(string path)
	{
		if (!_entries.ContainsKey(path))
			throw new FileNotFoundException(path);
	}

	private void RequireNotHeld(string path)
	{
		if (FindHeldItem(path) is { } held)
			throw new IOException($"{held} is in use");
	}

	private void RequireParent(string path)
	{
		if (Path.GetDirectoryName(path) is not { } parent || !DirectoryExists(parent))
			throw new DirectoryNotFoundException(path);
	}

	private Entry? Find(string path) => _entries.GetValueOrDefault(LocalPath.Normalize(path));

	private void RequireFree(string path)
	{
		if (_entries.ContainsKey(path))
			throw new IOException($"{path} exists");
	}

	private sealed record Entry(string Name, bool IsDirectory, long Length)
	{
		public DateTime WriteTime { get; init; }
	}
}
