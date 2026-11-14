namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Covers how one icon yields the sizes a target wants: exact images kept, larger ones scaled down, missing sizes reported.</summary>
[TestClass]
public sealed class IconImageSetResizeTests
{
	private static IconImageSet Icon(params int[] sizes) => new(sizes.Select(size => IconImage.FromPng(IcnsTestHelpers.Pattern(size, size))));

	[TestMethod]
	public void ResizeTo_ASizeTheIconHolds_UsesTheStoredImageUnchanged()
	{
		IconImageSet icon = Icon(16, 32, 256);

		IconResizeResult result = icon.ResizeTo([32]);

		Assert.IsNotNull(result.Icon);
		Assert.AreSame(icon[1], result.Icon[0]);
		Assert.IsEmpty(result.MissingSizes);
		Assert.IsEmpty(result.UpscaledSizes);
	}

	[TestMethod]
	public void ResizeTo_ASizeBelowAnImage_ScalesTheSmallestLargerImage()
	{
		IconImageSet icon = Icon(32, 256);

		IconResizeResult result = icon.ResizeTo([16]);

		Assert.IsNotNull(result.Icon);
		Assert.AreSequenceEqual(icon[0].Decode().Resize(16, 16).Pixels.ToArray(), result.Icon[0].Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void ResizeTo_ManySizesFromOneLargeImage_ReturnsThemSmallestFirst()
	{
		IconResizeResult result = Icon(1024).ResizeTo([512, 16, 256, 32]);

		Assert.IsNotNull(result.Icon);
		Assert.AreSequenceEqual(new[] { 16, 32, 256, 512 }, result.Icon.Select(image => image.Width).ToArray());
		Assert.IsEmpty(result.MissingSizes);
	}

	[TestMethod]
	public void ResizeTo_ASizeAboveEveryImage_IsReportedMissingAndNotInvented()
	{
		IconResizeResult result = Icon(16, 64).ResizeTo([16, 64, 128, 512]);

		Assert.IsNotNull(result.Icon);
		Assert.AreSequenceEqual(new[] { 16, 64 }, result.Icon.Select(image => image.Width).ToArray());
		Assert.AreSequenceEqual(new[] { 128, 512 }, result.MissingSizes.ToArray());
		Assert.IsEmpty(result.UpscaledSizes);
	}

	[TestMethod]
	public void ResizeTo_WithUpscalingAllowed_EnlargesTheLargestImageAndSaysSo()
	{
		IconImageSet icon = Icon(16, 64);

		IconResizeResult result = icon.ResizeTo([64, 128], allowUpscaling: true);

		Assert.IsNotNull(result.Icon);
		Assert.AreSequenceEqual(new[] { 64, 128 }, result.Icon.Select(image => image.Width).ToArray());
		Assert.IsEmpty(result.MissingSizes);
		Assert.AreSequenceEqual(new[] { 128 }, result.UpscaledSizes.ToArray());
		Assert.AreSequenceEqual(icon[1].Decode().Resize(128, 128).Pixels.ToArray(), result.Icon[1].Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void ResizeTo_ANonSquareImage_FeedsNoSize()
	{
		var icon = new IconImageSet([new IconImage(width: 64, height: 32, bitsPerPixel: 32, data: PngCodec.Encode(new RasterImage(64, 32, new byte[64 * 32 * 4])))]);

		IconResizeResult result = icon.ResizeTo([16, 64], allowUpscaling: true);

		Assert.IsNull(result.Icon);
		Assert.AreSequenceEqual(new[] { 16, 64 }, result.MissingSizes.ToArray());
	}

	[TestMethod]
	public void ResizeTo_TwoImagesOfOneSize_UsesTheDeeperOne()
	{
		RasterImage deep = IcnsTestHelpers.Pattern(32, 1);
		var icon = new IconImageSet([new IconImage(width: 32, height: 32, bitsPerPixel: 8, data: PngCodec.Encode(IcnsTestHelpers.Pattern(32, 2))), IconImage.FromPng(deep)]);

		IconResizeResult result = icon.ResizeTo([32]);

		Assert.IsNotNull(result.Icon);
		Assert.AreEqual(32, result.Icon[0].BitsPerPixel);
	}

	[TestMethod]
	public void ResizeTo_ABitmapImage_ScalesFromItsPixels()
	{
		RasterImage raster = IcnsTestHelpers.Pattern(48, 6);
		var icon = new IconImageSet([IconImage.FromBitmap(raster)]);

		IconResizeResult result = icon.ResizeTo([24]);

		Assert.IsNotNull(result.Icon);
		Assert.AreSequenceEqual(raster.Resize(24, 24).Pixels.ToArray(), result.Icon[0].Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void ResizeTo_ARepeatedSize_ReturnsItOnce()
	{
		IconResizeResult result = Icon(64).ResizeTo([32, 32, 32]);

		Assert.IsNotNull(result.Icon);
		Assert.HasCount(1, result.Icon);
	}

	[TestMethod]
	public void ResizeTo_NoSizes_ThrowsArgumentException() => Assert.ThrowsExactly<ArgumentException>(() => Icon(16).ResizeTo([]));

	[TestMethod]
	public void ResizeTo_NullSizes_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => Icon(16).ResizeTo(null!));

	[TestMethod]
	[DataRow(0)]
	[DataRow(8193)]
	public void ResizeTo_ASizeOutsideTheRange_ThrowsArgumentOutOfRange(int size) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Icon(16).ResizeTo([size]));
}
