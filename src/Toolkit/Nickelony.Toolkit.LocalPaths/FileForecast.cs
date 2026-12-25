using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>
/// Tells where files and folders will be once a number of changes ran, although none ran yet, so a check judges each
/// change by what the changes before it leave.
/// </summary>
/// <remarks>
/// <para>
/// It holds the changes only and never reads the disk. An item that no change touches is where it is now, and the caller
/// asks the disk whether something is there.
/// </para>
/// <para>
/// A forecast never changes. Each change gives another one, which shares with the first what stays the same.
/// </para>
/// <para>
/// Every path is normalized, as <see cref="LocalPath.Normalize(string)"/> returns it. A name that is no path, such as the
/// URI of a document without a file, counts as an item of its own.
/// </para>
/// </remarks>
public sealed class FileForecast
{
	private const int Root = 0;

	// What was foreseen of a list of changes, which grows with the list and goes with it.
	private static readonly ConditionalWeakTable<object, Dictionary<(bool IsRedo, LocalPathComparisonPolicy PathComparison), Progress>> s_ofLists = [];

	private readonly LocalPathComparisonPolicy _pathComparison;

	// The items that a change touched, the places of those that are gone, and the folders above them. The index of an item is its name for the others.
	private ImmutableList<Node> _nodes;

	// The node of each place of the disk that a change touched. A place whose item is gone stands for that item, so what a change brings there is the
	// item again.
	private ImmutableDictionary<string, int> _places;

	// What a change brought to a place that another change had left free.
	private ImmutableDictionary<string, int> _returned;

	/// <summary>Creates the forecast of no change.</summary>
	/// <param name="pathComparison">The policy that compares the paths.</param>
	public FileForecast(LocalPathComparisonPolicy pathComparison)
	{
		_pathComparison = pathComparison;
		_places = ImmutableDictionary.Create<string, int>(pathComparison.Comparer);
		_returned = _places;
		_nodes = [new Node(_places) { DiskPath = string.Empty }];
	}

	private FileForecast(FileForecast files)
	{
		_pathComparison = files._pathComparison;
		_nodes = files._nodes;
		_places = files._places;
		_returned = files._returned;
	}

	/// <summary>Foresees a number of changes.</summary>
	/// <param name="changes">
	/// The changes in the order in which they will run, such as the entries of an undo that run before the one that is
	/// checked. One that is no <see cref="IForeseeableFileChange"/> tells nothing. A list may only grow between two calls,
	/// because each change of it is asked once.
	/// </param>
	/// <param name="isRedo">Whether a redo runs the changes; otherwise, an undo takes them back.</param>
	/// <param name="pathComparison">The policy that compares the paths.</param>
	/// <returns>What the changes leave.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	public static FileForecast Of(IReadOnlyList<object> changes, bool isRedo, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(changes);

		Dictionary<(bool, LocalPathComparisonPolicy), Progress> known = s_ofLists.GetValue(changes, _ => []);

