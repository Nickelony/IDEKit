using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.SemanticTokens;

/// <summary>Provides the data for the <see cref="ISemanticTokensSource.SemanticTokensUpdated"/> event.</summary>
/// <remarks>
/// The constructor copies the supplied sequence, so the event payload is owned by this instance: the list remains
/// valid after the callback returns and cannot be mutated through the source collection, and each token's modifier list
/// is a read-only snapshot. The list may be empty.
/// </remarks>
public sealed class SemanticTokensUpdatedEventArgs : EventArgs
{
	/// <param name="documentUri">The URI of the document the tokens belong to.</param>
	/// <param name="semanticTokens">The document's current semantic tokens.</param>
	/// <param name="version">
	/// The version of the text the tokens were computed for, which is the number the host gave that text,
	/// or <see langword="null"/> when the text has no number.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="semanticTokens"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="semanticTokens"/> contains a <see langword="null"/> element.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is negative.</exception>
	public SemanticTokensUpdatedEventArgs(DocumentUri documentUri, IReadOnlyList<SemanticToken> semanticTokens, long? version)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(semanticTokens);

		if (version is < 0)
			throw new ArgumentOutOfRangeException(nameof(version), version, "The version must not be negative.");

		DocumentUri = documentUri;
		SemanticTokens = CollectionSnapshots.Capture(semanticTokens, "semantic tokens", nameof(semanticTokens));
		Version = version;
	}

	/// <summary>The URI of the document the tokens belong to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The document's current semantic tokens, an owned immutable snapshot.</summary>
	public IReadOnlyList<SemanticToken> SemanticTokens { get; }

	/// <summary>
	/// The version of the text the tokens were computed for, which is the number the host gave that text,
	/// or <see langword="null"/> when the text has no number.
	/// </summary>
	public long? Version { get; }
}
