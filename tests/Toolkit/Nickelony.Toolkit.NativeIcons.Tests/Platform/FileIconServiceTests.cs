using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers how a request becomes a platform call, the result type, and the platform that answers on an operating system
/// with no lookup.
/// </summary>
[TestClass]
public sealed class FileIconServiceTests
{
	[TestMethod]
	[DataRow(FileIconSizeKind.Small, 16)]
	[DataRow(FileIconSizeKind.Large, 32)]
	[DataRow(FileIconSizeKind.ExtraLarge, 48)]
	[DataRow(FileIconSizeKind.Jumbo, 256)]
	public void Get_AShellSize_AsksThePlatformForItsNominalEdge(FileIconSizeKind size, int edge)
	{
		var platform = new RecordingPlatform();

		_ = new FileIconService(platform).Get("a.txt", size);

		Assert.AreEqual(("a.txt", size, edge, false), platform.Calls.Single());
	}

	[TestMethod]
	[DataRow(1, FileIconSizeKind.Small)]
	[DataRow(16, FileIconSizeKind.Small)]
	[DataRow(17, FileIconSizeKind.Large)]
	[DataRow(32, FileIconSizeKind.Large)]
	[DataRow(33, FileIconSizeKind.ExtraLarge)]
	[DataRow(48, FileIconSizeKind.ExtraLarge)]
	[DataRow(49, FileIconSizeKind.Jumbo)]
	[DataRow(256, FileIconSizeKind.Jumbo)]
	[DataRow(2000, FileIconSizeKind.Jumbo)]
	public void Get_APixelSize_AsksForThatEdgeAndTheNearestShellSizeAbove(int pixels, FileIconSizeKind kind)
	{
		var platform = new RecordingPlatform();

		_ = new FileIconService(platform).Get(
			new FileIconRequest
			{
				FilePath = "a.txt",
				PixelSize = pixels,
				Size = FileIconSizeKind.Small,
			}
		);

		Assert.AreEqual(("a.txt", kind, pixels, false), platform.Calls.Single());
	}

	[TestMethod]
	public void Get_ARequestThatAllowsVectorImages_PassesTheChoiceOn()
	{
		var platform = new RecordingPlatform();

		_ = new FileIconService(platform).Get(new FileIconRequest { FilePath = "a.txt", AllowVector = true });

		Assert.IsTrue(platform.Calls.Single().AllowVector);
	}

	[TestMethod]
	public void Get_ARequestThatSetsNothing_AsksForRasterImagesOnly()
	{
		var platform = new RecordingPlatform();

		_ = new FileIconService(platform).Get(new FileIconRequest { FilePath = "a.txt" });

		Assert.IsFalse(new FileIconRequest { FilePath = "a.txt" }.AllowVector);
		Assert.IsFalse(platform.Calls.Single().AllowVector);
	}

	[TestMethod]
	public void Get_ThePathAndSizeShorthand_AsksForRasterImagesOnly()
	{
		var platform = new RecordingPlatform();

		_ = new FileIconService(platform).Get("a.txt", FileIconSizeKind.Large);

		Assert.IsFalse(platform.Calls.Single().AllowVector);
	}

	[TestMethod]
	public void Get_TheResultOfThePlatform_IsReturnedUnchanged()
	{
		var expected = new FileIconResult { Outcome = FileIconOutcome.NoIcon, Message = "none" };
		Assert.AreSame(expected, new FileIconService(new RecordingPlatform(expected)).Get("a.txt", FileIconSizeKind.Large));
	}

	[TestMethod]
	public void Get_AnUndefinedSize_ThrowsArgumentOutOfRange() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FileIconService(new RecordingPlatform()).Get("a.txt", (FileIconSizeKind)99));

	[TestMethod]
	public void Get_ANullRequest_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileIconService(new RecordingPlatform()).Get(null!));

	[TestMethod]
	public void Get_ABlankPath_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new FileIconService(new RecordingPlatform()).Get(" ", FileIconSizeKind.Large));

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(16385)]
	public void Request_APixelSizeOutsideTheRange_ThrowsArgumentOutOfRange(int pixels) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new FileIconRequest { FilePath = "a", PixelSize = pixels });

	[TestMethod]
	public void Unsupported_EveryLookup_IsAnsweredAsUnsupported()
	{
		var service = new FileIconService(new UnsupportedFileIconPlatform());

		Assert.IsFalse(service.IsAvailable);
		Assert.AreEqual(FileIconOutcome.Unsupported, service.Get("a.txt", FileIconSizeKind.Large).Outcome);
	}

	[TestMethod]
	public void ToIcoBytes_AResultWithoutAnImage_ThrowsInvalidOperation() =>
		Assert.ThrowsExactly<InvalidOperationException>(() => new FileIconResult { Outcome = FileIconOutcome.NotFound }.ToIcoBytes());

	[TestMethod]
	public void ToIcoBytes_AnImageLargerThanAnIcoFileAllows_ThrowsInvalidOperation()
	{
		var result = new FileIconResult
		{
			Outcome = FileIconOutcome.Found,
			Image = new IconImage(width: 512, height: 512, bitsPerPixel: 32, data: new byte[] { 1 }),
		};

		Assert.ThrowsExactly<InvalidOperationException>(result.ToIcoBytes);
	}

	[TestMethod]
	public void ToIcoBytes_AFoundImage_IsAnIcoFileThatHoldsIt()
	{
		var image = IconImage.FromPng(IcnsTestHelpers.Pattern(32, 1));
		var result = new FileIconResult { Outcome = FileIconOutcome.Found, Image = image };

		IconImageSet ico = IcoCodec.Decode(result.ToIcoBytes());

		Assert.AreSequenceEqual(image.Data.ToArray(), ico[0].Data.ToArray());
	}

	private sealed class RecordingPlatform(FileIconResult? answer = null) : IFileIconPlatform
	{
		internal List<(string Path, FileIconSizeKind Kind, int PixelSize, bool AllowVector)> Calls { get; } = [];

		public bool IsAvailable => true;

		public FileIconResult Get(string filePath, FileIconSizeKind sizeKind, int pixelSize, bool allowVector)
		{
			Calls.Add((filePath, sizeKind, pixelSize, allowVector));
			return answer ?? new FileIconResult { Outcome = FileIconOutcome.NoIcon };
		}
	}
}
