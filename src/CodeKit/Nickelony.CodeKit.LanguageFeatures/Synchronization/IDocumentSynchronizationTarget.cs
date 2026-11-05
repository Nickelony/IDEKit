namespace Nickelony.CodeKit.LanguageFeatures.Synchronization;

/// <summary>Receives the documents an editor host mirrors to a language service, such as a language server, by id and full text.</summary>
/// <remarks>
/// <para>
/// A caller balances each open with one close of the same id, and a rename moves an open document to its new id without closing it. A target throws
/// only for an invalid argument.
/// </para>
/// <para>
/// A caller that numbers its document texts passes the number as <c>documentVersion</c> on every call for a document, because an edit for a text
/// that has no number states <see cref="long.MinValue"/>. That value is reserved, so a target rejects it as a version. A target that answers
/// with edits stamps an edit with the number of the text it computed the edit for, as <see cref="Editing.TextDocumentEdit.Version"/> says,
/// so the caller can refuse an edit whose document moved on.
/// </para>
/// </remarks>
public interface IDocumentSynchronizationTarget
{
	/// <summary>Opens a document and starts tracking its text.</summary>
	/// <param name="documentId">The identity of the document; a language-server target takes its local file path.</param>
	/// <param name="documentText">The text of the document.</param>
	/// <param name="documentVersion">
	/// The caller's version of <paramref name="documentText"/>, or <see langword="null"/> when the caller has none.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentId"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="documentVersion"/> is <see cref="long.MinValue"/>.</exception>
	void OpenDocument(string documentId, string documentText, long? documentVersion = null);

	/// <summary>Replaces the tracked text of a document.</summary>
	/// <param name="documentId">The identity of the document.</param>
	/// <param name="documentText">The new text of the document.</param>
	/// <param name="documentVersion">
	/// The caller's version of <paramref name="documentText"/>, or <see langword="null"/> when the caller has none.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentId"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="documentVersion"/> is <see cref="long.MinValue"/>.</exception>
	void UpdateDocument(string documentId, string documentText, long? documentVersion = null);

	/// <summary>Renames an open document to a new id after its file moved.</summary>
	/// <param name="oldDocumentId">The identity the document had.</param>
	/// <param name="newDocumentId">The identity the document has now.</param>
	/// <param name="documentText">The text of the document.</param>
	/// <param name="documentVersion">
	/// The caller's version of <paramref name="documentText"/>, or <see langword="null"/> when the caller has none.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldDocumentId"/>, <paramref name="newDocumentId"/>, or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="documentVersion"/> is <see cref="long.MinValue"/>.</exception>
	/// <remarks>
	/// The open moves with the document, so the close that balances it names <paramref name="newDocumentId"/>.
	/// </remarks>
	void RenameDocument(string oldDocumentId, string newDocumentId, string documentText, long? documentVersion = null);

	/// <summary>Closes a document that an earlier open started tracking.</summary>
	/// <param name="documentId">The identity of the document.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentId"/> is <see langword="null"/>.</exception>
	void CloseDocument(string documentId);

	/// <summary>Tells the target that the file of a document was written with the text the target holds.</summary>
	/// <param name="documentId">The identity of the document.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A save of a document the target does not hold changes nothing. A caller that changed the text before it wrote the file passes that text
	/// to <see cref="UpdateDocument"/> first, and the target then applies the save after that update.
	/// </remarks>
	void SaveDocument(string documentId);
}
