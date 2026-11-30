namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>Covers how the helper picks a reader from the list of a host, and what it asks of each.</summary>
[TestClass]
public sealed class ImageReaderOperationsTests
{
	private static readonly byte[] s_dataOfB = [(byte)'B', 1, 2, 3];

	[TestMethod]
	public void Find_SeveralReadersThatRecognizeTheData_ReturnsTheFirstInTheOrderGiven()
	{
		var first = new FakeImageReader((byte)'B');
		var second = new FakeImageReader((byte)'B');

		Assert.AreSame(first, ImageReaderOperations.Find([first, second], s_dataOfB));
		Assert.AreEqual(0, second.CanReadCalls);
	}

	[TestMethod]
	public void Find_AReaderThatDoesNotRecognizeTheData_IsPassedOver()
	{
		var other = new FakeImageReader((byte)'A');
		var match = new FakeImageReader((byte)'B');

		Assert.AreSame(match, ImageReaderOperations.Find([other, match], s_dataOfB));
		Assert.AreEqual(1, other.CanReadCalls);
	}

	[TestMethod]
	public void Find_NoReaderRecognizesTheData_ReturnsNull() =>
		Assert.IsNull(ImageReaderOperations.Find([new FakeImageReader((byte)'A')], s_dataOfB));

	[TestMethod]
	public void Find_AnEmptyList_ReturnsNull() => Assert.IsNull(ImageReaderOperations.Find([], s_dataOfB));

	[TestMethod]
	public void Find_ADataShorterThanTheHeaderOfAReader_SkipsThatReaderWithoutAskingIt()
	{
		var needsEight = new FakeImageReader((byte)'B', minHeaderLength: 8);
		var needsTwo = new FakeImageReader((byte)'B', minHeaderLength: 2);

		Assert.AreSame(needsTwo, ImageReaderOperations.Find([needsEight, needsTwo], s_dataOfB));
		Assert.AreEqual(0, needsEight.CanReadCalls);
	}

	[TestMethod]
	public void Find_AnEmptyData_ReturnsNull() => Assert.IsNull(ImageReaderOperations.Find([new FakeImageReader((byte)'B')], []));

	[TestMethod]
	public void Find_ACodecInTheList_ActsAsAReader()
	{
		IImageCodec codec = new FakeImageCodec((byte)'B');

		Assert.AreSame(codec, ImageReaderOperations.Find([codec], s_dataOfB));
	}

	[TestMethod]
	public void Decode_WithoutABound_PassesTheDefaultMaxPixelsToTheReader()
	{
		var reader = new FakeImageReader((byte)'B');

		RasterImage image = ImageReaderOperations.Decode([reader], s_dataOfB);

		Assert.AreEqual(1, image.Width);
		Assert.AreEqual(RasterImage.DefaultMaxPixels, reader.LastMaxPixels);
	}

	[TestMethod]
	public void Decode_WithABound_PassesItToTheReader()
	{
		var reader = new FakeImageReader((byte)'B');

		_ = ImageReaderOperations.Decode([reader], s_dataOfB, maxPixels: 77);

		Assert.AreEqual(77, reader.LastMaxPixels);
	}

	[TestMethod]
	public void Decode_NoReaderRecognizesTheData_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => ImageReaderOperations.Decode([new FakeImageReader((byte)'A')], s_dataOfB));

	[TestMethod]
	public void Decode_TheFirstReaderFailsToDecode_DoesNotTryTheNextReader()
	{
		var failing = new FakeImageReader((byte)'B', failsToDecode: true);
		var next = new FakeImageReader((byte)'B');

		Assert.ThrowsExactly<InvalidDataException>(() => ImageReaderOperations.Decode([failing, next], s_dataOfB));
		Assert.AreEqual(0, next.DecodeCalls);
	}

	[TestMethod]
	public void Decode_AMaxPixelsBelowOne_ThrowsArgumentOutOfRange() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageReaderOperations.Decode([new FakeImageReader((byte)'B')], s_dataOfB, maxPixels: 0));

	[TestMethod]
	public void GetMinHeaderLength_SeveralReaders_ReturnsTheLargest() =>
		Assert.AreEqual(
			18,
			ImageReaderOperations.GetMinHeaderLength([new FakeImageReader(1, minHeaderLength: 8), new FakeImageReader(2, minHeaderLength: 18), new FakeImageReader(3)])
		);

	[TestMethod]
	public void GetMinHeaderLength_AnEmptyList_ReturnsZero() => Assert.AreEqual(0, ImageReaderOperations.GetMinHeaderLength([]));

	[TestMethod]
	public void Members_ANullList_ThrowArgumentNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageReaderOperations.GetMinHeaderLength(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageReaderOperations.Find(null!, s_dataOfB));
		Assert.ThrowsExactly<ArgumentNullException>(() => ImageReaderOperations.Decode(null!, s_dataOfB));
	}

	[TestMethod]
	public void Encode_ACodecThatTheHostListsAlsoWrites_ReturnsItsBytes()
	{
		IImageCodec codec = new FakeImageCodec((byte)'B');

		Assert.AreSequenceEqual(new byte[] { (byte)'B', 1, 2, 3, 4 }, codec.Encode(new RasterImage(1, 1, new byte[] { 1, 2, 3, 4 })));
	}
}
