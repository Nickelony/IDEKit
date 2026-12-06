using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;

/// <summary>Marks every occurrence of the word at the caret, which a host with no language server uses.</summary>
/// <remarks>
/// <para>
/// The provider compares whole words, so <c>count</c> does not mark the <c>count</c> in <c>counter</c>.
/// A word that the text holds once marks nothing, because a mark on the only occurrence says
/// nothing the caret does not. Every occurrence is of kind <see cref="DocumentHighlightKind.Text"/>, since the text
/// of a word tells a read from a write to nobody.
/// </para>
/// <para>
/// The provider keeps no state, so one instance serves every editor. A pattern that runs past its match timeout
/// ends the scan, and the answer holds the occurrences found by then.
/// </para>
/// <para>
/// The request is validated on the calling thread, and the scan of the text runs on the thread pool, because a large
/// document would hold the UI thread for the length of the scan after every pause of the caret. The scan observes the
/// token, so a canceled request ends with an <see cref="OperationCanceledException"/>.
/// </para>
/// </remarks>
public sealed class WordDocumentHighlightProvider : IDocumentHighlightProvider
{
	private readonly Regex? _wordPattern;
	private readonly StringComparison _comparison;

	/// <param name="options">
	/// The options of the provider, or <see langword="null"/> for <see cref="WordDocumentHighlightOptions.Default"/>.
	/// </param>
	public WordDocumentHighlightProvider(WordDocumentHighlightOptions? options = null)
	{
		options ??= WordDocumentHighlightOptions.Default;

		_wordPattern = options.WordPattern;
		_comparison = options.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
		DocumentHighlightRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The scan observes the token itself, so a canceled request ends with the OperationCanceledException that the scan throws.
		return Task.Run<IReadOnlyList<DocumentHighlight>>(() => FindHighlights(request, cancellationToken), CancellationToken.None);
	}

	private List<DocumentHighlight> FindHighlights(DocumentHighlightRequest request, CancellationToken cancellationToken)
	{
		string text = request.DocumentText;

		if (WordScanner.FindWordAt(text, request.CaretOffset, _wordPattern) is not { } atCaret)
			return [];

		ReadOnlySpan<char> word = text.AsSpan(atCaret.Offset, atCaret.Length);
		List<DocumentHighlight> highlights = [];

		foreach (TextRange candidate in WordScanner.FindWords(text, _wordPattern, cancellationToken))
		{
			if (candidate.Length == word.Length && word.Equals(text.AsSpan(candidate.Offset, candidate.Length), _comparison))
				highlights.Add(new DocumentHighlight(candidate, DocumentHighlightKind.Text));
		}

		return highlights.Count > 1 ? highlights : [];
	}
}
