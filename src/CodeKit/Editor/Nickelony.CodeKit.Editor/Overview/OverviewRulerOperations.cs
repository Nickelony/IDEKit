using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>
/// Maps between the document and an overview ruler: where the marks and the viewport band sit, and where a click
/// scrolls to.
/// </summary>
/// <remarks>
/// <para>
/// The ruler spreads the whole document height over its own height, so a position is a fraction of the document.
/// The functions take the document and viewport heights that the engine's text view reports, and a function from a line
/// to its visual top. Folded lines and wrapped lines need no rule here: a folded line has the top of the line
/// that shows it, and a wrapped line has the height its rows take.
/// </para>
/// </remarks>
public static class OverviewRulerOperations
{
	/// <summary>Maps lines of a document to the bands of the ruler that mark them.</summary>
	/// <param name="lineNumbers">
	/// The one-based numbers of the lines to mark, in any order; a number outside the document is ignored.
	/// </param>
	/// <param name="lineCount">The number of lines of the document.</param>
	/// <param name="getVisualTop">Returns the visual top of a line in the document, from its one-based number.</param>
	/// <param name="documentHeight">The height of the whole document in the text view.</param>
	/// <param name="rulerHeight">The height of the ruler.</param>
	/// <param name="minMarkHeight">
	/// The height a mark takes at least, so a mark of a line in a very long document stays visible.
	/// </param>
	/// <returns>The bands in top-to-bottom order; marks that touch or overlap are one band.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="lineNumbers"/> or <paramref name="getVisualTop"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The result holds at most one band for each <paramref name="minMarkHeight"/> of the ruler, so ten thousand marks
	/// cost no more than a screenful.
	/// </remarks>
	public static IReadOnlyList<OverviewBand> MapMarks(
		IReadOnlyList<int> lineNumbers,
		int lineCount,
		Func<int, double> getVisualTop,
		double documentHeight,
		double rulerHeight,
		double minMarkHeight
	)
	{
		ArgumentNullException.ThrowIfNull(lineNumbers);
		ArgumentNullException.ThrowIfNull(getVisualTop);

		if (!NumericValidation.IsFinitePositive(documentHeight) || !NumericValidation.IsFinitePositive(rulerHeight) || lineNumbers.Count == 0)
			return [];

		List<double> tops = new(lineNumbers.Count);

		foreach (int lineNumber in lineNumbers)
		{
			if (lineNumber >= 1 && lineNumber <= lineCount)
				tops.Add(Math.Clamp(getVisualTop(lineNumber) / documentHeight * rulerHeight, 0.0, rulerHeight));
		}

		tops.Sort();

		List<OverviewBand> bands = [];

		foreach (double top in tops)
		{
			if (bands.Count > 0 && top <= bands[^1].Bottom)
			{
				OverviewBand last = bands[^1];
				bands[^1] = last with { Height = Math.Max(last.Height, top + minMarkHeight - last.Top) };
			}
			else
			{
				bands.Add(new OverviewBand(top, minMarkHeight));
			}
		}

		return bands;
	}

	/// <summary>Returns the band of the ruler that shows the part of the document the viewport holds.</summary>
	/// <param name="scrollOffset">The distance from the top of the document to the top of the viewport.</param>
	/// <param name="viewportHeight">The height of the viewport.</param>
	/// <param name="documentHeight">The height of the whole document.</param>
	/// <param name="rulerHeight">The height of the ruler.</param>
	/// <param name="minBandHeight">
	/// The height the band takes at least, so a viewport over a very long document stays visible.
	/// </param>
	/// <returns>The band, which lies inside the ruler; the whole ruler when the document fits the viewport.</returns>
	public static OverviewBand GetViewportBand(
		double scrollOffset,
		double viewportHeight,
		double documentHeight,
		double rulerHeight,
		double minBandHeight
	)
	{
		if (
			!NumericValidation.IsFinitePositive(documentHeight)
			|| !NumericValidation.IsFinitePositive(rulerHeight)
			|| documentHeight <= viewportHeight
		)
		{
			return new OverviewBand(0.0, Math.Max(rulerHeight, 0.0));
		}

		double height = Math.Min(Math.Max(viewportHeight / documentHeight * rulerHeight, minBandHeight), rulerHeight);
		double top = Math.Clamp(scrollOffset / documentHeight * rulerHeight, 0.0, rulerHeight - height);

		return new OverviewBand(top, height);
	}

	/// <summary>
	/// Returns the scroll offset that centers the viewport on a point of the ruler, which a click or a drag asks for.
	/// </summary>
	/// <param name="rulerY">The distance from the top of the ruler to the point.</param>
	/// <param name="viewportHeight">The height of the viewport.</param>
	/// <param name="documentHeight">The height of the whole document.</param>
	/// <param name="rulerHeight">The height of the ruler.</param>
	/// <returns>
	/// The offset, clamped so the viewport stays inside the document; zero when the document fits the viewport.
	/// </returns>
	public static double GetScrollOffset(double rulerY, double viewportHeight, double documentHeight, double rulerHeight)
	{
		if (
			!NumericValidation.IsFinitePositive(documentHeight)
			|| !NumericValidation.IsFinitePositive(rulerHeight)
			|| documentHeight <= viewportHeight
		)
		{
			return 0.0;
		}

		double center = Math.Clamp(rulerY, 0.0, rulerHeight) / rulerHeight * documentHeight;

		return Math.Clamp(center - (viewportHeight / 2.0), 0.0, documentHeight - viewportHeight);
	}

	/// <summary>
	/// Returns the index of the first line of the window of a minimap that follows the scroll of the editor.
	/// </summary>
	/// <param name="scrollFraction">How far the editor scrolled, from zero at the top to one at the bottom.</param>
	/// <param name="lineCount">The number of lines of the document.</param>
	/// <param name="windowLineCount">The number of lines the minimap shows at once.</param>
	/// <returns>The zero-based index of the first line; zero when the whole document fits the window.</returns>
	/// <remarks>
	/// The window moves proportionally, so the top of the document shows at the top of the minimap and the end
	/// of the document at its bottom.
	/// </remarks>
	public static int GetMinimapFirstLineIndex(double scrollFraction, int lineCount, int windowLineCount)
	{
		if (lineCount <= windowLineCount || windowLineCount <= 0)
			return 0;

		return (int)Math.Round(Math.Clamp(scrollFraction, 0.0, 1.0) * (lineCount - windowLineCount));
	}
}
