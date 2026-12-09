namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MinimapGlyphCacheTests
{
	[TestMethod]
	public void GetCell_OfEveryPrintableAsciiCharacterExceptTheSpace_CoversAtLeastOnePixel()
	{
		for (char character = '!'; character <= '~'; character++)
			Assert.IsTrue(MinimapGlyphCache.GetCell(character).ToArray().Any(coverage => coverage > 0), $"'{character}' has no coverage.");
	}

	[TestMethod]
	public void GetCell_OfTheSpace_IsEmpty() => Assert.IsTrue(MinimapGlyphCache.GetCell(' ').ToArray().All(coverage => coverage == 0));

	[TestMethod]
	public void GetCell_ReturnsTwoColumnsByFourRowsAndTellsSimilarShapesApart()
	{
		Assert.AreEqual(8, MinimapGlyphCache.GetCell('a').Length);
		Assert.IsFalse(MinimapGlyphCache.GetCell('l').SequenceEqual(MinimapGlyphCache.GetCell('m')));
		Assert.IsFalse(MinimapGlyphCache.GetCell('.').SequenceEqual(MinimapGlyphCache.GetCell('#')));
	}

	[TestMethod]
	public void GetCell_PutsTheTailOfADescenderInTheLastRowAndAPeriodOnTheBaseline()
	{
		ReadOnlySpan<byte> g = MinimapGlyphCache.GetCell('g');
		ReadOnlySpan<byte> period = MinimapGlyphCache.GetCell('.');

		Assert.IsGreaterThan((byte)0, g[6] + g[7], "The tail of the g reaches the last row.");
		Assert.IsTrue(period[..4].ToArray().All(coverage => coverage == 0), "A period sits below the first two rows.");
		Assert.IsGreaterThan(0, period[4] + period[5], "A period is a dot on the baseline row.");
		Assert.AreEqual(0, period[6] + period[7], "A period has no tail.");
	}

	[TestMethod]
	public void GetCell_GivesEveryPrintableAsciiCharacterItsOwnShape()
	{
		var shapes = new HashSet<string>();

		for (char character = '!'; character <= '~'; character++)
			Assert.IsTrue(shapes.Add(Convert.ToHexString(MinimapGlyphCache.GetCell(character))), $"'{character}' repeats the shape of another character.");
	}

	[TestMethod]
	public void GetCell_KeepsTheLastRowEmptyForCapitalsDigitsAndLettersWithoutATail_SoTwoLinesNeverTouch()
	{
		foreach (char character in "ABCDEFGHIJKLMNOPRSTUVWXYZ0123456789abcdefhiklmnorstuvwxz")
			Assert.AreEqual(0, MinimapGlyphCache.GetCell(character)[6] + MinimapGlyphCache.GetCell(character)[7], $"'{character}' has no row below the baseline.");

		foreach (char character in "gjpqy")
			Assert.IsGreaterThan(0, MinimapGlyphCache.GetCell(character)[6] + MinimapGlyphCache.GetCell(character)[7], $"'{character}' has a tail.");
	}

	[TestMethod]
	public void GetCell_ReachesTheTopRowForCapitalsAndAscendersAndNotForLettersOfTheHeightOfX()
	{
		foreach (char character in "ABCDEFGHIJKLMNOPQRSTUVWXYZbdfhklt")
			Assert.IsGreaterThan(0, MinimapGlyphCache.GetCell(character)[0] + MinimapGlyphCache.GetCell(character)[1], $"'{character}' reaches the top row.");

		foreach (char character in "acegmnoprsuvwxyz")
			Assert.AreEqual(0, MinimapGlyphCache.GetCell(character)[0] + MinimapGlyphCache.GetCell(character)[1], $"'{character}' stays below the top row.");
	}

	[TestMethod]
	public void GetCell_OfACharacterOutsideAscii_IsTheNumberSign()
	{
		Assert.IsTrue(MinimapGlyphCache.GetCell('\u00E9').SequenceEqual(MinimapGlyphCache.GetCell('#')));
		Assert.IsTrue(MinimapGlyphCache.GetCell('\u3042').SequenceEqual(MinimapGlyphCache.GetCell('#')));
		Assert.IsTrue(MinimapGlyphCache.GetCell('\u0001').SequenceEqual(MinimapGlyphCache.GetCell('#')));
	}

	[TestMethod]
	public void BuildTable_OfTheTableCell_RepeatsEveryShape()
	{
		byte[] table = MinimapGlyphCache.BuildTable(2, 4);

		Assert.AreEqual(MinimapGlyphCache.ShapeCount * 8, table.Length);

		for (char character = ' '; character <= '~'; character++)
			Assert.IsTrue(
				table.AsSpan(MinimapGlyphCache.GetShapeIndex(character) * 8, 8).SequenceEqual(MinimapGlyphCache.GetCell(character)),
				$"'{character}' changes."
			);
	}

	[TestMethod]
	[DataRow(4, 8)]
	[DataRow(6, 12)]
	[DataRow(2, 8)]
	public void BuildTable_AtAWholeMultiple_RepeatsEachPixelOfTheShape(int width, int height)
	{
		byte[] table = MinimapGlyphCache.BuildTable(width, height);

		for (char character = '!'; character <= '~'; character++)
		{
			ReadOnlySpan<byte> cell = MinimapGlyphCache.GetCell(character);
			int shape = MinimapGlyphCache.GetShapeIndex(character) * width * height;

			for (int row = 0; row < height; row++)
			{
				for (int column = 0; column < width; column++)
				{
					int sourceColumn = column * 2 / width;
					int sourceRow = row * 4 / height;

					Assert.AreEqual(cell[(sourceRow * 2) + sourceColumn], table[shape + (row * width) + column], $"'{character}' at ({column}, {row}).");
				}
			}
		}
	}

	[TestMethod]
	public void BuildTable_BelowTheTableCell_AveragesTheAreaThatEachPixelCovers()
	{
		// The number sign is the levels 6 9 / 9 9 / 6 9 / 0 0, which are 170 and 255 as coverage, so a pixel of two columns by two rows averages
		// four of them.
		byte[] table = MinimapGlyphCache.BuildTable(1, 2);
		int shape = MinimapGlyphCache.GetShapeIndex('#') * 2;

		Assert.AreEqual((170 + 255 + 255 + 255 + 2) / 4, table[shape]);
		Assert.AreEqual((170 + 255 + 0 + 0 + 2) / 4, table[shape + 1]);
	}

	[TestMethod]
	[DataRow(1, 2)]
	[DataRow(1, 3)]
	[DataRow(3, 6)]
	[DataRow(3, 5)]
	[DataRow(5, 3)]
	[DataRow(7, 9)]
	[DataRow(9, 13)]
	public void BuildTable_AtAnySize_KeepsTheCoverageOfEveryShape(int width, int height)
	{
		byte[] table = MinimapGlyphCache.BuildTable(width, height);

		for (char character = '!'; character <= '~'; character++)
		{
			double source = 0.0;

			foreach (byte coverage in MinimapGlyphCache.GetCell(character))
				source += coverage;

			double resampled = 0.0;
			int shape = MinimapGlyphCache.GetShapeIndex(character) * width * height;

			for (int index = 0; index < width * height; index++)
				resampled += table[shape + index];

			// A pixel of the new cell covers 8 / (width * height) pixels of the table cell, and each rounds by at most a half.
			double covered = resampled * 8.0 / (width * height);

			Assert.AreEqual(source, covered, 4.5, $"'{character}' at {width} by {height}.");
		}
	}

	[TestMethod]
	public void BuildTable_OfASizeBelowOnePixel_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MinimapGlyphCache.BuildTable(0, 2));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MinimapGlyphCache.BuildTable(2, 0));
	}
}
