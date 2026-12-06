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
