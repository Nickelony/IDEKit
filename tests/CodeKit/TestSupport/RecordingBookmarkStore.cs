using Nickelony.CodeKit.Editor.Bookmarks;

namespace Nickelony.CodeKit.Testing;

/// <summary>
/// An <see cref="IBookmarkStore"/> test double that records the calls made through it and returns configured results, so the coordinator-level
/// persistence extensions can be pinned without the file system.
/// </summary>
internal sealed class RecordingBookmarkStore : IBookmarkStore
{
	/// <summary>Returns the save calls in call order, each with the path and the line numbers the coordinator supplied.</summary>
	public List<(string FilePath, IReadOnlyList<int> LineNumbers)> SavedEntries { get; } = [];

	/// <summary>The load calls in call order.</summary>
	public List<string> LoadedPaths { get; } = [];

	/// <summary>
	/// The rename calls in call order, each with the identifier the document had and the one it has. The double keeps no bookmarks, so a rename
	/// is only recorded and clears nothing under the new identifier, as a real store does.
	/// </summary>
	public List<(string OldFilePath, string NewFilePath)> RenamedEntries { get; } = [];

	/// <summary>Indicates whether <see cref="TryRename"/> reports success (defaults to <see langword="true"/>).</summary>
	public bool TryRenameResult { get; set; } = true;

	/// <summary>Indicates whether <see cref="TrySave"/> reports success (defaults to <see langword="true"/>).</summary>
	public bool TrySaveResult { get; set; } = true;

	/// <summary>Indicates whether <see cref="TryLoad"/> reports a result (defaults to <see langword="true"/>).</summary>
	public bool TryLoadResult { get; set; } = true;

	/// <summary>Holds the line numbers <see cref="TryLoad"/> reports (defaults to an empty list).</summary>
	public IReadOnlyList<int> LoadResult { get; set; } = [];

	/// <inheritdoc/>
	public bool TrySave(string filePath, IReadOnlyList<int> bookmarkLineNumbers)
	{
		SavedEntries.Add((filePath, [.. bookmarkLineNumbers]));
		return TrySaveResult;
	}

	/// <inheritdoc/>
	public bool TryLoad(string filePath, out IReadOnlyList<int> bookmarkLineNumbers)
	{
		LoadedPaths.Add(filePath);

		bookmarkLineNumbers = LoadResult;
		return TryLoadResult;
	}

	/// <inheritdoc/>
	public bool TryRename(string oldFilePath, string newFilePath)
	{
		RenamedEntries.Add((oldFilePath, newFilePath));
		return TryRenameResult;
	}
}
