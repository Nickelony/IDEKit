using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// Tells what the files of a run will be when a change of it runs, although nothing ran yet, so the check of the run judges
/// each change by what the changes before it leave.
/// </summary>
/// <param name="pathComparison">The policy that compares the paths.</param>
internal sealed class WorkspaceEditForecast(LocalPathComparisonPolicy pathComparison)
{
	// What made, moved or took away a file, in the order it will run. A text change moves no file, so it only notes the text.
	private readonly List<Change> _changes = [];
	private readonly Dictionary<string, FileState> _onDisk = new(pathComparison.Comparer);

	/// <summary>Finds the file or folder that a path will name.</summary>
	/// <returns>What is known of it, or <see langword="null"/> when the path will be free.</returns>
	internal FileState? Find(string path)
	{
		for (int index = _changes.Count - 1; index >= 0; index--)
		{
			switch (_changes[index])
			{
				case PlacedFile placed when IsSame(path, placed.Path):
					return placed.File;

				case MovedFile { Rename: var move } when LocalPath.IsFolderOrDescendant(path, move.NewPath, pathComparison):
					path = LocalPath.Rebase(path, normalizedSourceFolder: move.NewPath, destinationFolder: move.OldPath, pathComparison);
					break;

				case MovedFile { Rename: var move } when LocalPath.IsFolderOrDescendant(path, move.OldPath, pathComparison):
					return null;
			}
		}

		if (_onDisk.TryGetValue(path, out FileState? known))
			return known;

		if (!File.Exists(path) && !Directory.Exists(path))
			return null;

		return _onDisk[path] = new FileState(path);
	}

	internal void Create(string path, string text) => _changes.Add(new PlacedFile(path, new FileState(DiskPath: null) { Text = text }));

	internal void Delete(string path) => _changes.Add(new PlacedFile(path, File: null));

	internal void Move(FileRenameAction move) => _changes.Add(new MovedFile(move));

	internal bool IsSame(string first, string second) => pathComparison.Comparer.Equals(first, second);

	/// <summary>A file as it will be.</summary>
	/// <param name="DiskPath">Where it is now, or <see langword="null"/> for one that the run makes.</param>
	internal sealed record FileState(string? DiskPath)
	{
		/// <summary>The text that it will hold, or <see langword="null"/> while nobody read it.</summary>
		internal string? Text { get; set; }
	}

	private abstract record Change;

	/// <summary>A path that has a new file, or none any more when <paramref name="File"/> is <see langword="null"/>.</summary>
	private sealed record PlacedFile(string Path, FileState? File) : Change;

	private sealed record MovedFile(FileRenameAction Rename) : Change;
}
