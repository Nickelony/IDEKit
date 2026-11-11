namespace Nickelony.Toolkit.ExecutableIcons.Tests;

/// <summary>Covers the construction rules of an icon and the choice of the image to show at a size.</summary>
[TestClass]
public sealed class IconImageSetTests
{
	private static IconImageSet Sizes(params int[] sizes) => new(sizes.Select(size => PeImageTestHelpers.Square(size, (byte)size)));

	[TestMethod]
	[DataRow(16, 16)]
	[DataRow(20, 32)]
	[DataRow(48, 48)]
	[DataRow(100, 256)]
	[DataRow(300, 256)]
	public void FindBestFit_ASize_ReturnsTheSmallestImageThatIsLargeEnoughOtherwiseTheLargest(int size, int expected) =>
		Assert.AreEqual(expected, Sizes(256, 16, 48, 32).FindBestFit(size).Width);

	[TestMethod]
	public void FindBestFit_TwoImagesOfOneSize_ReturnsTheDeeperOne()
	{
		var icon = new IconImageSet([PeImageTestHelpers.Square(32, 1, 8), PeImageTestHelpers.Square(32, 2, 32)]);
		Assert.AreEqual(32, icon.FindBestFit(32).BitsPerPixel);
	}

	[TestMethod]
	public void Constructor_NoImages_ThrowsArgumentException() => Assert.ThrowsExactly<ArgumentException>(() => new IconImageSet([]));

	[TestMethod]
	public void Constructor_ANullImage_ThrowsArgumentException() => Assert.ThrowsExactly<ArgumentException>(() => new IconImageSet([null!]));

	[TestMethod]
	public void FindBestFit_ASizeBelowOne_ThrowsArgumentOutOfRange() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Sizes(16).FindBestFit(0));

	[TestMethod]
	[DataRow(0, 16)]
	[DataRow(257, 16)]
	[DataRow(16, 0)]
	[DataRow(16, 257)]
	public void IconImageConstructor_ASizeOutsideOneTo256_ThrowsArgumentOutOfRange(int width, int height) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IconImage(width, height, bitsPerPixel: 32, data: new byte[4]));

	[TestMethod]
	public void IconImageConstructor_EmptyData_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new IconImage(width: 16, height: 16, bitsPerPixel: 32, data: ReadOnlyMemory<byte>.Empty));
}