		lock (known)
		{
			(int count, FileForecast files) = known.GetValueOrDefault((isRedo, pathComparison)) ?? new Progress(0, new FileForecast(pathComparison));

			for (; count < changes.Count; count++)
			{
				if (changes[count] is IForeseeableFileChange change)
					files = change.Foresee(files, isRedo);
			}

			known[(isRedo, pathComparison)] = new Progress(count, files);
			return files;
		}
	}

	/// <summary>Finds what will be at a path.</summary>
	/// <param name="path">The path once the changes ran.</param>
	/// <returns>
	/// The item, or <see langword="null"/> when the changes leave the path free. An item with a
	/// <see cref="ForeseenItem.DiskPath"/> exists only when the disk has it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public ForeseenItem? Find(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		Node node = _nodes[Root];
		string[] names = Split(path);

		for (int index = 0; index < names.Length; index++)
		{
			if (node.Children.TryGetValue(names[index], out int child))
			{
				node = _nodes[child];

				if (node.IsGone)
					return null;

				continue;
			}

			// Nothing touched what is below, so it is with the folder what it is now.
			return node.DiskPath is { } folder ? new ForeseenItem(path) { DiskPath = Join(folder, names.AsSpan(index..)) }
				: node.IsUnknown ? new ForeseenItem(path) { IsUnknown = true }
				: null;
		}

		return new ForeseenItem(path)
		{
			DiskPath = node.DiskPath,
			IsUnknown = node.IsUnknown,
			Text = node.Text,
			SavedText = node.SavedText,
		};
	}

	/// <summary>Finds what will become of an item.</summary>
	/// <param name="path">Where the item is before the changes ran.</param>
	/// <param name="isLost">
	/// Whether the item is gone already, so what is at the path now is another one.
	/// </param>
	/// <returns>
	/// The item at its new place, or <see langword="null"/> when the changes leave it nowhere. An item that is gone, or that a
	/// change takes away, returns with a later change that brings one to its place.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public ForeseenItem? Follow(string path, bool isLost = false)
	{
		ArgumentNullException.ThrowIfNull(path);

		for (string? above = path; above is not null; above = Path.GetDirectoryName(above))
		{
			if (!(isLost ? _returned : _places).TryGetValue(above, out int node))
				continue;

			string below = path[above.Length..];
			ForeseenItem? item = FindPath(node) is { } place ? Find(place + below) : null;

			// Another item of the disk can have come to the place.
			return item?.DiskPath is { } diskPath && !_pathComparison.Comparer.Equals(diskPath, _nodes[node].DiskPath + below) ? null : item;
		}

		return isLost ? null : Find(path);
	}

	/// <summary>Tells whether something will be at a path.</summary>
	/// <param name="path">The path once the changes ran.</param>
	/// <param name="existsNow">Answers whether a file or a folder is at a path now.</param>
	/// <returns>
	/// The answer, or <see langword="null"/> below an item that comes with content nobody knows.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="path"/> or <paramref name="existsNow"/> is <see langword="null"/>.
	/// </exception>
	public bool? WillExist(string path, Func<string, bool> existsNow)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(existsNow);

		return Find(path) switch
		{
			null => false,
			{ DiskPath: { } diskPath } => existsNow(diskPath),
			{ IsUnknown: true } when FindNode(path) is null => null,
			_ => true,
		};
	}

	/// <summary>Lists what will be directly in a folder.</summary>
	/// <param name="folderPath">The path of the folder once the changes ran.</param>
	/// <param name="readEntriesNow">Reads the paths of the entries that a folder has now.</param>
	/// <returns>
	/// The paths of the entries, without those that come with a folder whose content nobody knows.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="folderPath"/> or <paramref name="readEntriesNow"/> is <see langword="null"/>.
	/// </exception>
	public IReadOnlyList<string> ListEntries(string folderPath, Func<string, IReadOnlyList<string>> readEntriesNow)
	{
		ArgumentNullException.ThrowIfNull(folderPath);
		ArgumentNullException.ThrowIfNull(readEntriesNow);

		if (Find(folderPath) is not { } folder)
			return [];

		ImmutableDictionary<string, int> touched = FindNode(folderPath)?.Children ?? _places.Clear();

		IEnumerable<string> kept = folder.DiskPath is { } diskPath
			? readEntriesNow(diskPath).Select(entry => Path.GetFileName(entry)).Where(name => !touched.TryGetValue(name, out int node) || Stays(_nodes[node]))
			: [];

		IEnumerable<string> brought = touched.Values.Select(node => _nodes[node]).Where(node => !node.IsGone && !Stays(node)).Select(node => node.Name);

		return [.. kept.Concat(brought).Select(name => Path.Join(folderPath, name))];

		// One that lies only on the way to a change is there when the disk has it.
		bool Stays(Node node) =>
			!node.IsGone && node.DiskPath is { } now && folder.DiskPath is { } before && _pathComparison.Comparer.Equals(now, Join(before, [node.Name]));
	}

	/// <summary>Foresees a change that makes a new file or an empty folder.</summary>
	/// <param name="path">The path of the item.</param>
	/// <param name="text">The text of the file, or <see langword="null"/> for a folder.</param>
	/// <returns>What the change leaves.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public FileForecast AfterCreate(string path, string? text)
	{
		ArgumentNullException.ThrowIfNull(path);

		FileForecast files = new(this);
		_ = files.Put(path, text, isUnknown: false);

		return files;
	}

	/// <summary>
	/// Foresees a change that brings a file or a folder, such as a copy or the restore of a deleted one.
	/// </summary>
	/// <param name="path">The path of the item.</param>
	/// <param name="storePath">
	/// Where the item is kept until then, such as its path in a trash folder; <see langword="null"/> for a copy or an unknown
	/// place, so nobody knows the content of the item.
	/// </param>
	/// <returns>What the change leaves.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public FileForecast AfterReturn(string path, string? storePath = null)
	{
		ArgumentNullException.ThrowIfNull(path);

		FileForecast files = new(this);
		int item = files.Put(path, text: null, isUnknown: storePath is null, diskPath: storePath);

		if (storePath is not null)
			files._places = files._places.SetItem(storePath, item);

		return files;
	}

	/// <summary>Foresees a change of the text of a file or of its document.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="text">The text that it holds afterwards.</param>
	/// <param name="isSaved">Whether the change writes the file, and not only the document that shows it.</param>
	/// <returns>What the change leaves.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="path"/> or <paramref name="text"/> is <see langword="null"/>.
	/// </exception>
	public FileForecast AfterWrite(string path, string text, bool isSaved)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(text);

		FileForecast files = new(this);
		int node = files.GetOrAddNode(Split(path));
		files.Set(node, files._nodes[node] with { Text = text, SavedText = isSaved ? text : files._nodes[node].SavedText });

		return files;
	}

	/// <summary>Foresees a change that moves a file or a folder.</summary>
	/// <param name="oldPath">Where the item is before the change.</param>
	/// <param name="newPath">Where it is after the change, which can differ in case alone.</param>
	/// <returns>What the change leaves.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldPath"/> or <paramref name="newPath"/> is <see langword="null"/>.
	/// </exception>
	public FileForecast AfterMove(string oldPath, string newPath)
	{
		ArgumentNullException.ThrowIfNull(oldPath);
		ArgumentNullException.ThrowIfNull(newPath);

		FileForecast files = new(this);
		int item = files.GetOrAddNode(Split(oldPath));

		if (files._nodes[item] is { IsGone: false, Folder: var oldFolder, Name: var oldName })
		{
			string[] names = Split(newPath);

			_ = files.Attach(oldFolder, new Node(_places.Clear()) { Name = oldName, IsGone = true });
			files.Attach(files.GetOrAddNode(names.AsSpan(..^1)), names[^1], item);
		}

		return files;
	}

	/// <summary>Foresees a change that deletes a file or a folder.</summary>
	/// <param name="path">The path of the item.</param>
	/// <returns>What the change leaves.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public FileForecast AfterDelete(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		FileForecast files = new(this);
		int node = files.GetOrAddNode(Split(path));
		files.Set(node, files._nodes[node] with { IsGone = true });

		return files;
	}

	private Node? FindNode(string path)
	{
		Node node = _nodes[Root];

		foreach (string name in Split(path))
		{
			if (!node.Children.TryGetValue(name, out int child))
				return null;

			node = _nodes[child];
		}

		return node;
	}

	// Where an item will be, or null when it or a folder above it is gone.
	private string? FindPath(int item)
	{
		Node node = _nodes[item];

		return node.IsGone ? null
			: item == Root ? string.Empty
			: FindPath(node.Folder) is { } folder ? Path.Join(folder, node.Name)
			: null;
	}

	private int GetOrAddNode(ReadOnlySpan<string> names)
	{
		int item = Root;

		foreach (string name in names)
		{
			Node folder = _nodes[item];

			if (folder.Children.TryGetValue(name, out int known))
			{
				item = known;
				continue;
			}

			string? diskPath = folder.DiskPath is { } folderPath ? Join(folderPath, [name]) : null;

			item = Attach(
				item,
				new Node(_places.Clear())
				{
					Name = name,
					DiskPath = diskPath,
					IsUnknown = folder.IsUnknown,

					// Nothing is below an item that a change made or took away.
					IsGone = folder.IsGone || (diskPath is null && !folder.IsUnknown),
				}
			);

			if (diskPath is not null)
				_places = _places.SetItem(diskPath, item);
		}

		return item;
	}

	private int Put(string path, string? text, bool isUnknown, string? diskPath = null)
	{
		int item = GetOrAddNode(Split(path));
		Node node = _nodes[item];

		if (node.DiskPath is null && !_returned.ContainsKey(path))
			_returned = _returned.Add(path, item);

		Set(
			item,
			node with { DiskPath = diskPath, IsUnknown = isUnknown, IsGone = false, Text = text, SavedText = text, Children = node.Children.Clear() }
		);

		return item;
	}

	private int Attach(int folder, Node node)
	{
		_nodes = _nodes.Add(node);
		Attach(folder, node.Name, _nodes.Count - 1);

		return _nodes.Count - 1;
	}

	private void Attach(int folder, string name, int item)
	{
		Set(item, _nodes[item] with { Folder = folder, Name = name });
		Set(folder, _nodes[folder] with { Children = _nodes[folder].Children.SetItem(name, item) });
	}

	private void Set(int item, Node node) => _nodes = _nodes.SetItem(item, node);

	private static string[] Split(string path)
	{
		string root = Path.GetPathRoot(path) ?? string.Empty;

		string[] names = path[root.Length..].Split(
			[Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
			StringSplitOptions.RemoveEmptyEntries
		);

		return root.Length > 0 ? [root, .. names] : names;
	}

	private static string Join(string folder, ReadOnlySpan<string> names)
	{
		foreach (string name in names)
			folder = Path.Join(folder, name);

		return folder;
	}

	/// <summary>How many changes of a list were foreseen, and what they leave.</summary>
	private sealed record Progress(int Count, FileForecast Files);

	/// <summary>An item that a change touched, the place of one that is gone, or a folder above one.</summary>
	/// <param name="Children">The items in it that a change touched, by their names.</param>
	private sealed record Node(ImmutableDictionary<string, int> Children)
	{
		internal int Folder { get; init; }

		internal string Name { get; init; } = string.Empty;

		internal string? DiskPath { get; init; }

		internal bool IsUnknown { get; init; }

		internal bool IsGone { get; init; }

		internal string? Text { get; init; }

		internal string? SavedText { get; init; }
	}
}
