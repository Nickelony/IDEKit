namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>Covers the bounds of a decode and the result that a decode gives.</summary>
[TestClass]
public sealed class ImageDecodeOptionsTests
{
	[TestMethod]
	public void Default_IsASquareOf4096Pixels() => Assert.AreEqual(4096 * 4096, ImageDecodeOptions.Default.MaxPixels);

	[TestMethod]
	public void MaxPixels_AValueBelowOne_ThrowsArgumentOutOfRange()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ImageDecodeOptions { MaxPixels = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ImageDecodeOptions { MaxPixels = -5 });
	}

	[TestMethod]
	public void MaxPixels_One_IsAccepted() => Assert.AreEqual(1, new ImageDecodeOptions { MaxPixels = 1 }.MaxPixels);

	[TestMethod]
	public void FromImage_AnImage_SucceedsWithItsSize()
	{
		ImageDecodeResult result = ImageDecodeResult.FromImage(new RasterImage(2, 3, new byte[24]));

		Assert.IsTrue(result.Succeeded);
		Assert.IsTrue(result.HasImage);
		Assert.AreEqual(ImageDecodeOutcome.Succeeded, result.Outcome);
		Assert.AreEqual(2, result.Width);
		Assert.AreEqual(3, result.Height);
		Assert.IsNull(result.Message);
	}

	[TestMethod]
	public void FromImage_ANullImage_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => ImageDecodeResult.FromImage(null!));

	[TestMethod]
	public void FromIncompleteImage_AnImage_IsIncompleteWithTheImageItsSizeAndTheMessage()
	{
		var image = new RasterImage(2, 3, new byte[24]);

		ImageDecodeResult result = ImageDecodeResult.FromIncompleteImage(image, "cut");

		Assert.AreEqual(ImageDecodeOutcome.Incomplete, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.IsTrue(result.HasImage);
		Assert.AreSame(image, result.Image);
		Assert.AreEqual((2, 3), (result.Width, result.Height));
		Assert.AreEqual("cut", result.Message);
	}

	[TestMethod]
	public void FromIncompleteImage_ANullArgument_ThrowsArgumentNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageDecodeResult.FromIncompleteImage(null!, "cut"));
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageDecodeResult.FromIncompleteImage(new RasterImage(1, 1, new byte[4]), null!));
	}

	[TestMethod]
	[DataRow(ImageDecodeOutcome.Unrecognized)]
	[DataRow(ImageDecodeOutcome.Unsupported)]
	[DataRow(ImageDecodeOutcome.TooLarge)]
	[DataRow(ImageDecodeOutcome.NoFlattenedImage)]
	public void Declined_AnOutcomeWithoutAnImage_CarriesNoImageAndTheSizeOfTheHeader(ImageDecodeOutcome outcome)
	{
		ImageDecodeResult result = ImageDecodeResult.Declined(outcome, "why", width: 20000, height: 5);

		Assert.IsFalse(result.Succeeded);
		Assert.IsFalse(result.HasImage);
		Assert.IsNull(result.Image);
		Assert.AreEqual(outcome, result.Outcome);
		Assert.AreEqual(20000, result.Width);
		Assert.AreEqual(5, result.Height);
		Assert.AreEqual("why", result.Message);
	}

	[TestMethod]
	[DataRow(ImageDecodeOutcome.Succeeded)]
	[DataRow(ImageDecodeOutcome.Incomplete)]
	[DataRow(ImageDecodeOutcome.Unknown)]
	public void Declined_AnOutcomeThatIsNoRefusal_ThrowsArgumentException(ImageDecodeOutcome outcome) =>
		Assert.ThrowsExactly<ArgumentException>(() => ImageDecodeResult.Declined(outcome));

	[TestMethod]
	public void Declined_ANegativeSize_ThrowsArgumentOutOfRange()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageDecodeResult.Declined(ImageDecodeOutcome.TooLarge, width: -1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageDecodeResult.Declined(ImageDecodeOutcome.TooLarge, height: -1));
	}

	[TestMethod]
	public void Outcome_TheValuesAreStable()
	{
		Assert.AreEqual(0, (int)ImageDecodeOutcome.Unknown);
		Assert.AreEqual(1, (int)ImageDecodeOutcome.Succeeded);
		Assert.AreEqual(2, (int)ImageDecodeOutcome.Unrecognized);
		Assert.AreEqual(3, (int)ImageDecodeOutcome.Unsupported);
		Assert.AreEqual(4, (int)ImageDecodeOutcome.TooLarge);
		Assert.AreEqual(5, (int)ImageDecodeOutcome.NoFlattenedImage);
		Assert.AreEqual(6, (int)ImageDecodeOutcome.Incomplete);
	}
}
