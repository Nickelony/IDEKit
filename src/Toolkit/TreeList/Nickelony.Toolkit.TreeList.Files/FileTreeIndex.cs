namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// The names of every file and folder below a root folder, kept current by folder reloads, so a filter finds names
/// in folders no row has opened.
/// </summary>
/// <remarks>
/// The index reads the folders on a pool thread when it is created, and a search waits on <see cref="Ready"/>.
/// A reload that arrives while it reads is applied once the first read ends. A folder that is not in the index
/// yet is added by the reload of the folder above it.
/// </remarks>
internal sealed class FileTreeIndex : IDisposable
{
	private readonly string _rootFolderPath;
	private readonly Func<string, List<FileTreeEntry>?> _readDirectory;
	private readonly StringComparer _comparer;
	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly FileNestingPolicy? _nesting;
	private readonly CancellationTokenSource _cancellation;
	private readonly CancellationToken _token;
	private readonly object _gate = new();
	private readonly Dictionary<string, IndexedFolder> _folders;
	private readonly List<string> _changedWhileReading = [];

	private bool _isReady;

	/// <summary>Creates the index and starts reading the root folder.</summary>
	/// <param name="rootFolderPath">The root folder.</param>
	/// <param name="readDirectory">
	/// Reads the visible entries of a folder in the order of the tree, or gives <see langword="null"/> for a folder
	/// that does not exist.
	/// </param>
	/// <param name="pathComparison">How paths compare.</param>
	/// <param name="nesting">
	/// The nesting rules whose parent a match reports, or <see langword="null"/> for none.
	/// </param>
	/// <param name="cancellationToken">A token that stops the first read when the owner is done.</param>
	internal FileTreeIndex(
		string rootFolderPath,
		Func<string, List<FileTreeEntry>?> readDirectory,
		LocalPathComparisonPolicy pathComparison,
		FileNestingPolicy? nesting,
		CancellationToken cancellationToken
	)
	{
		_rootFolderPath = rootFolderPath;
		_readDirectory = readDirectory;
		_pathComparison = pathComparison;
		_comparer = pathComparison.Comparer;
		_nesting = nesting;
		_folders = new Dictionary<string, IndexedFolder>(_comparer);
		_cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		_token = _cancellation.Token;

		Ready = Task.Run(() => Read(_token), _token);
	}

	/// <summary>The task that ends when the first read of the folders is done.</summary>
	internal Task Ready { get; }

	/// <summary>Reads a folder again after it changed, and the folders that appeared in it.</summary>
	/// <param name="folderPath">The folder.</param>
	internal void Refresh(string folderPath)
	{
		lock (_gate)
		{
			if (!_isReady)
			{
				_changedWhileReading.Add(folderPath);
				return;
			}

			// A folder that is new to the index is read with the folder above it.
			if (!_folders.ContainsKey(folderPath) && !_comparer.Equals(folderPath, _rootFolderPath))
				return;
		}

		List<FileTreeEntry>? entries = _readDirectory(folderPath);
		List<string> appeared = [];

		lock (_gate)
		{
			if (entries is null)
			{
				Remove(folderPath);
				return;
			}

			_ = _folders.TryGetValue(folderPath, out IndexedFolder? previous);

			_folders[folderPath] = new IndexedFolder(entries, _nesting);

			HashSet<string> now = new(entries.Where(entry => entry.IsDirectory).Select(entry => entry.FilePath), _comparer);

			foreach (
				string gone in previous?.Entries.Where(entry => entry.IsDirectory && !now.Contains(entry.FilePath)).Select(entry => entry.FilePath)
					?? []
			)
			{
				Remove(gone);
			}

			appeared.AddRange(now.Where(path => !_folders.ContainsKey(path)));
		}

		try
		{
			foreach (string path in appeared)
				Add(path, _token);
		}
		catch (OperationCanceledException)
		{
			// The index was disposed, so nobody reads what it holds.
		}
	}

