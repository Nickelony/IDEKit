using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.SemanticTokens;

/// <summary>Produces the semantic tokens of documents without a request, so an editor can render semantic highlighting.</summary>
/// <remarks>
/// A source announces each change with <see cref="SemanticTokensUpdated"/> and holds the latest tokens
/// of each document for <see cref="GetSemanticTokens"/>. Handlers run serially on the thread that raises the event.
/// </remarks>
public interface ISemanticTokensSource
{
	/// <summary>Raised when the semantic tokens that are current for a document have changed.</summary>
	event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated;

	/// <summary>Returns the most recently produced semantic tokens for a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>A read-only snapshot of the current semantic tokens, or an empty list when the source holds none for the document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The tokens reflect the document version they were produced for, so they may be stale relative to the content the consumer is editing.
	/// </remarks>
	IReadOnlyList<SemanticToken> GetSemanticTokens(DocumentUri documentUri);

	/// <summary>Returns the version of the document that the tokens held for it were computed for.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>The document version, or <c>0</c> when the source holds no tokens for the document or does not number its documents.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The version and <see cref="GetSemanticTokens"/> are two reads, so a consumer that needs a consistent pair takes
	/// both from <see cref="SemanticTokensUpdatedEventArgs"/>.
	/// </remarks>
	int GetSemanticTokensVersion(DocumentUri documentUri);
}
