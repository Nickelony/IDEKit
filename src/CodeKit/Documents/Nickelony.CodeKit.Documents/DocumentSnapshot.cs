using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents;

/// <summary>Captures the authoritative logical and persisted state of a document.</summary>
/// <param name="DocumentKey">The stable identity of the document instance.</param>
/// <param name="DocumentUri">
/// The URI that identifies the document: the <c>file</c> URI built from its normalized path, or the <c>untitled</c> URI
/// of a document that has no file.
/// </param>
/// <param name="DisplayName">
/// The name to show for the document: the caller-supplied spelling of its path
/// for a document with a file, otherwise the untitled name, such as <c>Untitled-1</c>. It is not a path to open;
/// <see cref="DocumentUri.LocalPath"/> holds that.
/// </param>
/// <param name="Version">The logical document version.</param>
/// <param name="PersistedVersion">
/// The logical version whose content and format the persisted baseline represents.
/// </param>
/// <param name="IsDirty">
/// Whether the document has unsaved changes: its logical content or format differs from the persisted baseline.
/// </param>
/// <param name="Text">The logical document content.</param>
/// <param name="FileFormat">The format associated with the current logical content.</param>
/// <param name="OnDiskStamp">The last observed on-disk stamp of the document's file.</param>
/// <remarks>
/// <see cref="PersistedVersion"/> is the baseline the persisted file represents, not a write counter and not tied
/// to the path; it can trail <see cref="Version"/>. <see cref="IsDirty"/> is the authority for unsaved changes,
/// computed from the current content and format rather than the versions, so an edit that restores the baseline content
/// leaves the document clean while the versions differ.
/// </remarks>
public sealed record DocumentSnapshot(
	DocumentKey DocumentKey,
	DocumentUri DocumentUri,
	string DisplayName,
	long Version,
	long PersistedVersion,
	bool IsDirty,
	ITextSnapshot Text,
	TextFileFormat FileFormat,
	FileStamp OnDiskStamp
)
{
	/// <summary>Whether the store's last observed on-disk stamp represents an existing file.</summary>
	public bool ExistsOnDisk => OnDiskStamp.Exists;

	/// <summary>
	/// The identity a request for this version of the document carries, so the store rejects it once the document
	/// moved on.
	/// </summary>
	public DocumentRequestIdentity Identity => new(DocumentKey, DocumentUri, Version);

	/// <summary>The complete logical document content represented by <see cref="Text"/>.</summary>
	/// <remarks>
	/// The store creates snapshots backed by a <see cref="StringTextSnapshot"/>, which returns its captured
	/// string without copying, while another <see cref="ITextSnapshot"/> implementation may materialize a substring
	/// on every access. Capture the value in a local when it is used more than once.
	/// </remarks>
	public string Content => Text.GetText(0, Text.TextLength);
}
