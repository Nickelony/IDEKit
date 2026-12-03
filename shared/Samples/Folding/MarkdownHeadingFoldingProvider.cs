using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Answers a folding-range request with one section for each heading of a Markdown document, which a host serves
/// without a language server.
/// </summary>
/// <remarks>
/// A section runs from its heading to the line before the next heading of the same or a higher level, or to the end
/// of the document, and it leaves the blank lines at its end visible so that collapsed sections stay apart.
/// A heading with nothing below it folds nothing.
/// </remarks>
internal sealed class MarkdownHeadingFoldingProvider : IFoldingRangeProvider
{
	public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
	{
		string text = request.DocumentText;
		IReadOnlyList<FoundHeading> headings = MarkdownHeadingScanner.Scan(text);

		var lines = TextLineMap.Build(text);
		List<FoldingRange> ranges = [];

		for (int index = 0; index < headings.Count; index++)
		{
			FoundHeading heading = headings[index];

			// A Setext heading ends on its underline, so the fold starts there and keeps both lines of the heading visible.
			int startLineIndex = lines.GetPosition(Math.Max(heading.Range.Offset, heading.Range.EndOffset - 1)).Line;
			int endLineIndex = lines.LineCount - 1;

			for (int following = index + 1; following < headings.Count; following++)
			{
				if (headings[following].Level <= heading.Level)
				{
					endLineIndex = lines.GetPosition(headings[following].Range.Offset).Line - 1;
					break;
				}
			}

			while (endLineIndex > startLineIndex && string.IsNullOrWhiteSpace(lines.GetLineText(endLineIndex)))
				endLineIndex--;

			if (endLineIndex > startLineIndex)
				ranges.Add(new FoldingRange(startLineIndex, endLineIndex) { Kind = FoldingRangeKind.Region });
		}

		return Task.FromResult<IReadOnlyList<FoldingRange>?>(ranges);
	}
}
