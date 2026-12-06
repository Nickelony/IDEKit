using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Synchronization;

/// <summary>
/// Receives the documents an editor host mirrors to a language service, such as a language server,
/// by URI and full text.
/// </summary>
/// <remarks>
/// <para>
/// A caller balances each open with one close of the same URI, and a rename moves an open document to its new URI
/// without closing it. A target throws only for an invalid argument.
/// </para>
/// <para>
/// The caller calls a target on its own thread, one call at a time for each document and in order, so a target returns
/// quickly and does not block. <c>DocumentSynchronizer</c> calls it on the thread of the dispatcher of its coordinator,
/// which is usually the UI thread of a window.
/// </para>
/// <para>
/// A caller that numbers its document texts passes the number as <c>documentVersion</c> on every call for a document,
/// because an edit for a text that has no number states <see cref="Editing.TextDocumentEdit.UnknownVersion"/>.
/// That value is reserved, so a target rejects it as a version. A target that answers with edits stamps an edit with
/// the number of the text it computed the edit for, as <see cref="Editing.TextDocumentEdit.Version"/> says, so the
/// caller can refuse an edit whose document moved on.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a target that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IDocumentSynchronizationTarget
{
	/// <summary>Opens a document and starts tracking its text.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="documentText">The text of the document.</param>
	/// <param name="documentVersion">
	/// The caller's version of <paramref name="documentText"/>, or <see langword="null"/> when the caller has none.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="documentVersion"/> is <see cref="Editing.TextDocumentEdit.UnknownVersion"/>.
	/// </exception>
	void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null);

	/// <summary>Replaces the tracked text of a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="documentText">The new text of the document.</param>
	/// <param name="documentVersion">
	/// The caller's version of <paramref name="documentText"/>, or <see langword="null"/> when the caller has none.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="documentVersion"/> is <see cref="Editing.TextDocumentEdit.UnknownVersion"/>.
	/// </exception>
	void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null);

	/// <summary>Renames an open document to a new URI after its file moved.</summary>
	/// <param name="oldDocumentUri">The URI the document had.</param>
	/// <param name="newDocumentUri">The URI the document has now.</param>
	/// <param name="documentText">The text of the document.</param>
	/// <param name="documentVersion">
	/// The caller's version of <paramref name="documentText"/>, or <see langword="null"/> when the caller has none.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldDocumentUri"/>, <paramref name="newDocumentUri"/>,
	/// or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="documentVersion"/> is <see cref="Editing.TextDocumentEdit.UnknownVersion"/>.
	/// </exception>
	/// <remarks>
	/// The open moves with the document, so the close that balances it names <paramref name="newDocumentUri"/>.
	/// </remarks>
	void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null);

	/// <summary>Closes a document that an earlier open started tracking.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	void CloseDocument(DocumentUri documentUri);

	/// <summary>Tells the target that the file of a document was written with the text the target holds.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A save of a document the target does not hold changes nothing. A caller that changed the text before it wrote
	/// the file passes that text to <see cref="UpdateDocument"/> first, and the target then applies the save
	/// after that update.
	/// </remarks>
	void MarkDocumentSaved(DocumentUri documentUri);
}
