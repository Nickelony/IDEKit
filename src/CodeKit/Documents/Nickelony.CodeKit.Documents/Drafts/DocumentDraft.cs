using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Drafts;

/// <summary>
/// Holds the unsaved text of a document, written so that a crash loses at most the typing since the last write of its
/// draft.
/// </summary>
/// <param name="DocumentUri">The document the text belongs to; an untitled document keeps its untitled URI.</param>
/// <param name="DisplayName">The name the store showed for the document.</param>
/// <param name="Content">The unsaved text.</param>
/// <param name="FileFormat">
/// The encoding, byte-order mark and line terminator style that a save of the document writes.
/// </param>
/// <param name="BaseStamp">
/// The stamp of the file that the text was typed over, or <see cref="FileStamp.Missing"/> for an untitled document
/// and for a file not yet saved. A restore compares it with the file as it is now.
/// </param>
/// <param name="WrittenAt">When the draft was written.</param>
public sealed record DocumentDraft(
	DocumentUri DocumentUri,
	string DisplayName,
	string Content,
	TextFileFormat FileFormat,
	FileStamp BaseStamp,
	DateTimeOffset WrittenAt
)
{
	/// <summary>
	/// Whether the document has no file, so a restore creates an untitled document that holds <see cref="Content"/>.
	/// </summary>
	public bool IsUntitled => !DocumentUri.IsFile;
}
