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
	public void GetCell_PutsTheTailOfADescenderInTheLastRowAndAPeriodBelowTheFirstTwoRows()
	{
		ReadOnlySpan<byte> g = MinimapGlyphCache.GetCell('g');
		ReadOnlySpan<byte> period = MinimapGlyphCache.GetCell('.');

		Assert.IsGreaterThan((byte)0, g[6] + g[7], "The tail of the g reaches the last row.");
		Assert.IsTrue(period[..4].ToArray().All(coverage => coverage == 0), "A period sits below the first two rows.");
		Assert.IsGreaterThan(0, period[6] + period[7]);
	}

	[TestMethod]
	public void GetCell_OfACharacterOutsideAscii_IsTheNumberSign()
	{
		Assert.IsTrue(MinimapGlyphCache.GetCell('\u00E9').SequenceEqual(MinimapGlyphCache.GetCell('#')));
		Assert.IsTrue(MinimapGlyphCache.GetCell('\u3042').SequenceEqual(MinimapGlyphCache.GetCell('#')));
		Assert.IsTrue(MinimapGlyphCache.GetCell('\u0001').SequenceEqual(MinimapGlyphCache.GetCell('#')));
	}
}
