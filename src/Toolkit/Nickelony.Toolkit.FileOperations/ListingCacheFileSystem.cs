namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// A read-only view of a file system that remembers each folder it listed for a short time, so the name check
/// of an edit box, which runs on every key, reads a folder once instead of once for each key.
/// </summary>
/// <remarks>
/// A listing is as old as its lifetime at most, so a check may miss a change from the last moments;
/// the operation that follows plans against the disk itself.
/// </remarks>
internal sealed class ListingCacheFileSystem : IFileTreeFileSystem
{
	private readonly IFileTreeFileSystem _inner;
	private readonly TimeSpan _lifetime;
	private readonly TimeProvider _timeProvider;
	private readonly object _syncRoot = new();
	private readonly Dictionary<string, (long Until, IReadOnlyList<FileTreeEntry> Entries)> _listings = new(StringComparer.Ordinal);

	internal ListingCacheFileSystem(IFileTreeFileSystem inner, TimeSpan lifetime, TimeProvider timeProvider)
	{
		_inner = inner;
		_lifetime = lifetime;
		_timeProvider = timeProvider;
	}

	public IReadOnlyList<FileTreeEntry> ReadFolder(string folderPath)
	{
		long now = _timeProvider.GetTimestamp();

		lock (_syncRoot)
		{
			if (_listings.TryGetValue(folderPath, out (long Until, IReadOnlyList<FileTreeEntry> Entries) cached) && cached.Until >= now)
				return cached.Entries;
		}

		IReadOnlyList<FileTreeEntry> entries = _inner.ReadFolder(folderPath);
		long until = now + (long)(_lifetime.TotalSeconds * _timeProvider.TimestampFrequency);

		lock (_syncRoot)
			_listings[folderPath] = (until, entries);

		return entries;
	}

	public FileAttributes GetAttributes(string path) => _inner.GetAttributes(path);

	public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

	public string GetPathOnDisk(string folderPath, string name) => _inner.GetPathOnDisk(folderPath, name);

	public string? ReadText(string filePath) => _inner.ReadText(filePath);
}
