using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Synchronization;

/// <summary>
/// Takes the call by which a host tells a language service that a document is about to be written,
/// and asks it for last edits.
/// </summary>
/// <remarks>
/// A host that saves documents calls <see cref="WillSaveDocumentAsync"/>
/// before it writes a file, applies the edit it returns to the document, writes the file, and then reports
/// the write through <see cref="IDocumentSynchronizationTarget.MarkDocumentSaved"/>. A host that never calls it never
/// sends the server <c>textDocument/willSave</c> or <c>textDocument/willSaveWaitUntil</c>. The save awaits
/// <see cref="WillSaveDocumentAsync"/>, which the host may call from any thread, unlike the synchronous calls of
/// <see cref="IDocumentSynchronizationTarget"/>, which arrive on the thread of the caller.
/// Members added after 1.0 arrive as default interface members, so a target that the host wrote keeps compiling.
/// </remarks>
public interface IWillSaveTarget
{
	/// <summary>
	/// Tells the server that a document is about to be written, and returns the edit the server asks to apply first.
	/// </summary>
	/// <param name="documentUri">The document that is about to be written.</param>
	/// <param name="documentText">
	/// The text the host is about to write, which the server learns before it answers.
	/// </param>
	/// <param name="reason">Why the host saves.</param>
	/// <param name="cancellationToken">A token that can cancel the wait for the server.</param>
	/// <returns>
	/// The edit to apply to the document before it is written, or <see langword="null"/> when the server
	/// asked for none, wants no such call, did not answer within the willSaveWaitUntil timeout, or the provider
	/// has no running server.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the call completes.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The wait is bounded, so a server that stalls cannot hold up a save: the host writes the file
	/// without the server's edit, as an editor does. A server that wants only the notification receives it and the call
	/// returns <see langword="null"/>.
	/// </para>
	/// <para>
	/// The document is synchronized first, so the server answers against the text that is about to be written.
	/// The edit addresses that text.
	/// </para>
	/// </remarks>
	Task<WorkspaceEdit?> WillSaveDocumentAsync(
		DocumentUri documentUri,
		string documentText,
		DocumentSaveReason reason,
		CancellationToken cancellationToken = default
	);
}
