using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>
/// Takes the call by which a host asks for the semantic tokens of the part of a document that a reader sees.
/// </summary>
/// <remarks>
/// <para>
/// A server computes the tokens of a large document slowly, so a host that colors
/// only what is visible asks for that range first and lets the refresh of the whole document follow. The tokens arrive
/// through the same <c>SemanticTokensChanged</c> event and the same cache as the tokens of the whole document,
/// stamped with the version of the document they were computed for.
/// </para>
/// <para>
/// A range result never replaces the tokens of a full or delta result for the same or a newer version, so a range
/// request that finishes after the refresh of the document changes nothing.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a target that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface ISemanticTokensRangeTarget
{
	/// <summary>Requests the semantic tokens of one range of a tracked document.</summary>
	/// <param name="documentUri">The document, which the provider tracks.</param>
	/// <param name="range">
	/// The range of the document to request; a part of it outside the document is clamped to the document.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes once the tokens were stored and announced, or the request was skipped:
	/// the document is not tracked, the server has no range request, no server runs, or the full result of the tracked
	/// text is held.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the request completes.
	/// </exception>
	/// <remarks>
	/// A newer range request for the same document cancels the one in flight. The request never cancels the refresh
	/// of the whole document.
	/// </remarks>
	Task RequestSemanticTokensForRangeAsync(DocumentUri documentUri, TextRange range, CancellationToken cancellationToken = default);
}
