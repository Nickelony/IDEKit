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

	/// <summary>Returns the version of the text that the tokens held for a document were computed for.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// The version, which is one more than the number that names the text on the host's side, so that <c>0</c> stands for no number;
	/// <c>0</c> when the source holds no tokens for the document or the text had no number.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The version and <see cref="GetSemanticTokens"/> are two reads, so a consumer that needs a consistent pair takes
	/// both from <see cref="SemanticTokensUpdatedEventArgs"/>.
	/// </remarks>
	long GetSemanticTokensVersion(DocumentUri documentUri);
}
