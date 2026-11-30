namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>Covers the pixel conversions that the format packages share.</summary>
[TestClass]
public sealed class PixelOperationsTests
{
	[TestMethod]
	public void SwapRedBlue_FourByteGroups_SwapsTheFirstAndTheThirdByteOfEach()
	{
		byte[] destination = new byte[8];

		PixelOperations.SwapRedBlue([1, 2, 3, 4, 5, 6, 7, 8], destination);

		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 4, 7, 6, 5, 8 }, destination);
	}

	[TestMethod]
	public void SwapRedBlue_TheSourceAsTheDestination_ConvertsInPlace()
	{
		byte[] pixels = [1, 2, 3, 4, 5, 6, 7, 8];

		PixelOperations.SwapRedBlue(pixels, pixels);

		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 4, 7, 6, 5, 8 }, pixels);
	}

	[TestMethod]
	public void SwapRedBlue_AGroupThatIsNoWholePixel_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => PixelOperations.SwapRedBlue(new byte[5], new byte[8]));

	[TestMethod]
	public void SwapRedBlue_ADestinationThatIsTooShort_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => PixelOperations.SwapRedBlue(new byte[8], new byte[7]));

	[TestMethod]
	public void ExpandRgb_ThreeByteGroups_AppendsAnOpaqueAlpha()
	{
		byte[] destination = new byte[8];

		PixelOperations.ExpandRgb([10, 20, 30, 40, 50, 60], destination);

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, destination);
	}

	[TestMethod]
	public void ExpandBgr_ThreeByteGroups_SwapsTheOuterBytesAndAppendsAnOpaqueAlpha()
	{
		byte[] destination = new byte[8];

		PixelOperations.ExpandBgr([10, 20, 30, 40, 50, 60], destination);

		Assert.AreSequenceEqual(new byte[] { 30, 20, 10, 255, 60, 50, 40, 255 }, destination);
	}

	[TestMethod]
	public void ExpandRgb_AGroupThatIsNoWholePixel_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => PixelOperations.ExpandRgb(new byte[4], new byte[8]));

	[TestMethod]
	public void ExpandBgr_ADestinationThatIsTooShort_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => PixelOperations.ExpandBgr(new byte[6], new byte[7]));

	[TestMethod]
	public void ExpandPalette_Indices_ReplacesEachByItsPaletteColor()
	{
		byte[] palette = [1, 2, 3, 255, 4, 5, 6, 128, 7, 8, 9, 0];
		byte[] destination = new byte[12];

		PixelOperations.ExpandPalette([2, 0, 1], palette, destination);

		Assert.AreSequenceEqual(new byte[] { 7, 8, 9, 0, 1, 2, 3, 255, 4, 5, 6, 128 }, destination);
	}

	[TestMethod]
	public void ExpandPalette_AnIndexPastThePalette_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => PixelOperations.ExpandPalette([0, 3], new byte[12], new byte[8]));

	[TestMethod]
	public void ExpandPalette_AnIndexOfTheLastEntry_IsRead()
	{
		byte[] destination = new byte[4];

		PixelOperations.ExpandPalette([1], [0, 0, 0, 0, 9, 8, 7, 6], destination);

		Assert.AreSequenceEqual(new byte[] { 9, 8, 7, 6 }, destination);
	}

	[TestMethod]
	public void ExpandPalette_APaletteThatIsNoWholeNumberOfEntries_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => PixelOperations.ExpandPalette([0], new byte[5], new byte[4]));

	[TestMethod]
	public void ExpandPalette_ADestinationThatIsTooShort_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => PixelOperations.ExpandPalette([0, 0], new byte[4], new byte[7]));

	[TestMethod]
	public void IsOpaque_EveryAlphaIs255_ReturnsTrue() => Assert.IsTrue(PixelOperations.IsOpaque([1, 2, 3, 255, 4, 5, 6, 255]));

	[TestMethod]
	public void IsOpaque_OneAlphaBelow255_ReturnsFalse() => Assert.IsFalse(PixelOperations.IsOpaque([1, 2, 3, 255, 4, 5, 6, 254]));

	[TestMethod]
	public void IsOpaque_NoPixel_ReturnsTrue() => Assert.IsTrue(PixelOperations.IsOpaque([]));
}
