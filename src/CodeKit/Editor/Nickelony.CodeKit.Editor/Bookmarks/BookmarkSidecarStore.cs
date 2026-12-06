using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Persists bookmarked line numbers in a sidecar file associated with each document.</summary>
/// <remarks>
/// The sidecar extension is supplied by the host, so naming stays a host decision. The sidecar sits
/// beside the file of the document, so a document that is no <c>file</c> URI has no sidecar and every member reports
/// <see langword="false"/> for it. The numbers are persisted sorted and de-duplicated, and a bookmark model matches
/// them against the document's lines when it restores them, so edits between a save and a restore can move a bookmark
/// to a different line. A save, a load or a rename that fails reports <see langword="false"/> and logs the outcome and
/// the exception to the logger the host gives the constructor, because the interface carries no reason. The sidecar
/// I/O is synchronous, so the asynchronous members run it on the thread pool.
/// </remarks>
public sealed class BookmarkSidecarStore : IBookmarkStore
{
	private readonly string _sidecarExtension;
	private readonly ILogger _logger;

	/// <param name="sidecarExtension">
	/// The extension appended to document paths, for example <c>.bookmarks</c>;
	/// a bad one is rejected here, so an invalid configuration fails at construction instead of on every save
	/// and restore.
	/// </param>
	/// <param name="logger">
	/// The logger that receives a warning with the exception for each failed operation, or <see langword="null"/> to
	/// log nothing.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="sidecarExtension"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="sidecarExtension"/> is empty, whitespace-only, or does not form a usable file-name extension
	/// (for example <c>.</c>, <c>a/b</c>, or <c>x\y</c>).
	/// </exception>
	public BookmarkSidecarStore(string sidecarExtension, ILogger? logger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(sidecarExtension);

		SidecarLineFile.ValidateExtension(sidecarExtension);

		_sidecarExtension = sidecarExtension;
		_logger = logger ?? NullLogger.Instance;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <see cref="SidecarLineFile.Save"/> ignores entries below one while at least one valid entry remains.
	/// A set whose entries are all below one is rejected as a caller bug, so the existing sidecar stays untouched
	/// instead of being deleted.
	/// </remarks>
	public bool TrySave(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(bookmarkLineNumbers);

		return documentUri.LocalPath is { } filePath && SidecarLineFile.Save(filePath, bookmarkLineNumbers, _sidecarExtension, _logger);
	}

	/// <inheritdoc/>
	public bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (documentUri.LocalPath is not { } filePath)
		{
			bookmarkLineNumbers = [];
			return false;
		}

		return SidecarLineFile.TryRestore(filePath, _sidecarExtension, out bookmarkLineNumbers, _logger);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The sidecar moves with the document: on one volume the old sidecar replaces the sidecar of the new
	/// path in one step, so a crash leaves the numbers under one name and never under both. Between volumes the numbers
	/// are written to the new sidecar through an atomic write and then the old sidecar is deleted,
	/// so a delete that fails after the write reports <see langword="false"/> with both sidecars in place.
	/// A document with nothing stored deletes the sidecar of the new path.
	/// </remarks>
	public bool TryRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		return oldDocumentUri.LocalPath is { } oldFilePath
			&& newDocumentUri.LocalPath is { } newFilePath
			&& SidecarLineFile.Rename(oldFilePath, newFilePath, _sidecarExtension, _logger);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The same as <see cref="TrySave"/> with an empty set, so the sidecar of the document is deleted.
	/// </remarks>
	public bool TryRemove(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		return TrySave(documentUri, []);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The sidecar I/O is synchronous, so the call runs <see cref="TrySave"/> on the thread pool. A canceled token cancels
	/// the save before it starts.
	/// </remarks>
	public Task<bool> TrySaveAsync(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(bookmarkLineNumbers);

		return Task.Run(() => TrySave(documentUri, bookmarkLineNumbers), cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The sidecar I/O is synchronous, so the call runs <see cref="TryLoad"/> on the thread pool. A canceled token cancels
	/// the load before it starts.
	/// </remarks>
	public Task<BookmarkLoadResult> LoadAsync(DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		return Task.Run(() => new BookmarkLoadResult(TryLoad(documentUri, out IReadOnlyList<int> bookmarkLineNumbers), bookmarkLineNumbers), cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The sidecar I/O is synchronous, so the call runs <see cref="TryRename"/> on the thread pool. A canceled token cancels
	/// the rename before it starts.
	/// </remarks>
	public Task<bool> TryRenameAsync(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		return Task.Run(() => TryRename(oldDocumentUri, newDocumentUri), cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The sidecar of a document sits beside its file, so a folder that moves carries the sidecars of its documents with it
	/// and the store has nothing to move. The method does no I/O and returns <see langword="true"/> for a <c>file</c> folder;
	/// a folder that is no <c>file</c> URI reports <see langword="false"/>.
	/// </remarks>
	public bool TryRenameFolder(DocumentUri oldFolderUri, DocumentUri newFolderUri)
	{
		ArgumentNullException.ThrowIfNull(oldFolderUri);
		ArgumentNullException.ThrowIfNull(newFolderUri);

		return oldFolderUri.LocalPath is not null && newFolderUri.LocalPath is not null;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The sidecar of a document sits beside its file, so a folder that is deleted takes the sidecars of its documents with
	/// it and the store has nothing to remove. The method does no I/O and returns <see langword="true"/> for a
	/// <c>file</c> folder; a folder that is no <c>file</c> URI reports <see langword="false"/>.
	/// </remarks>
	public bool TryRemoveFolder(DocumentUri folderUri)
	{
		ArgumentNullException.ThrowIfNull(folderUri);

		return folderUri.LocalPath is not null;
	}
}
