using System.IO;
using Nickelony.Toolkit.FileEnumeration;

namespace Nickelony.Samples;

/// <summary>
/// What the explorer and the file list of the quick open show of the sample folder: the files of the sample,
/// and the rest hidden or dimmed.
/// </summary>
/// <remarks>
/// The files of the sample are the source, project, script, text and data files that its editors open, and every folder
/// that is not hidden. A hidden entry, whose name starts with a dot or whose attributes say hidden or system,
/// and a file of another kind are hidden, or dimmed while <see cref="ShowsAllFiles"/> is set. The explorer and the file
/// list take the one <see cref="Filter"/>, so both show the same entries, and a change of the switch reloads the open
/// explorer in place.
/// </remarks>
internal sealed class SampleFileVisibility
{
	private static readonly HashSet<string> s_ownedExtensions = new(StringComparer.OrdinalIgnoreCase)
	{
		".cs",
		".vb",
		".csproj",
		".lua",
		".md",
		".json",
		".txt",
	};

	private bool _showsAllFiles;

	internal SampleFileVisibility() => Filter = new FileTreeEntryFilter((entry, _) => Judge(entry));

	/// <summary>The filter that the explorer and the file list of the quick open share.</summary>
	internal FileTreeEntryFilter Filter { get; }

	/// <summary>Whether the entries that the sample does not own show dimmed instead of staying out.</summary>
	internal bool ShowsAllFiles
	{
		get => Volatile.Read(ref _showsAllFiles);
		set
		{
			if (value == ShowsAllFiles)
				return;

			Volatile.Write(ref _showsAllFiles, value);
			Filter.Invalidate();
		}
	}

	private FileTreeEntryVisibility Judge(FileTreeEntry entry)
	{
		bool isHidden = entry.Name.StartsWith('.') || (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

		if (!isHidden && (entry.IsDirectory || s_ownedExtensions.Contains(Path.GetExtension(entry.Name))))
			return FileTreeEntryVisibility.Shown;

		return ShowsAllFiles ? FileTreeEntryVisibility.Dimmed : FileTreeEntryVisibility.Hidden;
	}
}
