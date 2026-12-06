using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.SemanticTokens;

/// <summary>
/// Produces the semantic tokens of documents without a request, so an editor can render semantic highlighting.
/// </summary>
/// <remarks>
/// A source announces each change with <see cref="SemanticTokensChanged"/> and holds
/// the latest tokens of each document for <see cref="GetSemanticTokens"/>, with the version of the text they describe.
/// The event is raised on a thread of the source's choosing, serially, so a handler marshals to the thread of its view
/// and returns quickly; <see cref="GetSemanticTokens"/> is safe to call from any thread.
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </remarks>
public interface ISemanticTokensSource
{
	/// <summary>Raised when the semantic tokens that are current for a document have changed.</summary>
	event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged;

	/// <summary>
	/// Returns the most recently produced semantic tokens for a document, with the version of the text
	/// they were computed for.
	/// </summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// A read-only snapshot of the current semantic tokens and their version,
	/// or <see cref="SemanticTokensSnapshot.Empty"/> when the source has no computed set for the document.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The tokens reflect the text their <see cref="SemanticTokensSnapshot.Version"/> names,
	/// so they may be stale relative to the content the consumer is editing. The tokens and the version are one read,
	/// so they always belong together.
	/// </remarks>
	SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri);
}
