using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>Finds the names of called functions in a document and publishes them as semantic tokens.</summary>
/// <remarks>
/// <para>
/// With a delay, the source plays a slow language server: it answers for the text it was sent after the delay, whatever was typed meanwhile,
/// and it answers a request for a range after a quarter of the delay, so the lines on show color before the whole document does.
/// </para>
/// <para>
/// A set carries the version of the text it describes, which the caller states with the text, so the editor can tell how far the text moved
/// while the answer was on its way.
/// </para>
/// </remarks>
internal sealed partial class FunctionSemanticTokensSource : ISemanticTokensSource
{
	private readonly object _gate = new();
	private readonly TimeSpan _delay;
	private readonly Dictionary<DocumentUri, Published> _published = new(SampleDocuments.UriComparer);
	private readonly Dictionary<DocumentUri, (string Text, int Version)> _texts = new(SampleDocuments.UriComparer);

	/// <param name="delay">How long the source takes to answer for a text, or zero to answer at once.</param>
	internal FunctionSemanticTokensSource(TimeSpan delay = default) => _delay = delay;

	public event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated;

	public IReadOnlyList<SemanticToken> GetSemanticTokens(DocumentUri documentUri)
	{
		lock (_gate)
			return _published.TryGetValue(documentUri, out Published? published) ? published.Tokens : [];
	}

	public long GetSemanticTokensVersion(DocumentUri documentUri)
	{
		lock (_gate)
			return _published.TryGetValue(documentUri, out Published? published) ? published.Version : 0;
	}

	/// <summary>Takes the text of a version and publishes the tokens of the whole text once the source has answered.</summary>
	/// <param name="documentUri">The document.</param>
	/// <param name="text">The text, which later requests for a range read.</param>
	/// <param name="version">The version of the text, which the publication carries.</param>
	internal void Update(DocumentUri documentUri, string text, int version)
	{
		lock (_gate)
			_texts[documentUri] = (text, version);

		if (_delay <= TimeSpan.Zero)
		{
			Publish(documentUri, tokens: Find(text, new TextRange(0, text.Length)), version, isWholeDocument: true);
			return;
		}

		_ = Task.Delay(_delay).ContinueWith(_ => Publish(documentUri, tokens: Find(text, new TextRange(0, text.Length)), version, isWholeDocument: true));
	}

	/// <summary>Publishes the tokens inside a range of the last text, which a whole-document answer of the same version supersedes.</summary>
	/// <param name="documentUri">The document.</param>
	/// <param name="range">The range, which the lines on show make.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	internal async Task RequestRangeAsync(DocumentUri documentUri, TextRange range, CancellationToken cancellationToken)
	{
		(string Text, int Version) latest;

		lock (_gate)
		{
			if (!_texts.TryGetValue(documentUri, out latest))
				return;
		}

		await Task.Delay(_delay / 4, cancellationToken).ConfigureAwait(false);

		TextRange clipped = TextRange.FromBounds(Math.Min(range.Offset, latest.Text.Length), Math.Min(range.EndOffset, latest.Text.Length));

		Publish(documentUri, tokens: Find(latest.Text, clipped), version: latest.Version, isWholeDocument: false);
	}

	// A range answer never replaces a whole-document answer of the same or a later version, as the language-server provider has it.
	private void Publish(DocumentUri documentUri, IReadOnlyList<SemanticToken> tokens, int version, bool isWholeDocument)
	{
		lock (_gate)
		{
			if (_published.TryGetValue(documentUri, out Published? known) && (version < known.Version || (!isWholeDocument && known.IsWholeDocument && version == known.Version)))
				return;

			_published[documentUri] = new Published(tokens, version, isWholeDocument);
		}

		SemanticTokensUpdated?.Invoke(this, new SemanticTokensUpdatedEventArgs(documentUri, tokens, version));
	}

	private static List<SemanticToken> Find(string text, TextRange range)
	{
		List<SemanticToken> tokens = [];

		foreach (Match match in CallPattern().Matches(text, range.Offset))
		{
			if (match.Index >= range.EndOffset)
				break;

			tokens.Add(new SemanticToken(new TextRange(match.Index, match.Length), SemanticTokenTypes.Function));
		}

		return tokens;
	}

	[GeneratedRegex(@"\b(?!(?:if|while|for|function|return|and|or|not)\b)[A-Za-z_][A-Za-z0-9_.]*(?=\s*\()", RegexOptions.CultureInvariant)]
	private static partial Regex CallPattern();

	private sealed record Published(IReadOnlyList<SemanticToken> Tokens, int Version, bool IsWholeDocument);
}
