namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>Covers how the helper picks a decoder from the list of a host, and what it asks of each.</summary>
[TestClass]
public sealed class ImageDecoderOperationsTests
{
	private static readonly byte[] s_dataOfB = [(byte)'B', 1, 2, 3];

	[TestMethod]
	public void Find_SeveralDecodersThatRecognizeTheData_ReturnsTheFirstInTheOrderGiven()
	{
		var first = new FakeImageDecoder((byte)'B');
		var second = new FakeImageDecoder((byte)'B');

		Assert.AreSame(first, ImageDecoderOperations.Find([first, second], s_dataOfB));
		Assert.AreEqual(0, second.CanDecodeCalls);
	}

	[TestMethod]
	public void Find_ADecoderThatDoesNotRecognizeTheData_IsPassedOver()
	{
		var other = new FakeImageDecoder((byte)'A');
		var match = new FakeImageDecoder((byte)'B');

		Assert.AreSame(match, ImageDecoderOperations.Find([other, match], s_dataOfB));
		Assert.AreEqual(1, other.CanDecodeCalls);
	}

	[TestMethod]
	public void Find_NoDecoderRecognizesTheData_ReturnsNull() =>
		Assert.IsNull(ImageDecoderOperations.Find([new FakeImageDecoder((byte)'A')], s_dataOfB));

	[TestMethod]
	public void Find_AnEmptyList_ReturnsNull() => Assert.IsNull(ImageDecoderOperations.Find([], s_dataOfB));

	[TestMethod]
	public void Find_ADataShorterThanTheHeaderOfADecoder_SkipsThatDecoderWithoutAskingIt()
	{
		var needsEight = new FakeImageDecoder((byte)'B', minHeaderBytes: 8);
		var needsTwo = new FakeImageDecoder((byte)'B', minHeaderBytes: 2);

		Assert.AreSame(needsTwo, ImageDecoderOperations.Find([needsEight, needsTwo], s_dataOfB));
		Assert.AreEqual(0, needsEight.CanDecodeCalls);
	}

	[TestMethod]
	public void Find_AnEmptyData_ReturnsNull() => Assert.IsNull(ImageDecoderOperations.Find([new FakeImageDecoder((byte)'B')], []));

	[TestMethod]
	public void Find_ACodecInTheList_ActsAsADecoder()
	{
		IImageCodec codec = new FakeImageCodec((byte)'B');

		Assert.AreSame(codec, ImageDecoderOperations.Find([codec], s_dataOfB));
	}

	[TestMethod]
	public void Decode_WithoutOptions_PassesTheDefaultOptionsToTheDecoder()
	{
		var decoder = new FakeImageDecoder((byte)'B');

		ImageDecodeResult result = ImageDecoderOperations.Decode([decoder], s_dataOfB);

		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(1, result.Image.Width);
		Assert.AreSame(ImageDecodeOptions.Default, decoder.LastOptions);
	}

	[TestMethod]
	public void Decode_WithOptions_PassesThemToTheDecoder()
	{
		var decoder = new FakeImageDecoder((byte)'B');
		var options = new ImageDecodeOptions { MaxPixels = 77 };

		_ = ImageDecoderOperations.Decode([decoder], s_dataOfB, options);

		Assert.AreSame(options, decoder.LastOptions);
	}

	[TestMethod]
	public void Decode_NoDecoderRecognizesTheData_ReturnsUnrecognizedWithoutThrowing()
	{
		ImageDecodeResult result = ImageDecoderOperations.Decode([new FakeImageDecoder((byte)'A')], s_dataOfB);

		Assert.AreEqual(ImageDecodeOutcome.Unrecognized, result.Outcome);
		Assert.IsNull(result.Image);
		Assert.IsNotNull(result.Message);
	}

	[TestMethod]
	public void Decode_TheDecoderDeclinesTheFile_ReturnsItsOutcomeAndSizeAndDoesNotTryTheNextDecoder()
	{
		var declining = new FakeImageDecoder((byte)'B', declines: ImageDecodeOutcome.TooLarge);
		var next = new FakeImageDecoder((byte)'B');

		ImageDecodeResult result = ImageDecoderOperations.Decode([declining, next], s_dataOfB);

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual(7, result.Width);
		Assert.AreEqual(9, result.Height);
		Assert.AreEqual(0, next.DecodeCalls);
	}

	[TestMethod]
	public void Decode_TheDecoderGivesAnIncompleteImage_ThrowsItsMessageAndDoesNotTryTheNextDecoder()
	{
		var cut = new FakeImageDecoder((byte)'B', cut: true);
		var next = new FakeImageDecoder((byte)'B');

		InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => ImageDecoderOperations.Decode([cut, next], s_dataOfB));

		Assert.AreEqual("The fake decoder is told that the file is cut short.", thrown.Message);
		Assert.AreEqual(0, next.DecodeCalls);
	}

	[TestMethod]
	public void Find_ADecoderThatGivesAnIncompleteImage_GivesItThroughTheContract()
	{
		IImageDecoder? decoder = ImageDecoderOperations.Find([new FakeImageDecoder((byte)'B', cut: true)], s_dataOfB);

		ImageDecodeResult result = decoder!.Decode(s_dataOfB, ImageDecodeOptions.Default);

		Assert.AreEqual(ImageDecodeOutcome.Incomplete, result.Outcome);
		Assert.IsTrue(result.HasImage);
	}

	[TestMethod]
	public void Decode_TheFirstDecoderFindsTheFileDamaged_ThrowsAndDoesNotTryTheNextDecoder()
	{
		var failing = new FakeImageDecoder((byte)'B', damaged: true);
		var next = new FakeImageDecoder((byte)'B');

		Assert.ThrowsExactly<InvalidDataException>(() => ImageDecoderOperations.Decode([failing, next], s_dataOfB));
		Assert.AreEqual(0, next.DecodeCalls);
	}

	[TestMethod]
	public void GetMinHeaderBytes_SeveralDecoders_ReturnsTheLargest() =>
		Assert.AreEqual(
			18,
			ImageDecoderOperations.GetMinHeaderBytes(
				[new FakeImageDecoder(1, minHeaderBytes: 8), new FakeImageDecoder(2, minHeaderBytes: 18), new FakeImageDecoder(3)]
			)
		);

	[TestMethod]
	public void GetMinHeaderBytes_AnEmptyList_ReturnsZero() => Assert.AreEqual(0, ImageDecoderOperations.GetMinHeaderBytes([]));

	[TestMethod]
	public void Members_ANullList_ThrowArgumentNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageDecoderOperations.GetMinHeaderBytes(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageDecoderOperations.Find(null!, s_dataOfB));
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageDecoderOperations.Decode(null!, s_dataOfB));
	}

	[TestMethod]
	public void Encode_ACodecThatTheHostListsAlsoEncodes_ReturnsItsBytes()
	{
		IImageCodec codec = new FakeImageCodec((byte)'B');

		Assert.AreSequenceEqual(new byte[] { (byte)'B', 1, 2, 3, 4 }, codec.Encode(new RasterImage(1, 1, new byte[] { 1, 2, 3, 4 })));
	}
}
