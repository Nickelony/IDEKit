using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Converts the positions of a server edit, which the server counts in its own line terminators, to the host's
/// line numbering.
/// </summary>
/// <param name="serverLineTerminators">The terminators that end a line for the server.</param>
/// <param name="textOf">
/// Returns the text the server holds for a document, or <see langword="null"/> when the provider has none.
/// </param>
/// <remarks>
/// <list type="bullet">
/// <item><description>The host counts lines by LF, CRLF and a lone CR.</description></item>
/// <item>
/// <description>
/// A server that also ends a line at other characters sends a position whose line differs from the host's
/// after the first such character, so the mapper turns the position into an offset of the server's text and reads
/// that offset back as a host position.
/// </description>
/// </item>
/// <item>
/// <description>
/// A server that counts like the host needs no conversion, and neither does an edit of a document whose text
/// the provider does not hold, which keeps its positions because they cannot be converted without the text.
/// </description>
/// </item>
/// <item>
/// <description>
/// A mapper is shared and keeps no state; <see cref="Begin()"/> returns the short-lived
/// <see cref="ServerLineMapCache"/> that converts the ranges of one response and caches the line maps of each document.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class ServerPositionMapper(LineTerminatorMode serverLineTerminators, Func<DocumentUri, string?> textOf)
{
	/// <summary>The mapper of a server that counts lines like the host.</summary>
	internal static ServerPositionMapper None { get; } = new(LineTerminatorMode.Standard, static _ => null);

	/// <summary>Starts a conversion pass over the edits of one response.</summary>
	/// <returns>The cache that converts the ranges of the pass, which is not safe for concurrent use.</returns>
	internal ServerLineMapCache Begin() => new(serverLineTerminators, textOf);

	/// <summary>
	/// Starts a conversion pass over the locations of a response to a request for one document, which can lie
	/// in any document.
	/// </summary>
	/// <param name="requestedDocumentUri">The document the request was for.</param>
	/// <param name="requestedText">
	/// The text the request carried for that document, which is the text the server holds for it.
	/// </param>
	/// <param name="comparer">Tells whether a location names the requested document.</param>
	/// <returns>The cache that converts the ranges of the pass, which is not safe for concurrent use.</returns>
	/// <remarks>
	/// A location in the requested document is converted over the text of the request, and a location
	/// in another document over the text this mapper reads, so the answer to a request never depends on the tracked
	/// copy of the document the request was made for.
	/// </remarks>
	internal ServerLineMapCache Begin(DocumentUri requestedDocumentUri, string requestedText, DocumentUriComparer comparer) =>
		new(serverLineTerminators, uri => comparer.Equals(uri, requestedDocumentUri) ? requestedText : textOf(uri));
}
