using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;

/// <summary>
/// Chooses the header lines that stay pinned at the top of a view whose first visible line is inside nested scopes.
/// </summary>
/// <remarks>
/// <para>
/// A scope is the <see cref="DocumentSymbol.Range"/> of a symbol, and its header is the line
/// the range starts on. A line is inside a scope when the scope starts on an earlier line and extends past the start
/// of that line, so a scope that ends at the start of the next one does not pin its header to the next scope's
/// first line.
/// </para>
/// <para>
/// The pinned headers cover the first lines of the view, so the planner pins the headers of the first
/// line that stays visible below them, which is the smallest number of headers that equals the number of scopes
/// of the line below them. Where no such number exists, because pinning one more header moves that line out of a scope,
/// it pins the most headers that any such line asks for.
/// </para>
/// </remarks>
internal static class StickyScrollPlanner
{
	/// <summary>Returns the headers to pin for a view, from the outermost scope to the innermost.</summary>
	/// <param name="snapshot">The symbols of the document, with the line map of the text they describe.</param>
	/// <param name="firstVisibleLine">The zero-based first line of the view, before any header covers it.</param>
	/// <param name="maxLines">The most headers to pin; the outermost scopes win when more apply.</param>
	/// <returns>
	/// The headers, at most <paramref name="maxLines"/>, each on a line of its own; empty when the view
	/// is inside no scope.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="firstVisibleLine"/> is negative, or <paramref name="maxLines"/> is not positive.
	/// </exception>
	internal static IReadOnlyList<StickyScrollHeader> Plan(DocumentSymbolSnapshot snapshot, int firstVisibleLine, int maxLines)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(firstVisibleLine);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLines);

		List<StickyScrollHeader> longest = [];

		// With k headers pinned, the first line that stays visible is k lines below the first line of the view, and the headers are right when
		// that line is inside exactly k scopes. Scrolling can leave no such k, because pinning one more header moves the line out of a scope.
		for (int pinned = 0; pinned <= maxLines; pinned++)
		{
			List<StickyScrollHeader> headers = FindHeaders(snapshot, line: firstVisibleLine + pinned, maxLines);

			if (headers.Count == pinned)
				return headers;

			if (headers.Count > longest.Count)
				longest = headers;
		}

		return longest;
	}

	private static List<StickyScrollHeader> FindHeaders(DocumentSymbolSnapshot snapshot, int line, int maxLines)
	{
		TextLineMap lines = snapshot.Lines;

		// The text of the view can have fewer lines than the older text that the symbols describe.
		line = Math.Min(line, lines.LineCount - 1);

		int lineStart = lines.GetLineStartOffset(line);
		List<StickyScrollHeader> headers = [];

		foreach (DocumentSymbolPathSegment segment in DocumentSymbolPath.Find(snapshot.Symbols, lineStart))
		{
			if (segment.Symbol.Range is not { } range || range.EndOffset <= lineStart)
				break;

			int headerLine = lines.GetPosition(range.Offset).Line;

			// A scope that starts on the line itself or later has not been scrolled past, and neither has anything inside it.
			if (headerLine >= line)
				break;

			// Two scopes that start on one line pin that line once, for the outer scope.
			if (headers.Count == 0 || headers[^1].Line != headerLine)
				headers.Add(new StickyScrollHeader(segment.Symbol, headerLine, lines.GetLineText(headerLine)));

			if (headers.Count == maxLines)
				break;
		}

		return headers;
	}
}
