using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Testing;

/// <summary>
/// An <see cref="IBookmarkStore"/> test double that records the calls made through it and returns configured results,
/// so the coordinator-level persistence extensions can be pinned without the file system.
/// </summary>
internal sealed class RecordingBookmarkStore : IBookmarkStore
{
	/// <summary>
	/// Returns the save calls in call order, each with the URI and the line numbers the coordinator supplied.
	/// </summary>
	public List<(DocumentUri DocumentUri, IReadOnlyList<int> LineNumbers)> SavedEntries { get; } = [];

	/// <summary>The load calls in call order.</summary>
	public List<DocumentUri> LoadedUris { get; } = [];

	/// <summary>
	/// The rename calls in call order, each with the URI
	/// the document had and the one it has. The double keeps no bookmarks, so a rename is only recorded and clears
	/// nothing under the new URI, as a real store does.
	/// </summary>
	public List<(DocumentUri OldDocumentUri, DocumentUri NewDocumentUri)> RenamedEntries { get; } = [];

	/// <summary>
	/// Indicates whether <see cref="TryRename"/> reports success (defaults to <see langword="true"/>).
	/// </summary>
	public bool TryRenameResult { get; set; } = true;

	/// <summary>Indicates whether <see cref="TrySave"/> reports success (defaults to <see langword="true"/>).</summary>
	public bool TrySaveResult { get; set; } = true;

	/// <summary>
	/// Indicates whether <see cref="TryLoad"/> reports a result (defaults to <see langword="true"/>).
	/// </summary>
	public bool TryLoadResult { get; set; } = true;

	/// <summary>Holds the line numbers <see cref="TryLoad"/> reports (defaults to an empty list).</summary>
	public IReadOnlyList<int> LoadResult { get; set; } = [];

	/// <inheritdoc/>
	public bool TrySave(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers)
	{
		SavedEntries.Add((documentUri, [.. bookmarkLineNumbers]));
		return TrySaveResult;
	}

	/// <inheritdoc/>
	public bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers)
	{
		LoadedUris.Add(documentUri);

		bookmarkLineNumbers = LoadResult;
		return TryLoadResult;
	}

	/// <inheritdoc/>
	public bool TryRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		RenamedEntries.Add((oldDocumentUri, newDocumentUri));
		return TryRenameResult;
	}
}
