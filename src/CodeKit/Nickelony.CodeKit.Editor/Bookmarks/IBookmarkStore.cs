namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Provides persistence operations for bookmarked line numbers.</summary>
/// <remarks>
/// Bookmark models keep their bookmarks in memory; implementations decide how the one-based line numbers are persisted,
/// and the interface is editor-neutral, so any host bridge can persist through the same store. Implementations perform synchronous I/O on the calling
/// thread unless they document otherwise, so a host should not call them from a per-change handler.
/// </remarks>
public interface IBookmarkStore
{
	/// <summary>Attempts to save one-based bookmark line numbers for the document <paramref name="documentId"/>.</summary>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentId"/> or <paramref name="bookmarkLineNumbers"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <see langword="false"/> reports a save that did not persist the numbers, for a reason the contract does not name, so a caller must not treat
	/// it as one specific failure.
	/// </remarks>
	bool TrySave(string documentId, IReadOnlyList<int> bookmarkLineNumbers);

	/// <summary>Attempts to load the stored one-based bookmark line numbers for the document <paramref name="documentId"/>.</summary>
	/// <param name="documentId">The identifier of the document the line numbers belong to.</param>
	/// <param name="bookmarkLineNumbers">Receives the stored one-based line numbers; empty when none were stored.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <see langword="true"/> reports a load that produced a result: the stored numbers, or an empty list when nothing was stored.
	/// <see langword="false"/> reports a load that could not be performed, so a caller can tell a storage failure apart from "nothing was saved".
	/// </remarks>
	bool TryLoad(string documentId, out IReadOnlyList<int> bookmarkLineNumbers);

	/// <summary>
	/// Attempts to carry the stored bookmarks of <paramref name="oldDocumentId"/> over to <paramref name="newDocumentId"/> after a rename.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the new identifier now holds exactly what the old identifier held and the old
	/// identifier holds nothing; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Either identifier is <see langword="null"/>.</exception>
	/// <remarks>
	/// Two identifiers that name one document succeed and change nothing. A call that returns <see langword="false"/>
	/// leaves the stored bookmarks of the old identifier as they were, so a caller can retry; the new identifier may then hold a copy.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorGuide.md#bookmarks">editor guide</see> owns how a rename replaces
	/// what the new identifier held.
	/// </remarks>
	bool TryRename(string oldDocumentId, string newDocumentId);
}
