using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Parses completion payloads against document text, which the tests give as a string instead of a line map.
/// </summary>
internal static class CompletionParserTestHelpers
{
	internal static IReadOnlyList<CompletionItem> Parse(
		IEnumerable<Protocol.CompletionItemPayload> itemPayloads,
		string content,
		CompletionResolveFactory? resolveFactory = null
	)
	{
		return CompletionResponseParser.Parse(itemPayloads, TextLineMap.Build(content), resolveFactory);
	}

	internal static CompletionItem? ParseItem(
		Protocol.CompletionItemPayload itemPayload,
		int priorityRank,
		string content,
		Func<CancellationToken, Task<CompletionItem>>? resolveAsync = null
	)
	{
		return CompletionResponseParser.ParseItem(itemPayload, priorityRank, lineMap: TextLineMap.Build(content), resolveAsync);
	}
}
