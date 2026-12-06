using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Provides persistence operations for bookmarked line numbers.</summary>
/// <remarks>
/// Bookmark models keep their bookmarks in memory; implementations decide how the one-based line
/// numbers are persisted, and the interface is editor-neutral, so any host bridge can persist through the same store.
/// Implementations perform synchronous I/O on the calling thread unless they document otherwise, so a host
/// should not call them from a per-change handler; the asynchronous members move the I/O off the calling thread.
/// A store that persists beside or by the path of a file reports <see langword="false"/> for a document
/// that has no file, such as an untitled one.
/// Members added after 1.0 arrive as default interface members, so a store that the host wrote keeps compiling.
/// </remarks>
public interface IBookmarkStore
{
	/// <summary>
	/// Attempts to save one-based bookmark line numbers for the document <paramref name="documentUri"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="bookmarkLineNumbers"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <see langword="false"/> reports a save that did not persist the numbers, for a reason the contract
	/// does not name, so a caller must not treat it as one specific failure.
	/// </remarks>
	bool TrySave(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers);

	/// <summary>
	/// Attempts to load the stored one-based bookmark line numbers for the document <paramref name="documentUri"/>.
	/// </summary>
	/// <param name="documentUri">The URI of the document the line numbers belong to.</param>
	/// <param name="bookmarkLineNumbers">
	/// Receives the stored one-based line numbers; empty when none were stored.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <see langword="true"/> reports a load that produced a result: the stored numbers, or an empty
	/// list when nothing was stored. <see langword="false"/> reports a load that could not be performed, so a caller
	/// can tell a storage failure apart from "nothing was saved".
	/// </remarks>
	bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers);

	/// <summary>
	/// Attempts to carry the stored bookmarks of <paramref name="oldDocumentUri"/>
	/// over to <paramref name="newDocumentUri"/> after a rename.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the new document now holds exactly what the old document held and the old
	/// document holds nothing; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Either URI is <see langword="null"/>.</exception>
	/// <remarks>
	/// Two URIs
	/// that name one document succeed and change nothing. A call that returns <see langword="false"/> leaves the stored
	/// bookmarks of the old document as they were, so a caller can retry; the new document may then hold a copy. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorNavigationGuide.md#bookmarks">editor navigation guide</see>
	/// owns how a rename replaces what the new document held.
	/// </remarks>
	bool TryRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri);

	/// <summary>
	/// Attempts to remove the stored bookmarks of the document <paramref name="documentUri"/>, as a host does when the
	/// document is deleted.
	/// </summary>
	/// <param name="documentUri">The URI of the document whose bookmarks go.</param>
	/// <returns>
	/// <see langword="true"/> when the document holds nothing now, which includes a document that held nothing;
	/// otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default implementation saves an empty set with <see cref="TrySave"/>, which every bundled store reads as a
	/// removal, so a store needs no change.
	/// </remarks>
	public bool TryRemove(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		return TrySave(documentUri, []);
	}

	/// <summary>
	/// Attempts to carry the stored bookmarks of every document below <paramref name="oldFolderUri"/> over to the same
	/// relative paths below <paramref name="newFolderUri"/>, after a rename or a move of the folder.
	/// </summary>
	/// <param name="oldFolderUri">The URI the folder had.</param>
	/// <param name="newFolderUri">The URI the folder has now.</param>
	/// <returns>
	/// <see langword="true"/> when no stored bookmark of a document below the old folder remains under it and each now sits
	/// under the new folder; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Either URI is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default implementation returns <see langword="false"/>, because the interface cannot list the documents that a
	/// store holds: a host that gets <see langword="false"/> from a store that has no folder form calls
	/// <see cref="TryRename"/> for each document it knows. A store that knows its keys overrides the method and moves them in
	/// one update, as <see cref="BookmarkWorkspaceStore"/> does.
	/// </remarks>
	public bool TryRenameFolder(DocumentUri oldFolderUri, DocumentUri newFolderUri)
	{
		ArgumentNullException.ThrowIfNull(oldFolderUri);
		ArgumentNullException.ThrowIfNull(newFolderUri);

		return false;
	}

	/// <summary>
	/// Attempts to remove the stored bookmarks of every document below <paramref name="folderUri"/>, as a host does when
	/// the folder is deleted.
	/// </summary>
	/// <param name="folderUri">The URI of the folder whose documents lose their bookmarks.</param>
	/// <returns>
	/// <see langword="true"/> when no document below the folder holds a stored bookmark now, which includes a folder
	/// none of whose documents held any; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="folderUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default implementation returns <see langword="false"/>, for the reason that <see cref="TryRenameFolder"/> gives: a
	/// host that gets <see langword="false"/> from a store that has no folder form calls <see cref="TryRemove"/> for each
	/// document it knows.
	/// </remarks>
	public bool TryRemoveFolder(DocumentUri folderUri)
	{
		ArgumentNullException.ThrowIfNull(folderUri);

		return false;
	}

	/// <summary>
	/// Saves the numbers like <see cref="TrySave"/>, on a pool thread so the calling thread does not wait for the I/O.
	/// </summary>
	/// <param name="documentUri">The URI of the document the line numbers belong to.</param>
	/// <param name="bookmarkLineNumbers">The one-based line numbers to save.</param>
	/// <param name="cancellationToken">A token that can cancel the save before it starts.</param>
	/// <returns>A task whose result is what <see cref="TrySave"/> returns.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="bookmarkLineNumbers"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The default implementation runs <see cref="TrySave"/> on the thread pool, so a store with synchronous
	/// I/O needs no change. A store with asynchronous I/O of its own overrides it. The caller should not change
	/// <paramref name="bookmarkLineNumbers"/> until the task completes.
	/// </remarks>
	public Task<bool> TrySaveAsync(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(bookmarkLineNumbers);

		return Task.Run(() => TrySave(documentUri, bookmarkLineNumbers), cancellationToken);
	}

	/// <summary>
	/// Loads the numbers like <see cref="TryLoad"/>, on a pool thread so the calling thread does not wait for the I/O.
	/// </summary>
	/// <param name="documentUri">The URI of the document the line numbers belong to.</param>
	/// <param name="cancellationToken">A token that can cancel the load before it starts.</param>
	/// <returns>A task whose result carries what <see cref="TryLoad"/> returns and outputs.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default implementation runs <see cref="TryLoad"/> on the thread pool; a store with asynchronous I/O
	/// of its own overrides it.
	/// </remarks>
	public Task<BookmarkLoadResult> LoadAsync(DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		return Task.Run(
			() => new BookmarkLoadResult(TryLoad(documentUri, out IReadOnlyList<int> bookmarkLineNumbers), bookmarkLineNumbers),
			cancellationToken
		);
	}

	/// <summary>
	/// Carries the bookmarks over like <see cref="TryRename"/>, on a pool thread so the calling thread does not wait
	/// for the I/O.
	/// </summary>
	/// <param name="oldDocumentUri">The URI the bookmarks are stored under.</param>
	/// <param name="newDocumentUri">The URI the bookmarks move to.</param>
	/// <param name="cancellationToken">A token that can cancel the rename before it starts.</param>
	/// <returns>A task whose result is what <see cref="TryRename"/> returns.</returns>
	/// <exception cref="ArgumentNullException">Either URI is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default implementation runs <see cref="TryRename"/> on the thread pool; a store with asynchronous I/O
	/// of its own overrides it.
	/// </remarks>
	public Task<bool> TryRenameAsync(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		return Task.Run(() => TryRename(oldDocumentUri, newDocumentUri), cancellationToken);
	}
}
