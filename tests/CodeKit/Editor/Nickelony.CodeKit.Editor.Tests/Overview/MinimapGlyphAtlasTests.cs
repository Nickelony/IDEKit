namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MinimapGlyphAtlasTests
{
	[TestMethod]
	public void GetCell_OfEveryPrintableAsciiCharacterExceptTheSpace_CoversAtLeastOnePixel()
	{
		for (char character = '!'; character <= '~'; character++)
			Assert.IsTrue(MinimapGlyphAtlas.GetCell(character).ToArray().Any(coverage => coverage > 0), $"'{character}' has no coverage.");
	}

	[TestMethod]
	public void GetCell_OfTheSpace_IsEmpty() => Assert.IsTrue(MinimapGlyphAtlas.GetCell(' ').ToArray().All(coverage => coverage == 0));

	[TestMethod]
	public void GetCell_ReturnsTwoColumnsByFourRowsAndTellsSimilarShapesApart()
	{
		Assert.AreEqual(8, MinimapGlyphAtlas.GetCell('a').Length);
		Assert.IsFalse(MinimapGlyphAtlas.GetCell('l').SequenceEqual(MinimapGlyphAtlas.GetCell('m')));
		Assert.IsFalse(MinimapGlyphAtlas.GetCell('.').SequenceEqual(MinimapGlyphAtlas.GetCell('#')));
	}

	[TestMethod]
	public void GetCell_PutsTheTailOfADescenderInTheLastRowAndAPeriodBelowTheFirstTwoRows()
	{
		ReadOnlySpan<byte> g = MinimapGlyphAtlas.GetCell('g');
		ReadOnlySpan<byte> period = MinimapGlyphAtlas.GetCell('.');

		Assert.IsGreaterThan((byte)0, g[6] + g[7], "The tail of the g reaches the last row.");
		Assert.IsTrue(period[..4].ToArray().All(coverage => coverage == 0), "A period sits below the first two rows.");
		Assert.IsGreaterThan(0, period[6] + period[7]);
	}

	[TestMethod]
	public void GetCell_OfACharacterOutsideAscii_IsTheNumberSign()
	{
		Assert.IsTrue(MinimapGlyphAtlas.GetCell('\u00E9').SequenceEqual(MinimapGlyphAtlas.GetCell('#')));
		Assert.IsTrue(MinimapGlyphAtlas.GetCell('\u3042').SequenceEqual(MinimapGlyphAtlas.GetCell('#')));
		Assert.IsTrue(MinimapGlyphAtlas.GetCell('\u0001').SequenceEqual(MinimapGlyphAtlas.GetCell('#')));
	}
}
