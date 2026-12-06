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
/// the exception to the logger the host gives the constructor, because the interface carries no reason.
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
}
