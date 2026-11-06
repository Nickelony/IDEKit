using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class FoldingRangeResponseParser
{
	/// <summary>Maps the folding ranges of a <c>textDocument/foldingRange</c> response onto the shared model.</summary>
	/// <param name="response">The response payload, or <see langword="null"/> when unavailable.</param>
	/// <returns>The usable ranges in response order, or an empty list when none are available.</returns>
	/// <remarks>
	/// A range with a negative line, or an end line before its start line, is dropped on its own and the other ranges stay usable.
	/// The character members are not read: the client advertises <c>lineFoldingOnly</c>, so a range addresses whole lines.
	/// </remarks>
	internal static IReadOnlyList<FoldingRange> Parse(IReadOnlyList<FoldingRangePayload>? response)
	{
		if (response is not { Count: > 0 })
			return [];

		var ranges = new List<FoldingRange>(response.Count);

		foreach (FoldingRangePayload payload in response)
		{
			if (payload is not { StartLine: >= 0 and int startLine, EndLine: int endLine } || endLine < startLine)
				continue;

			ranges.Add(
				new FoldingRange(startLine, endLine)
				{
					Kind = FoldingRangeKindConversion.FromProtocol(payload.Kind),
					CollapsedText = payload.CollapsedText,
				}
			);
		}

		return ranges;
	}
}
