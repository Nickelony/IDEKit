using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;

/// <summary>
/// Turns the folding ranges a provider returned for a text into the folds an editor creates for that text.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A range that starts past the last line is dropped, and one that ends past it is clamped to it.
/// </description>
/// </item>
/// <item>
/// <description>A range left with no line to hide is dropped, and so is a <see langword="null"/> entry.</description>
/// </item>
/// <item>
/// <description>
/// The fold of a range starts at the end of its first line, so that line stays visible, and ends at the end
/// of its last line.
/// </description>
/// </item>
/// <item>
/// <description>The folds come in start order, with nested ranges after the range that holds them.</description>
/// </item>
/// <item>
/// <description>
/// A range that starts on the line of an earlier one, or that starts inside another range
/// and ends after it, is dropped, because an editor shows one fold marker per line and nests folds only fully.
/// </description>
/// </item>
/// <item>
/// <description>Among ranges that start on one line, the first in the provider's order stays.</description>
/// </item>
/// </list>
/// <para>
/// The planner holds no state and reads only its arguments.
/// </para>
/// </remarks>
internal static class FoldingPlanner
{
	/// <summary>Plans the folds of a text.</summary>
	/// <param name="text">The text the provider read when it answered.</param>
	/// <param name="ranges">The ranges the provider returned for <paramref name="text"/>, in any order.</param>
	/// <returns>The folds in start order, or an empty list when no range survives.</returns>
	internal static IReadOnlyList<FoldPlan> Plan(string text, IReadOnlyList<FoldingRange?> ranges)
	{
		if (ranges.Count == 0)
			return [];

		var lines = TextLineMap.Build(text);
		List<Candidate> candidates = new(ranges.Count);

		for (int order = 0; order < ranges.Count; order++)
		{
			if (ranges[order] is not { } range || range.StartLine >= lines.LineCount)
				continue;

			int endLineIndex = Math.Min(range.EndLine, lines.LineCount - 1);

			if (endLineIndex > range.StartLine)
				candidates.Add(new Candidate(range, endLineIndex, order));
		}

		candidates.Sort(
			static (left, right) =>
			{
				int byLine = left.Range.StartLine.CompareTo(right.Range.StartLine);
				return byLine != 0 ? byLine : left.Order.CompareTo(right.Order);
			}
		);

		List<FoldPlan> folds = new(candidates.Count);
		Stack<int> openEndLineIndexes = new();
		int previousStartLineIndex = -1;

		foreach (Candidate candidate in candidates)
		{
			int startLineIndex = candidate.Range.StartLine;

			if (startLineIndex == previousStartLineIndex)
				continue;

			while (openEndLineIndexes.Count > 0 && openEndLineIndexes.Peek() < startLineIndex)
				openEndLineIndexes.Pop();

			if (openEndLineIndexes.Count > 0 && candidate.EndLineIndex > openEndLineIndexes.Peek())
				continue;

			openEndLineIndexes.Push(candidate.EndLineIndex);
			previousStartLineIndex = startLineIndex;

			int start = LineEnd(lines, startLineIndex);
			int end = LineEnd(lines, candidate.EndLineIndex);

			folds.Add(new FoldPlan(TextRange.FromBounds(start, end), candidate.Range.Kind, candidate.Range.CollapsedText));
		}

		return folds;
	}

	private static int LineEnd(TextLineMap lines, int lineIndex) => lines.GetLineStartOffset(lineIndex) + lines.GetLineLength(lineIndex);

	private readonly record struct Candidate(FoldingRange Range, int EndLineIndex, int Order);
}
