using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Words;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>
/// Offers the words of the document and of the other open documents as completion items, which a host with no language
/// server uses.
/// </summary>
/// <remarks>
/// <para>
/// A word is offered once, nearest to the caret first, and the word
/// that is being typed is not offered unless the text holds it elsewhere. The words of other documents follow
/// the words of the requested one. Each item is of kind <see cref="CompletionItemKind.Text"/>, and the item of a word
/// that the document holds says so in its detail.
/// </para>
/// <para>
/// The provider keeps no state, so one instance serves every editor. A host that also knows the keywords
/// of its language lists them in a provider of its own and merges the two lists.
/// </para>
/// </remarks>
public sealed class WordCompletionProvider : ICompletionProvider
{
	private const string DocumentDetail = "in this document";
	private const string OtherDocumentDetail = "in an open document";

	private readonly WordCompletionOptions _options;

	/// <param name="options">
	/// The options of the provider, or <see langword="null"/> for <see cref="WordCompletionOptions.Default"/>.
	/// </param>
	public WordCompletionProvider(WordCompletionOptions? options = null) => _options = options ?? WordCompletionOptions.Default;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(CompletionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The host's list of other documents is read on the calling thread, which owns what it reads, and copied there, because the host may
		// return a live list that changes after the call. The scan of every text runs on the thread pool, because a large document would hold
		// the UI thread for the length of the scan.
		IReadOnlyList<string>? otherDocuments = _options.GetOtherDocumentTexts?.Invoke();
		string[]? otherTexts = otherDocuments is null ? null : [.. otherDocuments];

		// The scan observes the token itself, so a canceled request ends with the OperationCanceledException that the scan throws.
		return Task.Run<IReadOnlyList<CompletionItem>>(() => CollectItems(request, otherTexts, cancellationToken), CancellationToken.None);
	}

	private List<CompletionItem> CollectItems(CompletionRequest request, IReadOnlyList<string>? otherTexts, CancellationToken cancellationToken)
	{
		string text = request.DocumentText;
		TextRange? typed = WordScanner.FindWordAt(text, request.CaretOffset, _options.WordPattern);

		// The nearest occurrence of a word decides its place, and a word of another document comes after every word of this one.
		Dictionary<string, (int Distance, string Detail)> candidates = new(StringComparer.Ordinal);

		foreach (TextRange word in WordScanner.FindWords(text, _options.WordPattern, cancellationToken))
		{
			if (word.Length < _options.MinWordCharacters || word == typed)
				continue;

			int distance = word.Offset >= request.CaretOffset ? word.Offset - request.CaretOffset : request.CaretOffset - word.EndOffset;
			string value = text.Substring(word.Offset, word.Length);

			if (!candidates.TryGetValue(value, out (int Distance, string Detail) known) || distance < known.Distance)
				candidates[value] = (distance, DocumentDetail);
		}

		if (otherTexts is not null)
		{
			foreach (string otherText in otherTexts)
			{
				foreach (TextRange word in WordScanner.FindWords(otherText, _options.WordPattern, cancellationToken))
				{
					if (word.Length < _options.MinWordCharacters)
						continue;

					candidates.TryAdd(otherText.Substring(word.Offset, word.Length), (int.MaxValue, OtherDocumentDetail));
				}
			}
		}

		List<CompletionItem> items = [];
		int rank = 0;

		foreach (
			KeyValuePair<string, (int Distance, string Detail)> candidate in candidates
				.OrderBy(pair => pair.Value.Distance)
				.ThenBy(pair => pair.Key, StringComparer.Ordinal)
		)
		{
			if (items.Count == _options.MaxItems)
				break;

			items.Add(
				new CompletionItem(candidate.Key)
				{
					Kind = CompletionItemKind.Text,
					Detail = candidate.Value.Detail,
					SortText = rank++.ToString("D8", System.Globalization.CultureInfo.InvariantCulture),
				}
			);
		}

		return items;
	}
}
