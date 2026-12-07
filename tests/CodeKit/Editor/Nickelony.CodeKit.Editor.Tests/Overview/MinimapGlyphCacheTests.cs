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
}
