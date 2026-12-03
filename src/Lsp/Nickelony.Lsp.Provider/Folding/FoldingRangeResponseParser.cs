using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class FoldingRangeResponseParser
{
	/// <summary>Maps the folding ranges of a <c>textDocument/foldingRange</c> response onto the shared model.</summary>
	/// <param name="response">The response payload, or <see langword="null"/> when unavailable.</param>
	/// <param name="document">
	/// The requested document, whose text converts the lines of a server that counts them differently from the host,
	/// or <see langword="null"/> to keep the lines as the server sent them.
	/// </param>
	/// <returns>The usable ranges in response order, or an empty list when none are available.</returns>
	/// <remarks>
	/// A range with a negative line, or an end line before its start line,
	/// is dropped on its own and the other ranges stay usable. The character members are not read:
	/// the client advertises <c>lineFoldingOnly</c>, so a range addresses whole lines. A server line becomes the host
	/// line that holds its first character.
	/// </remarks>
	internal static IReadOnlyList<FoldingRange> Parse(IReadOnlyList<FoldingRangePayload>? response, RequestedDocument? document = null)
	{
		if (response is not { Count: > 0 })
			return [];

		ServerLineMapCache? lines = document?.Positions.Begin();
		var ranges = new List<FoldingRange>(response.Count);

		foreach (FoldingRangePayload payload in response)
		{
			if (payload is not { StartLine: >= 0 and int startLine, EndLine: int endLine } || endLine < startLine)
				continue;

			if (lines is not null && document is not null)
			{
				startLine = lines.ToHostLineIndex(document.DocumentUri, startLine);
				endLine = lines.ToHostLineIndex(document.DocumentUri, endLine);
			}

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
