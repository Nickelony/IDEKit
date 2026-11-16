namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>A file or a folder whose name holds the text of a search of the index.</summary>
/// <param name="Path">The full path of the item.</param>
/// <param name="NestingParentPath">
/// The full path of the file that a nested file goes under, or <see langword="null"/> for any other item.
/// </param>
internal readonly record struct FileTreeIndexMatch(string Path, string? NestingParentPath);
