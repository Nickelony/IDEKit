using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>Finds the names of called functions in a document and publishes them as semantic tokens.</summary>
internal sealed partial class FunctionSemanticTokensSource : ISemanticTokensSource
{
	private readonly Dictionary<DocumentUri, IReadOnlyList<SemanticToken>> _tokensByDocument = new(SampleDocuments.UriComparer);

	public event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated;

	public IReadOnlyList<SemanticToken> GetSemanticTokens(DocumentUri documentUri) =>
		_tokensByDocument.TryGetValue(documentUri, out IReadOnlyList<SemanticToken>? tokens) ? tokens : [];

	public int GetSemanticTokensVersion(DocumentUri documentUri) => 0;

	/// <summary>Finds the called functions of the text again and raises <see cref="SemanticTokensUpdated"/>.</summary>
	internal void Update(DocumentUri documentUri, string text)
	{
		List<SemanticToken> tokens = [];

		foreach (Match match in CallPattern().Matches(text))
			tokens.Add(new SemanticToken(new TextRange(match.Index, match.Length), SemanticTokenTypes.Function));

		_tokensByDocument[documentUri] = tokens;
		SemanticTokensUpdated?.Invoke(this, new SemanticTokensUpdatedEventArgs(documentUri, tokens, version: 0));
	}

	[GeneratedRegex(@"\b(?!(?:if|while|for|function|return|and|or|not)\b)[A-Za-z_][A-Za-z0-9_.]*(?=\s*\()", RegexOptions.CultureInvariant)]
	private static partial Regex CallPattern();
}
