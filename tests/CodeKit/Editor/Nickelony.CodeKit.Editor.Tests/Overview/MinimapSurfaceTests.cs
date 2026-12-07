using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MinimapSurfaceTests
{
	private static readonly ArgbColor s_red = ArgbColor.FromRgb(255, 0, 0);
	private static readonly ArgbColor s_blue = ArgbColor.FromRgb(0, 0, 255);

	private static MinimapSurface Create(int windowLineCount, MinimapOptions? options = null)
	{
		var surface = new MinimapSurface(options ?? MinimapOptions.Default);

		surface.Resize(windowLineCount);

		return surface;
	}

	private static void RenderText(MinimapSurface surface, string text, ILineColorSource? colors)
	{
		string[] lines = text.Split('\n');
		surface.Render(lines.Length, lineIndex => lines[lineIndex], colors);
	}

	private static uint Pixel(MinimapSurface surface, int column, int row) => surface.GetPixel(column, row);

	private static uint[] Rows(MinimapSurface surface, int firstRow, int rowCount)
	{
		uint[] rows = new uint[rowCount * surface.Width];

		surface.CopyRows(firstRow, rowCount, rows);

		return rows;
	}

	// The pixels of the cell of a character that renders as a shape, which is two pixels by four.
	private static IEnumerable<uint> Cell(MinimapSurface surface, int column, int line) =>
		from row in Enumerable.Range(line * 4, 4)
		from x in Enumerable.Range(column * 2, 2)
		select Pixel(surface, x, row);

	private static uint ToPixel(ArgbColor color) => ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;

	[TestMethod]
	public void Render_PaintsOneBlockPerCharacterAndLeavesWhiteSpaceAndTheGapRowEmpty()
	{
		MinimapSurface surface = Create(2);

		RenderText(surface, "a b\ncc", colors: null);

		uint plain = ToPixel(MinimapOptions.Default.PlainColor);

		Assert.AreEqual(plain, Pixel(surface, 0, 0));
		Assert.AreEqual(0u, Pixel(surface, 1, 0));
		Assert.AreEqual(plain, Pixel(surface, 2, 0));
		Assert.AreEqual(0u, Pixel(surface, 0, 1), "The second row of a line is the gap to the next line.");
		Assert.AreEqual(plain, Pixel(surface, 1, 2));
	}

	[TestMethod]
	public void Render_WithRenderCharacters_PaintsTheShapeOfEachCharacterInACellOfTwoByFour()
	{
		var options = new MinimapOptions { RenderCharacters = true, MaxColumns = 10 };
		MinimapSurface surface = Create(2, options);

		RenderText(surface, "l m\nx", colors: null);

		Assert.AreEqual(20, surface.Width, "A cell is two pixels wide.");
		Assert.AreEqual(8, surface.Height, "A line takes four rows.");
		Assert.AreEqual(4, surface.LinePitch);

		// The stroke of an l is its middle font column, which the two cell columns share, and the space beside it stays empty.
		uint[] first = Rows(surface, 0, 4);

		Assert.IsTrue(first.Take(2).Concat(first.Skip(surface.Width).Take(2)).Any(pixel => pixel != 0u), "The l has pixels in its cell.");
		Assert.IsTrue(Cell(surface, column: 1, line: 0).All(pixel => pixel == 0u), "A space paints nothing.");
		Assert.IsTrue(Cell(surface, column: 2, line: 0).Any(pixel => pixel != 0u), "The m has pixels in its cell.");
		Assert.IsTrue(Cell(surface, column: 0, line: 1).Any(pixel => pixel != 0u), "The second line starts four rows down.");
		Assert.IsTrue(Cell(surface, column: 3, line: 0).All(pixel => pixel == 0u), "A column past the text stays empty.");
	}

	[TestMethod]
	public void Render_WithRenderCharacters_TintsTheShapeWithTheColorOfTheTokenAtTheCoverageOfEachPixel()
	{
		MinimapSurface surface = Create(1, new MinimapOptions { RenderCharacters = true });
		var colors = new FixedColors([[new LineColorRun(new TextRange(0, 1), s_red)]]);

		RenderText(surface, "H", colors);

		ReadOnlySpan<byte> cell = MinimapGlyphCache.GetCell('H');

		for (int row = 0; row < 4; row++)
		{
			for (int column = 0; column < 2; column++)
			{
				byte coverage = cell[(row * 2) + column];
				uint pixel = Pixel(surface, column, row);

				Assert.AreEqual(coverage == 0 ? 0u : 0x00FF0000u, pixel & 0x00FFFFFFu, "The color is the color of the token wherever the shape covers.");
				Assert.AreEqual((uint)((255 * coverage) + 127) / 255u, pixel >> 24, "The alpha is the coverage of the shape times the alpha of the color.");
			}
		}
	}

	[TestMethod]
	public void Render_WithRenderCharacters_CountsATabAsFourColumnsAndLeavesCharactersPastTheWidthOut()
	{
		MinimapSurface surface = Create(1, new MinimapOptions { RenderCharacters = true, MaxColumns = 6 });

		RenderText(surface, "\tab" + new string('x', 20), colors: null);

		Assert.AreEqual(12, surface.Width);
		Assert.IsTrue(Cell(surface, column: 3, line: 0).All(pixel => pixel == 0u));
		Assert.IsTrue(Cell(surface, column: 4, line: 0).Any(pixel => pixel != 0u));
		Assert.IsTrue(Cell(surface, column: 5, line: 0).Any(pixel => pixel != 0u));
	}

	[TestMethod]
	public void ScrollTo_WithRenderCharacters_KeepsTheSharedRowsOfFourPixelsEach()
	{
		MinimapSurface surface = Create(3, new MinimapOptions { RenderCharacters = true });
		const string snapshot = "a\nbb\nccc\ndddd";

		RenderText(surface, snapshot, null);
		surface.ScrollTo(1);
		RenderText(surface, snapshot, null);

		Assert.AreEqual(4, surface.PaintedLineCount);
		Assert.IsTrue(Cell(surface, column: 1, line: 0).Any(pixel => pixel != 0u), "The first line is now bb.");
		Assert.IsTrue(Cell(surface, column: 2, line: 0).All(pixel => pixel == 0u));
		Assert.IsTrue(Cell(surface, column: 3, line: 2).Any(pixel => pixel != 0u), "The last line is the new dddd.");
	}

	[TestMethod]
	public void SetLayout_WithALineStep_PaintsTheFirstLineOfEachGroupAndFitsTheDocumentIntoTheWindow()
	{
		MinimapSurface surface = Create(4);

		surface.SetLayout(lineStep: 3, lineStretch: 1);
		RenderText(surface, "a\nbb\nccc\ndddd\neeeee\nffffff\nggggggg\nhhhhhhhh\niiiiiiiii\njjjjjjjjjj", colors: null);

		Assert.AreEqual(3, surface.LineStep);
		Assert.AreEqual(4, surface.PaintedLineCount);

		// The window lines are the document lines 0, 3, 6 and 9, which are one, four, seven and ten characters long.
		for (int window = 0; window < 4; window++)
		{
			int length = (window * 3) + 1;

			Assert.AreNotEqual(0u, Pixel(surface, length - 1, window * 2), $"Line {window} paints its last character.");
			Assert.AreEqual(0u, Pixel(surface, length, window * 2), $"Line {window} paints nothing after its text.");
		}
	}

	[TestMethod]
	public void SetLayout_WithALineStretch_SpacesTheLinesOutAndKeepsTheSizeOfTheBlocks()
	{
		MinimapSurface surface = Create(2);

		surface.SetLayout(lineStep: 1, lineStretch: 3);
		RenderText(surface, "a\nb", colors: null);

		Assert.AreEqual(6, surface.LinePitch);
		Assert.AreEqual(12, surface.Height);

		Assert.AreNotEqual(0u, Pixel(surface, 0, 0), "The block keeps its one row and paints at the top of its slot.");

		for (int row = 1; row < 6; row++)
			Assert.AreEqual(0u, Pixel(surface, 0, row), $"Row {row} is empty space between two lines.");

		Assert.AreNotEqual(0u, Pixel(surface, 0, 6), "The second line starts after six rows.");
		Assert.AreEqual(0u, Pixel(surface, 0, 7));
	}

	[TestMethod]
	public void SetLayout_WithRenderCharactersAndAStretch_KeepsTheCellAtTheTopOfTheSlot()
	{
		MinimapSurface unstretched = Create(1, new MinimapOptions { RenderCharacters = true });
		MinimapSurface stretched = Create(1, new MinimapOptions { RenderCharacters = true });

		stretched.SetLayout(lineStep: 1, lineStretch: 2);
		RenderText(unstretched, "H", colors: null);
		RenderText(stretched, "H", colors: null);

		Assert.AreEqual(8, stretched.Height);

		for (int row = 0; row < 4; row++)
		{
			Assert.AreEqual(Pixel(unstretched, 0, row), Pixel(stretched, 0, row), $"Row {row} of the cell is as without a stretch.");
			Assert.AreEqual(Pixel(unstretched, 1, row), Pixel(stretched, 1, row));
		}

		for (int row = 4; row < 8; row++)
		{
			Assert.AreEqual(0u, Pixel(stretched, 0, row), $"Row {row} is the empty rest of the slot.");
			Assert.AreEqual(0u, Pixel(stretched, 1, row));
		}
	}

	[TestMethod]
	public void SetLayout_Changed_MarksEveryRowAndAnEditRepaintsTheWindowLinesThatShowTheLine()
	{
		MinimapSurface surface = Create(3);

		surface.SetLayout(lineStep: 2, lineStretch: 1);
		RenderText(surface, "a\nb\nc\nd\ne", null);
		surface.TakeDirtyRows();

		Assert.AreEqual(3, surface.PaintedLineCount);

		surface.InvalidateLines(1, 1);
		RenderText(surface, "a\nb\nc\nd\ne", null);

		Assert.AreEqual(3, surface.PaintedLineCount, "Line 1 is not the first line of a group, so no window line shows it.");

		surface.InvalidateLines(2, 3);
		RenderText(surface, "a\nb\nc\nd\ne", null);

		Assert.AreEqual(4, surface.PaintedLineCount, "Line 2 is the first line of the second group.");
		Assert.AreEqual((2, 2), surface.TakeDirtyRows());

		surface.SetLayout(lineStep: 2, lineStretch: 1);

		Assert.IsNull(surface.TakeDirtyRows(), "The same layout changes nothing.");

		surface.SetLayout(lineStep: 1, lineStretch: 1);

		Assert.AreEqual((0, surface.Height), surface.TakeDirtyRows());
	}

	[TestMethod]
	public void SetLayout_BelowOne_Throws()
	{
		MinimapSurface surface = Create(1);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.SetLayout(lineStep: 0, lineStretch: 1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.SetLayout(lineStep: 1, lineStretch: 0));
	}

	[TestMethod]
	public void Render_WithAScale_PaintsEachBlockAsASquareOfThatScaleAndKeepsAGapRowOfThatScale()
	{
		MinimapSurface surface = Create(2, new MinimapOptions { Scale = 2, MaxColumns = 10 });

		RenderText(surface, "a b\nc", colors: null);

		Assert.AreEqual(20, surface.Width);
		Assert.AreEqual(4, surface.LinePitch);
		Assert.AreEqual(8, surface.Height);

		foreach (int row in new[] { 0, 1 })
		{
			foreach (int column in new[] { 0, 1, 4, 5 })
				Assert.AreNotEqual(0u, Pixel(surface, column, row), $"({column}, {row}) is part of a block.");

			foreach (int column in new[] { 2, 3, 6 })
				Assert.AreEqual(0u, Pixel(surface, column, row), $"({column}, {row}) is the space or past the text.");
		}

		Assert.AreEqual(0u, Pixel(surface, 0, 2), "The gap is two rows at scale two.");
		Assert.AreEqual(0u, Pixel(surface, 0, 3));
		Assert.AreNotEqual(0u, Pixel(surface, 0, 4), "The second line starts four rows down.");
	}

	[TestMethod]
	public void Render_WithAScaleAndRenderCharacters_MakesEachPixelOfTheShapeASquareOfThatScale()
	{
		MinimapSurface surface = Create(1, new MinimapOptions { Scale = 3, RenderCharacters = true, MaxColumns = 4 });

		RenderText(surface, "H", colors: null);

		Assert.AreEqual(24, surface.Width);
		Assert.AreEqual(12, surface.Height);

		ReadOnlySpan<byte> cell = MinimapGlyphCache.GetCell('H');

		for (int row = 0; row < 12; row++)
		{
			for (int column = 0; column < 6; column++)
			{
				byte coverage = cell[((row / 3) * 2) + (column / 3)];

				Assert.AreEqual(coverage == 0, Pixel(surface, column, row) == 0u, $"({column}, {row}) follows the pixel ({column / 3}, {row / 3}) of the shape.");
			}
		}
	}

	[TestMethod]
	public void SetLayout_WithAScaleAndAStretch_MultipliesThePitchOfTheLine()
	{
		MinimapSurface surface = Create(2, new MinimapOptions { Scale = 2 });

		surface.SetLayout(lineStep: 1, lineStretch: 3);

		Assert.AreEqual(12, surface.LinePitch);
		Assert.AreEqual(24, surface.Height);
	}

	[TestMethod]
	public void Render_PaintsEachRunInItsColorAndTheRestInThePlainColor()
	{
		MinimapSurface surface = Create(1);

		var colors = new FixedColors([
			[new LineColorRun(new TextRange(0, 2), s_red), new LineColorRun(new TextRange(3, 1), s_blue)],
		]);

		RenderText(surface, "abcdef", colors);

		Assert.AreEqual(ToPixel(s_red), Pixel(surface, 0, 0));
		Assert.AreEqual(ToPixel(s_red), Pixel(surface, 1, 0));
		Assert.AreEqual(ToPixel(MinimapOptions.Default.PlainColor), Pixel(surface, 2, 0));
		Assert.AreEqual(ToPixel(s_blue), Pixel(surface, 3, 0));
		Assert.AreEqual(ToPixel(MinimapOptions.Default.PlainColor), Pixel(surface, 4, 0));
	}

	[TestMethod]
	public void Render_CountsATabAsFourColumnsAndLeavesCharactersPastTheWidthOut()
	{
		MinimapSurface surface = Create(1, new MinimapOptions { MaxColumns = 8 });

		RenderText(surface, "\tab" + new string('x', 20), colors: null);

		Assert.AreEqual(0u, Pixel(surface, 3, 0));
		Assert.AreNotEqual(0u, Pixel(surface, 4, 0));
		Assert.AreNotEqual(0u, Pixel(surface, 7, 0));
		Assert.AreEqual(8, surface.Width);
	}

	[TestMethod]
	public void Render_OnlyPaintsTheMarkedLines()
	{
		MinimapSurface surface = Create(3);
		const string snapshot = "a\nb\nc";

		RenderText(surface, snapshot, null);

		Assert.AreEqual(3, surface.PaintedLineCount);

		RenderText(surface, snapshot, null);

		Assert.AreEqual(3, surface.PaintedLineCount, "Nothing is marked, so nothing is painted.");

		surface.InvalidateLines(1, 1);
		RenderText(surface, snapshot, null);

		Assert.AreEqual(4, surface.PaintedLineCount);
	}

	[TestMethod]
	public void InvalidateLines_AfterAnEdit_RepaintsTheTouchedLineOnly()
	{
		MinimapSurface surface = Create(3);

		RenderText(surface, "a\nb\nc", null);
		surface.TakeDirtyRows();
		surface.InvalidateLines(1, 1);
		RenderText(surface, "a\n\nc", null);

		Assert.AreEqual(4, surface.PaintedLineCount);
		Assert.AreEqual(0u, Pixel(surface, 0, 2));
		Assert.AreEqual((2, 2), surface.TakeDirtyRows());
	}

	[TestMethod]
	public void InvalidateLines_OutsideTheWindow_IsIgnored()
	{
		MinimapSurface surface = Create(2);

		RenderText(surface, "a\nb\nc\nd", null);
		surface.InvalidateLines(2, 3);
		RenderText(surface, "a\nb\nc\nd", null);

		Assert.AreEqual(2, surface.PaintedLineCount);
	}

	[TestMethod]
	public void ScrollTo_ByOneLine_KeepsTheSharedRowsAndPaintsTheNewLineOnly()
	{
		MinimapSurface surface = Create(3);
		const string snapshot = "a\nbb\nccc\ndddd";

		RenderText(surface, snapshot, null);
		surface.ScrollTo(1);
		RenderText(surface, snapshot, null);

		Assert.AreEqual(4, surface.PaintedLineCount);
		Assert.AreEqual(1, surface.FirstLineIndex);

		// The window now holds lines bb, ccc and dddd: the rows of the first two moved up and the third is new.
		Assert.AreNotEqual(0u, Pixel(surface, 1, 0));
		Assert.AreEqual(0u, Pixel(surface, 2, 0));
		Assert.AreNotEqual(0u, Pixel(surface, 2, 2));
		Assert.AreNotEqual(0u, Pixel(surface, 3, 4));
	}

	[TestMethod]
	public void ScrollTo_UpByOneLine_PaintsTheNewFirstLineOnly()
	{
		MinimapSurface surface = Create(3);
		const string snapshot = "a\nbb\nccc\ndddd";

		surface.ScrollTo(1);
		RenderText(surface, snapshot, null);
		surface.ScrollTo(0);
		RenderText(surface, snapshot, null);

		Assert.AreEqual(4, surface.PaintedLineCount);
		Assert.AreNotEqual(0u, Pixel(surface, 0, 0));
		Assert.AreEqual(0u, Pixel(surface, 1, 0));
		Assert.AreNotEqual(0u, Pixel(surface, 1, 2));
	}

	[TestMethod]
	public void ScrollTo_PastTheWindow_PaintsEveryLineAgain()
	{
		MinimapSurface surface = Create(2);
		const string snapshot = "a\nb\nc\nd\ne";

		RenderText(surface, snapshot, null);
		surface.ScrollTo(3);
		RenderText(surface, snapshot, null);

		Assert.AreEqual(4, surface.PaintedLineCount);
	}

	[TestMethod]
	public void Render_OfADocumentPastTheColoredLineBound_PaintsEveryLineInThePlainColorWithoutAskingTheSource()
	{
		var colors = new FixedColors([
			[new LineColorRun(new TextRange(0, 1), s_red)],
		]);

		MinimapSurface surface = Create(1, new MinimapOptions { MaxColoredLines = 2 });

		RenderText(surface, "a\nb\nc", colors);

		Assert.AreEqual(ToPixel(MinimapOptions.Default.PlainColor), Pixel(surface, 0, 0));
		Assert.AreEqual(0, colors.Asked);
	}

	[TestMethod]
	public void Render_OfALinePastTheEndOfTheDocument_PaintsNothing()
	{
		MinimapSurface surface = Create(3);

		RenderText(surface, "a", null);

		Assert.AreEqual(1, surface.PaintedLineCount);
		Assert.IsTrue(Rows(surface, 0, surface.Height).Skip(surface.Width * 2).All(pixel => pixel == 0u));
	}

	[TestMethod]
	public void CopyRows_CopiesTheRequestedRowsToTheStartOfTheBufferAndLeavesTheRestOfItAlone()
	{
		MinimapSurface surface = Create(3);

		RenderText(surface, "a\nb\nc", null);

		uint[] buffer = new uint[(3 * surface.Width) + 5];

		Array.Fill(buffer, 7u);
		surface.CopyRows(firstRow: 4, rowCount: 2, buffer);

		Assert.AreSequenceEqual(Rows(surface, 4, 2), buffer.Take(2 * surface.Width));
		Assert.IsTrue(buffer.Skip(2 * surface.Width).All(pixel => pixel == 7u));
	}

	[TestMethod]
	public void CopyRows_IntoABufferThatIsTooShortOrRowsPastTheSurface_Throws()
	{
		MinimapSurface surface = Create(2);

		Assert.ThrowsExactly<ArgumentException>(() => surface.CopyRows(0, surface.Height, new uint[surface.Width]));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.CopyRows(1, surface.Height, new uint[surface.Height * surface.Width]));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.CopyRows(-1, 1, new uint[surface.Width]));
	}

	[TestMethod]
	public void CopyRows_IntoAReusedBuffer_AllocatesNothing()
	{
		MinimapSurface surface = Create(20);
		uint[] buffer = new uint[surface.Height * surface.Width];

		surface.CopyRows(0, surface.Height, buffer);

		long before = GC.GetAllocatedBytesForCurrentThread();

		for (int step = 0; step < 100; step++)
			surface.CopyRows(0, surface.Height, buffer);

		Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	public void TakeDirtyRows_ReportsTheRowsOfTheMarkedLinesOnceAndThenNothing()
	{
		MinimapSurface surface = Create(4);

		surface.TakeDirtyRows();
		surface.InvalidateLines(1, 2);

		Assert.AreEqual((2, 4), surface.TakeDirtyRows());
		Assert.IsNull(surface.TakeDirtyRows());
	}

	[TestMethod]
	public void Resize_MarksEveryLineOfTheNewWindow()
	{
		MinimapSurface surface = Create(2);

		surface.TakeDirtyRows();
		surface.Resize(5);

		Assert.AreEqual((0, 10), surface.TakeDirtyRows());
		Assert.AreEqual(5 * 2 * surface.Width, Rows(surface, 0, surface.Height).Length);
	}

	private sealed class FixedColors(IReadOnlyList<LineColorRun>[] lines) : ILineColorSource
	{
		public int Asked { get; private set; }

		public event EventHandler<LineColorsChangedEventArgs>? LineColorsChanged
		{
			add { }
			remove { }
		}

		public IReadOnlyList<LineColorRun>? GetLineColors(int lineIndex)
		{
			Asked++;
			return lineIndex < lines.Length ? lines[lineIndex] : null;
		}
	}
}
