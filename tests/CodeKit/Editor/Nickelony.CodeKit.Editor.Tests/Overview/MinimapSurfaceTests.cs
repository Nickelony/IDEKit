using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MinimapSurfaceTests
{
	private static readonly ArgbColor s_red = ArgbColor.FromRgb(255, 0, 0);
	private static readonly ArgbColor s_blue = ArgbColor.FromRgb(0, 0, 255);

	private static readonly double[] s_scales = [0.5, 1.25, 3.0];
	private static readonly double[] s_deviceScales = [1.0, 1.25, 1.5];

	private static MinimapSurface Create(int windowLineCount, MinimapOptions? options = null, double deviceScale = 1.0)
	{
		var surface = new MinimapSurface(options ?? MinimapOptions.Default);

		surface.SetDeviceScale(deviceScale);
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

	// The pixels of the cell of a character that renders as a shape at scale two on a device scale of one, where the cell is the two
	// pixels by four of the table.
	private static IEnumerable<uint> Cell(MinimapSurface surface, int column, int line) =>
		from row in Enumerable.Range(line * 4, 4)
		from x in Enumerable.Range(column * 2, 2)
		select Pixel(surface, x, row);

	// The pixel that a shape of the plain color paints for a coverage, with a coverage of zero painting nothing.
	private static uint Tinted(byte coverage)
	{
		if (coverage == 0)
			return 0u;

		uint plain = ToPixel(MinimapOptions.Default.PlainColor);
		uint alpha = (((plain >> 24) * coverage) + 127u) / 255u;

		return (plain & 0x00FFFFFFu) | (alpha << 24);
	}

	private static string Describe(double scale, double deviceScale) => $"scale {scale} at device scale {deviceScale}";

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
	public void Render_WithRenderCharactersAtScaleTwo_PaintsTheShapeOfEachCharacterInACellOfTwoByFour()
	{
		var options = new MinimapOptions { RenderCharacters = true, MaxColumns = 10, Scale = 2.0 };
		MinimapSurface surface = Create(2, options);

		RenderText(surface, "l m\nx", colors: null);

		Assert.AreEqual(20, surface.Width, "A cell is two pixels wide at scale two.");
		Assert.AreEqual(8, surface.Height, "A line takes four rows at scale two.");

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
		MinimapSurface surface = Create(1, new MinimapOptions { RenderCharacters = true, Scale = 2.0 });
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
		MinimapSurface surface = Create(1, new MinimapOptions { RenderCharacters = true, MaxColumns = 6, Scale = 2.0 });

		RenderText(surface, "\tab" + new string('x', 20), colors: null);

		Assert.AreEqual(12, surface.Width);
		Assert.IsTrue(Cell(surface, column: 3, line: 0).All(pixel => pixel == 0u));
		Assert.IsTrue(Cell(surface, column: 4, line: 0).Any(pixel => pixel != 0u));
		Assert.IsTrue(Cell(surface, column: 5, line: 0).Any(pixel => pixel != 0u));
	}

	[TestMethod]
	public void ScrollTo_WithRenderCharactersAtScaleTwo_KeepsTheSharedRowsOfFourPixelsEach()
	{
		MinimapSurface surface = Create(3, new MinimapOptions { RenderCharacters = true, Scale = 2.0 });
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

		Assert.AreEqual(12, surface.Height, "A slot is three lines of two rows.");

		Assert.AreNotEqual(0u, Pixel(surface, 0, 0), "The block keeps its one row and paints at the top of its slot.");

		for (int row = 1; row < 6; row++)
			Assert.AreEqual(0u, Pixel(surface, 0, row), $"Row {row} is empty space between two lines.");

		Assert.AreNotEqual(0u, Pixel(surface, 0, 6), "The second line starts after six rows.");
		Assert.AreEqual(0u, Pixel(surface, 0, 7));
	}

	[TestMethod]
	public void SetLayout_WithRenderCharactersAndAStretch_KeepsTheCellAtTheTopOfTheSlot()
	{
		MinimapSurface unstretched = Create(1, new MinimapOptions { RenderCharacters = true, Scale = 2.0 });
		MinimapSurface stretched = Create(1, new MinimapOptions { RenderCharacters = true, Scale = 2.0 });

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
	public void Render_WithAScale_PaintsEachBlockAsWideAsTheCellAndKeepsAGapRowOfOneDevicePixel()
	{
		MinimapSurface surface = Create(2, new MinimapOptions { Scale = 2.0, MaxColumns = 10 });

		RenderText(surface, "a b\nc", colors: null);

		Assert.AreEqual(20, surface.Width);
		Assert.AreEqual(8, surface.Height, "A line is four rows at scale two.");

		foreach (int row in new[] { 0, 1, 2 })
		{
			foreach (int column in new[] { 0, 1, 4, 5 })
				Assert.AreNotEqual(0u, Pixel(surface, column, row), $"({column}, {row}) is part of a block.");

			foreach (int column in new[] { 2, 3, 6 })
				Assert.AreEqual(0u, Pixel(surface, column, row), $"({column}, {row}) is the space or past the text.");
		}

		Assert.AreEqual(0u, Pixel(surface, 0, 3), "The gap stays one device pixel at scale two.");
		Assert.AreNotEqual(0u, Pixel(surface, 0, 4), "The second line starts four rows down.");
		Assert.AreNotEqual(0u, Pixel(surface, 0, 6));
		Assert.AreEqual(0u, Pixel(surface, 0, 7));
	}

	[TestMethod]
	public void Render_WithRenderCharactersAtScaleTwo_MatchesTheTableOfShapesExactly()
	{
		MinimapSurface surface = Create(1, new MinimapOptions { RenderCharacters = true, Scale = 2.0, MaxColumns = 4 });

		for (char character = '!'; character <= '~'; character++)
		{
			surface.InvalidateAll();
			RenderText(surface, character.ToString(), colors: null);

			ReadOnlySpan<byte> cell = MinimapGlyphCache.GetCell(character);

			for (int row = 0; row < 4; row++)
			{
				for (int column = 0; column < 2; column++)
					Assert.AreEqual(
						Tinted(cell[(row * 2) + column]),
						Pixel(surface, column, row),
						$"'{character}' at ({column}, {row}) loses nothing at a whole multiple."
					);
			}
		}
	}

	[TestMethod]
	public void Render_WithRenderCharactersAtAWholeMultipleOfTheTable_RepeatsEachPixelOfTheShape()
	{
		// A device scale of two at scale one gives the table cell itself, and at scale two it gives a cell of four pixels by eight.
		foreach ((double scale, double deviceScale, int repeat) in new[] { (1.0, 2.0, 1), (2.0, 2.0, 2) })
		{
			MinimapSurface surface = Create(1, new MinimapOptions { RenderCharacters = true, Scale = scale, MaxColumns = 4 }, deviceScale);

			RenderText(surface, "gH@", colors: null);

			for (int character = 0; character < 3; character++)
			{
				ReadOnlySpan<byte> cell = MinimapGlyphCache.GetCell("gH@"[character]);

				for (int row = 0; row < 4 * repeat; row++)
				{
					for (int column = 0; column < 2 * repeat; column++)
					{
						Assert.AreEqual(
							Tinted(cell[((row / repeat) * 2) + (column / repeat)]),
							Pixel(surface, (character * 2 * repeat) + column, row),
							$"{Describe(scale, deviceScale)}: ({column}, {row}) of character {character}."
						);
					}
				}
			}
		}
	}

	[TestMethod]
	public void Render_WithRenderCharactersBelowScaleTwo_ResamplesTheShapeIntoTheCellByCoverageOfArea()
	{
		MinimapSurface surface = Create(1, new MinimapOptions { RenderCharacters = true, MaxColumns = 4 });

		RenderText(surface, "#%", colors: null);

		Assert.AreEqual(4, surface.Width, "A cell is one pixel wide at scale one, with characters as without.");
		Assert.AreEqual(2, surface.Height, "A line is two rows at scale one, with characters as without.");

		byte[] table = MinimapGlyphCache.BuildTable(1, 2);

		for (int character = 0; character < 2; character++)
		{
			int shape = MinimapGlyphCache.GetShapeIndex("#%"[character]);

			for (int row = 0; row < 2; row++)
				Assert.AreEqual(Tinted(table[(shape * 2) + row]), Pixel(surface, character, row));
		}
	}

	[TestMethod]
	public void Render_WithAndWithoutRenderCharacters_GivesTheSameWidthAndLineHeightAtEveryScale()
	{
		foreach (double scale in s_scales)
		{
			foreach (double deviceScale in s_deviceScales)
			{
				MinimapSurface blocks = Create(7, new MinimapOptions { Scale = scale }, deviceScale);
				MinimapSurface characters = Create(7, new MinimapOptions { Scale = scale, RenderCharacters = true }, deviceScale);

				Assert.AreEqual(blocks.Width, characters.Width, Describe(scale, deviceScale));
				Assert.AreEqual(blocks.Height, characters.Height, Describe(scale, deviceScale));

				for (int line = 0; line <= 7; line++)
					Assert.AreEqual(blocks.GetRowTop(line), characters.GetRowTop(line), $"{Describe(scale, deviceScale)}: the top of line {line}.");
			}
		}
	}

	[TestMethod]
	public void Width_IsTheWidthInDipsTimesTheDeviceScaleRoundedToWholePixels()
	{
		foreach (double scale in s_scales)
		{
			foreach (double deviceScale in s_deviceScales)
			{
				foreach (bool characters in new[] { false, true })
				{
					var options = new MinimapOptions { Scale = scale, RenderCharacters = characters };
					MinimapSurface surface = Create(3, options, deviceScale);

					Assert.AreEqual(options.MaxColumns * scale, options.Width, "The width in device-independent pixels is the columns times the scale.");
					int expected = (int)Math.Round(options.MaxColumns * scale * deviceScale, MidpointRounding.AwayFromZero);

					Assert.AreEqual(expected, surface.Width, $"{Describe(scale, deviceScale)}, characters {characters}.");
				}
			}
		}
	}

	[TestMethod]
	public void Render_AtFractionalCells_GivesEveryColumnItsOwnSpanOfPixelsWithNoGapAndNoOverlap()
	{
		foreach (double scale in s_scales)
		{
			foreach (double deviceScale in s_deviceScales)
			{
				string situation = Describe(scale, deviceScale);
				MinimapSurface surface = Create(1, new MinimapOptions { Scale = scale, MaxColumns = 60 }, deviceScale);

				// Alternating colors tell the columns apart, so a column that spills into its neighbor shows.
				var colors = new FixedColors([
					[.. Enumerable.Range(0, 60).Select(index => new LineColorRun(new TextRange(index, 1), index % 2 == 0 ? s_red : s_blue))],
				]);

				RenderText(surface, new string('x', 60), colors);

				int end = surface.GetColumnLeft(60);

				Assert.AreEqual(0, surface.GetColumnLeft(0), situation);
				Assert.IsLessThanOrEqualTo(surface.Width, end, situation);

				// The edge is the floor of the column times the cell, not a rounded value, so a rounding edge fails here.
				for (int column = 0; column <= 60; column++)
					Assert.AreEqual((int)Math.Floor((column * scale * deviceScale) + 1e-6), surface.GetColumnLeft(column), $"{situation}: the edge of column {column}.");

				uint[] expected = new uint[surface.Width];

				for (int column = 0; column < 60; column++)
				{
					int left = surface.GetColumnLeft(column);
					int right = surface.GetColumnLeft(column + 1);

					if (scale * deviceScale >= 1.0)
						Assert.IsLessThan(right, left, $"{situation}: column {column} has pixels.");
					else
						Assert.IsLessThanOrEqualTo(right, left, $"{situation}: columns never go backwards.");

					// A cell narrower than a pixel takes the pixel that it starts in, so a later column paints over an earlier one there.
					for (int x = left; x < Math.Min(Math.Max(right, left + 1), surface.Width); x++)
						expected[x] = ToPixel(column % 2 == 0 ? s_red : s_blue);
				}

				for (int x = 0; x < surface.Width; x++)
					Assert.AreEqual(expected[x], Pixel(surface, x, 0), $"{situation}: pixel column {x}.");

				for (int x = 0; x < end; x++)
					Assert.AreNotEqual(0u, Pixel(surface, x, 0), $"{situation}: pixel column {x} is in a gap.");
			}
		}
	}

	[TestMethod]
	public void Render_AtCellsNarrowerThanAPixel_KeepsTheCharacterThatSharesItsPixelWithWhiteSpace()
	{
		foreach (double deviceScale in s_deviceScales)
		{
			string situation = Describe(0.5, deviceScale);
			MinimapSurface surface = Create(1, new MinimapOptions { Scale = 0.5, MaxColumns = 60 }, deviceScale);

			// A third of the columns are spaces, which paint nothing, so a space that follows a character in its pixel never erases it.
			string text = string.Concat(Enumerable.Range(0, 60).Select(index => index % 3 == 2 ? ' ' : 'x'));

			RenderText(surface, text, colors: null);

			bool[] expected = new bool[surface.Width];

			for (int column = 0; column < 60; column++)
			{
				if (text[column] == ' ')
					continue;

				int left = surface.GetColumnLeft(column);

				for (int x = left; x < Math.Min(Math.Max(surface.GetColumnLeft(column + 1), left + 1), surface.Width); x++)
					expected[x] = true;
			}

			for (int x = 0; x < surface.Width; x++)
				Assert.AreEqual(expected[x], Pixel(surface, x, 0) != 0u, $"{situation}: pixel column {x}.");

			Assert.IsGreaterThan(surface.Width / 2, expected.Count(painted => painted), $"{situation}: most pixel columns hold a character.");
		}
	}

	[TestMethod]
	public void Render_AtFractionalLines_TilesTheRowsAndKeepsTheGapOfOneDevicePixel()
	{
		foreach (double scale in s_scales)
		{
			foreach (double deviceScale in s_deviceScales)
			{
				string situation = Describe(scale, deviceScale);
				MinimapSurface surface = Create(12, new MinimapOptions { Scale = scale }, deviceScale);

				RenderText(surface, string.Join('\n', Enumerable.Repeat("x", 12)), colors: null);

				double slot = 2 * scale * deviceScale;

				Assert.AreEqual(0, surface.GetRowTop(0), situation);
				Assert.AreEqual((int)Math.Floor(12 * slot), surface.GetRowTop(12), $"{situation}: the bottom of the last line.");
				Assert.AreEqual((int)Math.Ceiling((12 * slot) - 1e-6), surface.Height, $"{situation}: the slots of the window, rounded up.");

				for (int line = 0; line < 12; line++)
				{
					int top = surface.GetRowTop(line);
					int rows = surface.GetRowTop(line + 1) - top;

					Assert.IsGreaterThan(0, rows, $"{situation}: line {line} has rows.");

					int blockRows = Math.Max(1, rows - 1);

					for (int row = 0; row < blockRows; row++)
						Assert.AreNotEqual(0u, Pixel(surface, 0, top + row), $"{situation}: row {row} of line {line}.");

					if (rows > 1)
						Assert.AreEqual(0u, Pixel(surface, 0, top + rows - 1), $"{situation}: the gap below line {line} is one device pixel.");
				}
			}
		}
	}

	[TestMethod]
	public void GetLineIndexAt_ForAPointInALine_FindsThatLineOfTheDocumentAtEveryScale()
	{
		foreach (double scale in s_scales)
		{
			foreach (double deviceScale in s_deviceScales)
			{
				foreach (int firstLine in new[] { 0, 7, 1001 })
				{
					string situation = $"{Describe(scale, deviceScale)}, first line {firstLine}";
					var options = new MinimapOptions { Scale = scale };
					MinimapSurface surface = Create(40, options, deviceScale);

					surface.ScrollTo(firstLine);

					for (int line = 0; line < 40; line++)
					{
						int top = surface.GetRowTop(line);
						int last = surface.GetRowTop(line + 1) - 1;

						Assert.AreEqual(firstLine + line, surface.GetLineIndexAt(top / deviceScale), $"{situation}: the top of line {line}.");
						Assert.AreEqual(firstLine + line, surface.GetLineIndexAt((top + 0.5) / deviceScale), $"{situation}: the middle of the first row of line {line}.");
						Assert.AreEqual(firstLine + line, surface.GetLineIndexAt((last + 0.5) / deviceScale), $"{situation}: the last row of line {line}.");
					}
				}
			}
		}
	}

	[TestMethod]
	public void GetLineIndexAt_InAProportionalWindow_MapsARowThroughTheEdgesOfTheDocument()
	{
		// A slot is 2.5 rows at scale one on a device scale of one and a quarter. The expected edges are computed here from the document line, so
		// a window that measures from its own top gives other lines.
		var options = new MinimapOptions { Scale = 1.0 };
		MinimapSurface surface = Create(20, options, deviceScale: 1.25);

		surface.ScrollTo(3);

		for (int row = 0; row < surface.GetRowTop(20); row++)
		{
			double absoluteRow = row + Math.Floor(3 * 2.5);
			int expected = 0;

			while (Math.Floor((expected + 1) * 2.5) <= absoluteRow)
				expected++;

			Assert.AreEqual(expected, surface.GetLineIndexAt((row + 0.5) / 1.25), $"The middle of row {row}.");
		}
	}

	[TestMethod]
	public void GetLineIndexAt_UnderFillAndFit_MapsASlotToTheFirstLineOfItsGroup()
	{
		MinimapSurface fill = Create(4);

		fill.SetLayout(lineStep: 1, lineStretch: 3);

		Assert.AreEqual(0, fill.GetLineIndexAt(5.0), "The empty rest of a slot belongs to its line.");
		Assert.AreEqual(1, fill.GetLineIndexAt(6.0));
		Assert.AreEqual(3, fill.GetLineIndexAt(23.0));

		MinimapSurface fit = Create(5);

		fit.SetLayout(lineStep: 4, lineStretch: 1);

		Assert.AreEqual(0, fit.GetLineIndexAt(1.0), "The first window line shows the first line of its group.");
		Assert.AreEqual(4, fit.GetLineIndexAt(2.0));
		Assert.AreEqual(8, fit.GetLineIndexAt(5.0));
		Assert.AreEqual(16, fit.GetLineIndexAt(500.0), "A point below the surface is on the first line of the last group.");
	}

	[TestMethod]
	public void GetLineIndexAt_OutsideTheSurfaceOrWithoutLines_ClampsToTheEndsOfTheWindow()
	{
		MinimapSurface surface = Create(5);

		surface.ScrollTo(7);

		Assert.AreEqual(7, surface.GetLineIndexAt(-4.0));
		Assert.AreEqual(7, surface.GetLineIndexAt(double.NaN));
		Assert.AreEqual(11, surface.GetLineIndexAt(10.0));
		Assert.AreEqual(11, surface.GetLineIndexAt(1000.0));
		Assert.AreEqual(0, Create(0).GetLineIndexAt(3.0));
	}

	[TestMethod]
	public void SetDeviceScale_Changed_ResizesTheSurfaceAndMarksEveryRow()
	{
		MinimapSurface surface = Create(10);

		RenderText(surface, string.Join('\n', Enumerable.Repeat("abc", 10)), colors: null);
		surface.TakeDirtyRows();

		Assert.AreEqual(120, surface.Width);
		Assert.AreEqual(20, surface.Height);

		surface.SetDeviceScale(1.5);

		Assert.AreEqual(1.5, surface.DeviceScale);
		Assert.AreEqual(180, surface.Width);
		Assert.AreEqual(30, surface.Height);
		Assert.AreEqual((0, 30), surface.TakeDirtyRows(), "A change of the device scale moves every pixel.");

		int painted = surface.PaintedLineCount;

		RenderText(surface, string.Join('\n', Enumerable.Repeat("abc", 10)), colors: null);

		Assert.AreEqual(painted + 10, surface.PaintedLineCount, "Every line paints again.");
		Assert.AreNotEqual(0u, Pixel(surface, 3, 0));
		Assert.AreEqual(0u, Pixel(surface, 4, 0), "A cell is a pixel and a half, so the third character takes the pixel from three up to floor(4.5).");
	}

	[TestMethod]
	public void SetDeviceScale_ToTheSameValue_ChangesNothing()
	{
		MinimapSurface surface = Create(3);

		surface.TakeDirtyRows();
		surface.SetDeviceScale(1.0);

		Assert.IsNull(surface.TakeDirtyRows());
	}

	[TestMethod]
	public void SetDeviceScale_NotAFiniteNumberAboveZero_Throws()
	{
		MinimapSurface surface = Create(1);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.SetDeviceScale(0.0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.SetDeviceScale(-1.0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.SetDeviceScale(double.NaN));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.SetDeviceScale(double.PositiveInfinity));
	}

	[TestMethod]
	public void Render_AtADeviceScaleBelowOne_LeavesNoStaleRowAfterAnEdit()
	{
		foreach (double scale in new[] { 0.5, 1.0 })
		{
			foreach (bool characters in new[] { false, true })
			{
				var options = new MinimapOptions { Scale = scale, MaxColumns = 40, RenderCharacters = characters };
				string[] lines = [.. Enumerable.Range(0, 14).Select(index => new string('x', 3 + ((index * 7) % 11)))];

				MinimapSurface surface = Create(14, options, deviceScale: 0.75);

				surface.Render(14, index => lines[index], colors: null);

				// A line is never shorter than one pixel row, so at 0.75 no two lines share a row, and a long line that replaces a short one
				// next to a short one cannot spill onto the row of its neighbor.
				for (int edited = 0; edited < 14; edited++)
				{
					lines[edited] = new string('y', 30);

					surface.InvalidateLines(edited, edited);
					surface.Render(14, index => lines[index], colors: null);

					MinimapSurface fresh = Create(14, options, deviceScale: 0.75);

					fresh.Render(14, index => lines[index], colors: null);

					Assert.AreEqual(fresh.Height, surface.Height);
					Assert.AreSequenceEqual(Rows(fresh, 0, fresh.Height), Rows(surface, 0, surface.Height), $"Scale {scale}, characters {characters}, edited line {edited}.");
				}

				for (int line = 0; line < 14; line++)
					Assert.IsGreaterThan(0, surface.GetRowTop(line + 1) - surface.GetRowTop(line), $"Scale {scale}: line {line} has a row of its own.");
			}
		}
	}

	[TestMethod]
	public void Render_WithCharactersAtAFractionalCell_PaintsEachCellFromTheTableOfItsOwnSize()
	{
		// A cell is 1.5625 pixels wide and a line 3.125 tall, so a cell is one of two widths and a line one of two heights, and the surface keeps
		// the table of each of the four sizes.
		var options = new MinimapOptions { Scale = 1.25, MaxColumns = 24, RenderCharacters = true };
		MinimapSurface surface = Create(9, options, deviceScale: 1.25);
		string[] lines = [.. Enumerable.Range(0, 9).Select(line => string.Concat(Enumerable.Range(0, 24).Select(column => "x#%@i&Wm"[(column + line) % 8])))];

		surface.Render(9, index => lines[index], colors: null);

		var sizes = new HashSet<(int, int)>();

		for (int line = 0; line < 9; line++)
		{
			int top = surface.GetRowTop(line);
			int rows = surface.GetRowTop(line + 1) - top;

			for (int column = 0; column < 24; column++)
			{
				int left = surface.GetColumnLeft(column);
				int width = surface.GetColumnLeft(column + 1) - left;
				byte[] table = MinimapGlyphCache.BuildTable(width, rows);
				int shape = MinimapGlyphCache.GetShapeIndex(lines[line][column]);

				sizes.Add((width, rows));

				for (int row = 0; row < rows; row++)
				{
					for (int x = 0; x < width; x++)
						Assert.AreEqual(Tinted(table[(((shape * rows) + row) * width) + x]), Pixel(surface, left + x, top + row), $"Line {line}, column {column}, pixel {x}, row {row}.");
				}
			}
		}

		Assert.HasCount(4, sizes, "Two widths and two heights give four sizes of cell, which the surface tells apart.");
	}

	[TestMethod]
	public void SetDeviceScale_AfterAPaint_GivesTheRowsOfASurfaceThatPaintedAtThatScaleFromTheStart()
	{
		foreach (bool characters in new[] { false, true })
		{
			var options = new MinimapOptions { Scale = 1.25, MaxColumns = 30, RenderCharacters = characters };
			string text = string.Join('\n', Enumerable.Range(0, 20).Select(index => new string('a', 5 + (index * 2)) + " b(c)"));

			MinimapSurface changed = Create(15, options);
			MinimapSurface fresh = Create(15, options, deviceScale: 1.25);

			RenderText(changed, text, colors: null);
			changed.SetDeviceScale(1.25);
			RenderText(changed, text, colors: null);
			RenderText(fresh, text, colors: null);

			Assert.AreEqual(fresh.Width, changed.Width);
			Assert.AreEqual(fresh.Height, changed.Height);
			Assert.AreSequenceEqual(Rows(fresh, 0, fresh.Height), Rows(changed, 0, changed.Height), $"Characters {characters}.");
		}
	}

	[TestMethod]
	public void ScrollTo_AtAFractionalPitch_GivesTheRowsOfASurfaceThatPaintedAtTheNewFirstLine()
	{
		string text = string.Join('\n', Enumerable.Range(0, 80).Select(index => new string('a', 3 + (index % 17)) + " x(y);"));

		foreach (bool characters in new[] { false, true })
		{
			foreach ((int from, int to) in new[] { (0, 1), (0, 2), (0, 8), (10, 9), (10, 6), (10, 2), (5, 30) })
			{
				var options = new MinimapOptions { Scale = 1.25, MaxColumns = 40, RenderCharacters = characters };
				MinimapSurface scrolled = Create(20, options, deviceScale: 1.25);
				MinimapSurface fresh = Create(20, options, deviceScale: 1.25);

				scrolled.ScrollTo(from);
				RenderText(scrolled, text, colors: null);
				scrolled.ScrollTo(to);
				RenderText(scrolled, text, colors: null);

				fresh.ScrollTo(to);
				RenderText(fresh, text, colors: null);

				Assert.AreSequenceEqual(Rows(fresh, 0, fresh.Height), Rows(scrolled, 0, scrolled.Height), $"Characters {characters}, from {from} to {to}.");
			}
		}
	}

	[TestMethod]
	public void ScrollTo_ByAWholePeriodOfAFractionalPitch_PaintsOnlyTheNewLines()
	{
		// A line is 3.125 pixels at scale 1.25 on a device scale of one and a quarter, so the heights of the lines repeat every eight lines.
		var options = new MinimapOptions { Scale = 1.25, MaxColumns = 10 };
		MinimapSurface surface = Create(20, options, deviceScale: 1.25);
		string text = string.Join('\n', Enumerable.Repeat("abc", 80));

		RenderText(surface, text, colors: null);
		surface.ScrollTo(8);
		RenderText(surface, text, colors: null);

		Assert.AreEqual(28, surface.PaintedLineCount, "The twenty lines of the window and the eight that came in; the twelve that stayed keep their rows.");
	}

	[TestMethod]
	[DataRow(1.0, 1.0, 1)]
	[DataRow(1.0, 1.0, 3)]
	[DataRow(1.0, 1.25, 1)]
	[DataRow(1.0, 1.25, 3)]
	[DataRow(1.0, 1.25, -1)]
	[DataRow(1.0, 1.25, -3)]
	[DataRow(1.25, 1.25, 1)]
	[DataRow(1.25, 1.25, 3)]
	public void ScrollTo_ByFewLines_PaintsOnlyTheNewLinesAndKeepsThePixelHeightOfTheKeptOnes(double scale, double deviceScale, int lines)
	{
		var options = new MinimapOptions { Scale = scale, MaxColumns = 10 };
		MinimapSurface surface = Create(20, options, deviceScale);
		string text = string.Join('\n', Enumerable.Repeat("abc", 80));

		surface.ScrollTo(30);
		RenderText(surface, text, colors: null);

		int height = surface.Height;
		int painted = surface.PaintedLineCount;
		int[] heightsBefore = [.. Enumerable.Range(0, 20).Select(line => surface.GetRowTop(line + 1) - surface.GetRowTop(line))];

		surface.ScrollTo(30 + lines);
		RenderText(surface, text, colors: null);

		Assert.AreEqual(height, surface.Height, "The surface keeps its height wherever the window stands.");
		Assert.AreEqual(painted + Math.Abs(lines), surface.PaintedLineCount, "Only the lines that come in paint, at a fractional pitch too.");

		for (int line = 0; line < 20; line++)
		{
			int documentLine = 30 + lines + line;

			if (documentLine < 30 || documentLine >= 50)
				continue;

			Assert.AreEqual(heightsBefore[documentLine - 30], surface.GetRowTop(line + 1) - surface.GetRowTop(line), $"Document line {documentLine} keeps its height.");
		}
	}

	[TestMethod]
	public void ScrollTo_AtAFractionalPitch_PutsEveryLineAtItsEdgeInTheDocument()
	{
		// Slots of 2.5 rows: the top of line j is floor(j * 2.5), measured from the top of the first line of the window.
		var options = new MinimapOptions { Scale = 1.0 };
		MinimapSurface surface = Create(10, options, deviceScale: 1.25);

		foreach (int firstLine in new[] { 0, 1, 2, 5, 1001 })
		{
			surface.ScrollTo(firstLine);

			for (int line = 0; line <= 10; line++)
			{
				int expected = (int)Math.Floor((firstLine + line) * 2.5) - (int)Math.Floor(firstLine * 2.5);

				Assert.AreEqual(expected, surface.GetRowTop(line), $"First line {firstLine}, window line {line}.");
			}

			Assert.AreEqual(25, surface.Height, "Ten slots of 2.5 rows are a whole number of rows, so no first line pushes the bottom edge past them.");
		}
	}

	[TestMethod]
	public void Height_AtAnyFirstLine_HoldsTheBottomEdgeOfTheWindowAndNeverMoves()
	{
		foreach (double scale in s_scales)
		{
			foreach (double deviceScale in s_deviceScales)
			{
				foreach (int lines in new[] { 1, 7, 11, 40 })
				{
					MinimapSurface surface = Create(lines, new MinimapOptions { Scale = scale }, deviceScale);
					int height = surface.Height;

					for (int firstLine = 0; firstLine < 60; firstLine++)
					{
						surface.ScrollTo(firstLine);

						Assert.AreEqual(height, surface.Height, $"{Describe(scale, deviceScale)}, {lines} lines, first line {firstLine}.");
						Assert.IsLessThanOrEqualTo(height, surface.GetRowTop(lines), $"{Describe(scale, deviceScale)}, {lines} lines, first line {firstLine}: the bottom edge.");
					}
				}
			}
		}
	}

	[TestMethod]
	[DataRow(0.5, 1.1, 50, 55)]
	[DataRow(0.5, 1.1, 110, 121)]
	[DataRow(1.1, 1.0, 5, 11)]
	[DataRow(1.0, 1.25, 11, 28)]
	public void Height_WhenTheSlotsAddUpToAWholeNumberInExactArithmetic_HasNoSpareRow(double scale, double deviceScale, int lines, int expected)
	{
		// The product of the slot and the lines comes out a hair above the whole number in doubles for the first rows, and the edges ignore
		// that hair, so the height must too, or the bitmap is a row taller than the ruler.
		MinimapSurface surface = Create(lines, new MinimapOptions { Scale = scale }, deviceScale);

		Assert.AreEqual(expected, surface.Height);

		for (int firstLine = 0; firstLine < 40; firstLine++)
		{
			surface.ScrollTo(firstLine);

			Assert.IsLessThanOrEqualTo(surface.Height, surface.GetRowTop(lines), $"First line {firstLine}: the bottom edge.");
		}
	}

	[TestMethod]
	public void GetLineIndexAt_UnderAFillStretchAtAFractionalDeviceScale_MapsEveryRowThroughTheEdgesOfTheDocument()
	{
		// A slot is three lines of 2.5 rows, 7.5 rows, and the edges of the slots in the document are floor(j * 7.5).
		foreach (int firstLine in new[] { 0, 1, 2, 5 })
		{
			MinimapSurface surface = Create(4, deviceScale: 1.25);

			surface.SetLayout(lineStep: 1, lineStretch: 3);
			surface.ScrollTo(firstLine);

			Assert.AreEqual(30, surface.Height);

			for (int row = 0; row < surface.Height; row++)
			{
				double absoluteRow = row + Math.Floor(firstLine * 7.5);
				int expected = 0;

				while (Math.Floor((expected + 1) * 7.5) <= absoluteRow)
					expected++;

				Assert.AreEqual(expected, surface.GetLineIndexAt((row + 0.5) / 1.25), $"First line {firstLine}, row {row}.");
			}
		}
	}

	[TestMethod]
	public void ScrollTo_AtAFractionalPitch_LeavesTheRowBelowTheLastLineEmpty()
	{
		// A bar paints every row of its line in characters mode, the last row of a three row line included.
		var options = new MinimapOptions { Scale = 1.0, MaxColumns = 10, RenderCharacters = true };
		MinimapSurface surface = Create(11, options, deviceScale: 1.25);
		string text = string.Join('\n', Enumerable.Repeat("||||||||", 40));

		// Eleven slots of 2.5 rows are 27.5 rows: first line 1 puts the bottom edge of the window at row 28, the spare row, and first line 2 at row 27.
		surface.ScrollTo(1);
		RenderText(surface, text, colors: null);

		Assert.AreEqual(28, surface.GetRowTop(11));

		surface.ScrollTo(2);
		RenderText(surface, text, colors: null);

		int bottom = surface.GetRowTop(11);

		Assert.AreEqual(27, bottom);
		Assert.AreEqual(28, surface.Height);

		for (int row = bottom; row < surface.Height; row++)
		{
			for (int column = 0; column < surface.Width; column++)
				Assert.AreEqual(0u, Pixel(surface, column, row), $"Row {row}, column {column}.");
		}
	}

	[TestMethod]
	[DataRow(1.0)]
	[DataRow(1.25)]
	public void ScrollTo_AfterEveryStepOfAWalk_GivesTheRowsOfASurfaceThatPaintedAtThatLine(double scale)
	{
		string text = string.Join('\n', Enumerable.Range(0, 60).Select(index => new string('a', 2 + (index % 9)) + " x"));
		var options = new MinimapOptions { Scale = scale, MaxColumns = 20 };
		MinimapSurface walked = Create(12, options, deviceScale: 1.25);

		walked.ScrollTo(15);
		RenderText(walked, text, colors: null);

		foreach (int step in new[] { 1, 1, 3, 3, -1, 2, -3, -3, 1, 5, -2, -7, 1 })
		{
			walked.ScrollTo(walked.FirstLineIndex + step);
			RenderText(walked, text, colors: null);

			MinimapSurface fresh = Create(12, options, deviceScale: 1.25);

			fresh.ScrollTo(walked.FirstLineIndex);
			RenderText(fresh, text, colors: null);

			Assert.AreSequenceEqual(Rows(fresh, 0, fresh.Height), Rows(walked, 0, walked.Height), $"At line {walked.FirstLineIndex}.");
		}
	}

	[TestMethod]
	public void SetLayout_WithAScaleAndAStretch_MultipliesTheHeightOfTheSlot()
	{
		MinimapSurface surface = Create(2, new MinimapOptions { Scale = 2 });

		surface.SetLayout(lineStep: 1, lineStretch: 3);

		Assert.AreEqual(24, surface.Height, "A slot is three lines of four rows.");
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
