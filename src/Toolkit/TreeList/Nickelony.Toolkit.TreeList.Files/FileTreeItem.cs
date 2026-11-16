namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// A file or a folder of a file tree: its full path, its name, for a compact row the folders it folds, and for a file
/// the files nested under it.
/// </summary>
/// <param name="FilePath">The full path, which is also the key of the item in the tree.</param>
/// <param name="Name">The name of the file or folder, without the folder above it.</param>
/// <param name="IsDirectory"><see langword="true"/> for a folder.</param>
/// <remarks>
/// A compact row stands for a chain of folders that each hold exactly one folder, such as <c>src/main/java</c>;
/// its path and name are those of the deepest folder. The record compares its lists by reference, so two items
/// are equal when they came from the same read.
/// </remarks>
public sealed record FileTreeItem(string FilePath, string Name, bool IsDirectory)
{
	/// <summary>
	/// The paths of the folders a compact row folds, outermost first; the last is <see cref="FilePath"/>.
	/// Empty for an ordinary row.
	/// </summary>
	public IReadOnlyList<string> SegmentPaths { get; init; } = [];

	/// <summary>The names of the folders a compact row folds, outermost first. Empty for an ordinary row.</summary>
	public IReadOnlyList<string> SegmentNames { get; init; } = [];

	/// <summary>
	/// The files that nest under a file by the <see cref="FileTreeSourceOptions.Nesting"/> policy, in the order
	/// of the folder; empty for a folder and for a file that nothing nests under. Each is a child row of the file,
	/// and none appears in the listing of the folder.
	/// </summary>
	public IReadOnlyList<FileTreeItem> NestedItems { get; init; } = [];

	/// <summary>Whether the item is a protected item that the user cannot change, such as a read-only root.</summary>
	public bool IsReadOnly { get; init; }

	/// <summary>
	/// Whether the entry filter dims the item, or a folder above it is dimmed, so the row draws muted; the item stays
	/// whole and is no read-only item.
	/// </summary>
	public bool IsDimmed { get; init; }

	/// <summary>Gets the path of the folder that a segment of a compact row names.</summary>
	/// <param name="segmentIndex">The index of the segment, or -1 for the deepest folder.</param>
	/// <returns>
	/// The path of the segment; <see cref="FilePath"/> for an ordinary row or an index outside the segments.
	/// </returns>
	public string GetSegmentPath(int segmentIndex) => segmentIndex >= 0 && segmentIndex < SegmentPaths.Count ? SegmentPaths[segmentIndex] : FilePath;

	/// <summary>
	/// Describes the item for its row: the name or the folded names, an icon key and the full path as the tooltip;
	/// a rename of a compact row starts from the name of its deepest folder.
	/// </summary>
	/// <returns>
	/// The descriptor; its icon key is <c>folder</c> for a folder, and <c>file</c> followed by the extension
	/// for a file, such as <c>file.cs</c>.
	/// </returns>
	public TreeListItemDescriptor Describe()
	{
		return new(SegmentNames.Count > 1 ? string.Join('/', SegmentNames) : Name)
		{
			EditText = Name,
			IconKey = IsDirectory ? "folder" : "file" + System.IO.Path.GetExtension(Name),
			Tooltip = FilePath,
			Segments = SegmentNames.Count > 1 ? SegmentNames : [],
			IsReadOnly = IsReadOnly,
			IsContainer = IsDirectory,
			Decoration = IsDimmed ? TreeListDecoration.Dimmed : null,
		};
	}
}
