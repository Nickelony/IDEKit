using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;

/// <summary>
/// Folds a document by its region markers, its bracket pairs and its indentation, which a host with no language
/// server uses.
/// </summary>
/// <remarks>
/// <para>
/// A region folds from its start marker to its end marker, which the fold hides too, and its range
/// is of kind <see cref="FoldingRangeKind.Region"/>. A bracket pair folds the lines between its opener and its closer,
/// and a block folds the deeper lines below the line that opens it. A fold that hides no line is not reported.
/// A pattern that runs past its match timeout stops its source, and the folds found by then stand.
/// </para>
/// <para>
/// The provider keeps no state, so one instance serves every editor. It answers every request, an empty list for a text
/// with nothing to fold.
/// </para>
/// </remarks>
public sealed class StructuralFoldingRangeProvider : IFoldingRangeProvider
{
	private readonly StructuralFoldingOptions _options;

	/// <param name="options">
	/// The options of the provider, or <see langword="null"/> for <see cref="StructuralFoldingOptions.Default"/>.
	/// </param>
	public StructuralFoldingRangeProvider(StructuralFoldingOptions? options = null) => _options = options ?? StructuralFoldingOptions.Default;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		var lines = TextLineMap.Build(request.DocumentText);

		List<FoldingRange> ranges = [];
		HashSet<int> started = [];

		Add(ranges, started, FoldMarkers(lines, cancellationToken));

		if (_options.BracketPairs.Count > 0)
			Add(ranges, started, FoldBrackets(request.DocumentText, lines, cancellationToken));

		if (_options.FoldByIndentation)
			Add(ranges, started, FoldIndentation(request.DocumentText, lines, cancellationToken));

		return Task.FromResult<IReadOnlyList<FoldingRange>?>(ranges);
	}

	// A line that starts a fold of an earlier source starts no fold of a later one.
	private static void Add(List<FoldingRange> ranges, HashSet<int> started, List<FoldingRange> source)
	{
		foreach (FoldingRange range in source)
		{
			if (started.Add(range.StartLine))
				ranges.Add(range);
		}
	}

	private List<FoldingRange> FoldMarkers(TextLineMap lines, CancellationToken cancellationToken)
	{
		List<FoldingRange> ranges = [];

		// A region needs both markers, so a language that names one folds no region.
		if (_options.MarkerStart is not { } markerStart || _options.MarkerEnd is not { } markerEnd)
			return ranges;

		Stack<int> open = [];

		for (int lineIndex = 0; lineIndex < lines.LineCount; lineIndex++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			string lineText = lines.GetLineText(lineIndex);

			if (IsMatch(markerStart, lineText))
			{
				open.Push(lineIndex);
			}
			else if (open.Count > 0 && IsMatch(markerEnd, lineText))
			{
				int start = open.Pop();

				if (lineIndex > start)
					ranges.Add(new FoldingRange(start, lineIndex) { Kind = FoldingRangeKind.Region });
			}
		}

		return ranges;
	}

	private List<FoldingRange> FoldBrackets(string text, TextLineMap lines, CancellationToken cancellationToken)
	{
		List<FoldingRange> ranges = [];

		foreach (BracketToken token in BracketOperations.Scan(text, _options.Comments, _options.BracketPairs))
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (!token.IsOpening || !token.IsMatched)
				continue;

			int startLineIndex = lines.GetPosition(token.Offset).Line;
			TextPosition closer = lines.GetPosition(token.PartnerOffset);

			// A closer that starts its line stays visible, so the fold ends on the line before it.
			int endLineIndex = IsFirstOnLine(text, lines, offset: token.PartnerOffset, lineIndex: closer.Line) ? closer.Line - 1 : closer.Line;

			if (endLineIndex > startLineIndex)
				ranges.Add(new FoldingRange(startLineIndex, endLineIndex));
		}

		return ranges;
	}

	private List<FoldingRange> FoldIndentation(string text, TextLineMap lines, CancellationToken cancellationToken)
	{
		List<FoldingRange> ranges = [];
		Stack<(int Indentation, int StartLineIndex)> open = [];

		int lastContentLineIndex = -1;
		int lastIndentation = 0;

		for (int lineIndex = 0; lineIndex < lines.LineCount; lineIndex++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (!TryMeasure(text, lines, lineIndex, out int indentation))
				continue;

			// A block ends at the first line that is as shallow as the line that opened it.
			while (open.Count > 0 && open.Peek().Indentation >= indentation)
				Close(ranges, open.Pop().StartLineIndex, endLineIndex: _options.IncludeTrailingBlankLines ? lineIndex - 1 : lastContentLineIndex);

			if (lastContentLineIndex >= 0 && indentation > lastIndentation)
				open.Push((lastIndentation, lastContentLineIndex));

			lastContentLineIndex = lineIndex;
			lastIndentation = indentation;
		}

		while (open.Count > 0)
			Close(ranges, open.Pop().StartLineIndex, endLineIndex: _options.IncludeTrailingBlankLines ? lines.LineCount - 1 : lastContentLineIndex);

		return ranges;
	}

	private static void Close(List<FoldingRange> ranges, int startLineIndex, int endLineIndex)
	{
		if (endLineIndex > startLineIndex)
			ranges.Add(new FoldingRange(startLineIndex, endLineIndex));
	}

	// A blank line has no indentation, and a tab counts up to the next tab stop.
	private bool TryMeasure(string text, TextLineMap lines, int lineIndex, out int indentation)
	{
		int start = lines.GetLineStartOffset(lineIndex);
		int end = start + lines.GetLineLength(lineIndex);

		indentation = 0;

		for (int index = start; index < end; index++)
		{
			char character = text[index];

			if (character == ' ')
				indentation++;
			else if (character == '\t')
				indentation += _options.TabSize - (indentation % _options.TabSize);
			else if (char.IsWhiteSpace(character))
				indentation++;
			else
				return true;
		}

		return false;
	}

	private static bool IsFirstOnLine(string text, TextLineMap lines, int offset, int lineIndex)
	{
		for (int index = lines.GetLineStartOffset(lineIndex); index < offset; index++)
		{
			if (!char.IsWhiteSpace(text[index]))
				return false;
		}

		return true;
	}

	private static bool IsMatch(Regex pattern, string lineText)
	{
		try
		{
			return pattern.IsMatch(lineText);
		}
		catch (RegexMatchTimeoutException)
		{
			return false;
		}
	}
}
