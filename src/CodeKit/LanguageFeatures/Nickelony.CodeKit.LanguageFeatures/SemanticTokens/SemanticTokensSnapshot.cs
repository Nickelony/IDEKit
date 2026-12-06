namespace Nickelony.CodeKit.LanguageFeatures.SemanticTokens;

/// <summary>
/// The semantic tokens a source holds for a document, with the version of the text they were computed for.
/// </summary>
/// <remarks>
/// A source reads both from one state, so the tokens and the version always belong together. A consumer that carries
/// a set through the typing since its text compares <see cref="Version"/> with the versions of its own text.
/// </remarks>
public sealed class SemanticTokensSnapshot
{
	/// <param name="tokens">
	/// The semantic tokens of the document. The snapshot keeps this list and does not copy it, because the editor reads
	/// the snapshot on every subscription and refresh, so a source passes a list it no longer changes.
	/// </param>
	/// <param name="version">
	/// The version of the text the tokens were computed for, which is the number the host gave that text,
	/// or <see langword="null"/> when the text has no number.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="tokens"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tokens"/> contains a <see langword="null"/> element.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is negative.</exception>
	public SemanticTokensSnapshot(IReadOnlyList<SemanticToken> tokens, long? version)
	{
		ArgumentNullException.ThrowIfNull(tokens);
		CollectionSnapshots.ValidateElements(tokens, "tokens", nameof(tokens));

		if (version is < 0)
			throw new ArgumentOutOfRangeException(nameof(version), version, "The version must not be negative.");

		Tokens = tokens;
		Version = version;
	}

	/// <summary>The answer for a document that the source has no computed set for: no tokens and no version.</summary>
	public static SemanticTokensSnapshot Empty { get; } = new([], version: null);

	/// <summary>The semantic tokens of the document, which are empty when the source holds none.</summary>
	public IReadOnlyList<SemanticToken> Tokens { get; }

	/// <summary>
	/// The number the host gave the text that the tokens were computed for, or <see langword="null"/> when that text
	/// has no number or the source has no computed set for the document.
	/// </summary>
	/// <remarks>
	/// A computed set keeps the number of its text also when it holds no token, so an empty <see cref="Tokens"/>
	/// does not mean a <see langword="null"/> version.
	/// </remarks>
	public long? Version { get; }
}