	/// <summary>Finds the names that match a query.</summary>
	/// <param name="query">The filter text and how a name matches it.</param>
	/// <param name="maxMatches">The most matches to return.</param>
	/// <param name="cancellationToken">A token that can cancel the search.</param>
	/// <returns>
	/// The best matches first, at most <paramref name="maxMatches"/> of them: names that start with the text come
	/// first in the substring mode, and the highest scores come first in the fuzzy mode, with equal scores in the order
	/// of the tree.
	/// </returns>
	internal IReadOnlyList<FileTreeIndexMatch> Find(TreeListFilterQuery query, int maxMatches, CancellationToken cancellationToken)
	{
		TreeListFilterMatcher matcher = new(query);
		List<(int Score, string Path, string FolderPath, IndexedFolder Folder, FileTreeEntry Entry)> found = [];

		lock (_gate)
		{
			Stack<(string Path, IndexedFolder Folder, int Next)> pending = new();

			if (_folders.TryGetValue(_rootFolderPath, out IndexedFolder? root))
				pending.Push((_rootFolderPath, root, 0));

			while (pending.TryPop(out (string Path, IndexedFolder Folder, int Next) current))
			{
				cancellationToken.ThrowIfCancellationRequested();

				if (current.Next >= current.Folder.Entries.Count)
					continue;

				pending.Push((current.Path, current.Folder, current.Next + 1));

				FileTreeEntry entry = current.Folder.Entries[current.Next];
				int score = matcher.Score(entry.Name);

				if (score > 0)
					found.Add((score, entry.FilePath, current.Path, current.Folder, entry));

				if (entry.IsDirectory && _folders.TryGetValue(entry.FilePath, out IndexedFolder? inner))
					pending.Push((entry.FilePath, inner, 0));
			}
		}

		// The sort is stable, so names of one score stay in the order of the tree.
		return
		[
			.. found
				.OrderByDescending(match => match.Score)
				.Take(maxMatches)
				.Select(match => new FileTreeIndexMatch(
					match.Path,
					match.Entry.IsDirectory ? null : GetNestingParentPath(match.FolderPath, match.Folder, match.Entry.Name)
				)),
		];
	}

	/// <summary>Stops the first read.</summary>
	public void Dispose()
	{
		_cancellation.Cancel();
		_cancellation.Dispose();
	}

	private void Read(CancellationToken cancellationToken)
	{
		Add(_rootFolderPath, cancellationToken);

		string[] changed;

		lock (_gate)
		{
			_isReady = true;
			changed = [.. _changedWhileReading];

			_changedWhileReading.Clear();
		}

		foreach (string folderPath in changed)
			Refresh(folderPath);
	}

	// Reads a folder and every folder below it. The folders of the walk are kept in a stack, so a deep tree takes no deep recursion.
	private void Add(string folderPath, CancellationToken cancellationToken)
	{
		Stack<string> pending = new();

		pending.Push(folderPath);

		while (pending.TryPop(out string? current))
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (_readDirectory(current) is not { } entries)
				continue;

			lock (_gate)
				_folders[current] = new IndexedFolder(entries, _nesting);

			foreach (FileTreeEntry entry in entries)
			{
				if (entry.IsDirectory)
					pending.Push(entry.FilePath);
			}
		}
	}

	// Forgets a folder and every folder below it.
	private void Remove(string folderPath)
	{
		foreach (string path in _folders.Keys.Where(path => LocalPath.IsFolderOrDescendant(path, folderPath, _pathComparison)).ToList())
			_ = _folders.Remove(path);
	}

	private static string? GetNestingParentPath(string folderPath, IndexedFolder folder, string fileName)
	{
		if (folder.GetNestingParent(fileName) is not { } parent)
			return null;

		return LocalPath.Normalize(Path.Combine(folderPath, parent));
	}

	private sealed class IndexedFolder(List<FileTreeEntry> entries, FileNestingPolicy? nesting)
	{
		private IReadOnlyDictionary<string, string>? _parents;

		internal List<FileTreeEntry> Entries { get; } = entries;

		// The nesting of a folder is worked out for the first match in it; two threads that ask at once reach the same answer.
		internal string? GetNestingParent(string fileName)
		{
			if (nesting is null)
				return null;

			_parents ??= nesting.GetParents([.. Entries.Where(entry => !entry.IsDirectory).Select(entry => entry.Name)]);

			return _parents.GetValueOrDefault(fileName);
		}
	}
}
