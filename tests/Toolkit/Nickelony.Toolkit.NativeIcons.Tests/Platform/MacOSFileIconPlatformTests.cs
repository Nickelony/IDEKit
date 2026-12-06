using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the macOS lookup around a renderer that is replaced, and the conversion of the pixels that the real
/// renderer reads.
/// </summary>
[TestClass]
public sealed class MacOSFileIconPlatformTests
{
	private static FileIconResult Get(IMacOSFileIconRenderer renderer, string path, int size = 64) =>
		new MacOSFileIconPlatform(renderer).Get(filePath: path, sizeKind: FileIconService.NearestKind(size), pixelSize: size, allowVector: true);

	[TestMethod]
	public void Get_AnExistingFile_ReturnsTheImageOfTheRendererAtTheSizeAsked()
	{
		using var directory = new TemporaryFolder("icons-mac-");
		string file = directory.GetFilePath("a.txt");
		File.WriteAllText(file, "x");

		var renderer = new FakeRenderer();

		FileIconResult result = Get(renderer, file, size: 64);

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreEqual(64, result.Image!.Width);
		Assert.AreEqual((file, 64), renderer.Calls.Single());
		Assert.AreSequenceEqual(IcnsTestHelpers.Pattern(64, 5).Pixels.ToArray(), result.Image.Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void Get_AFolder_IsRendered()
	{
		using var directory = new TemporaryFolder("icons-mac-");
		Assert.AreEqual(FileIconOutcome.Found, Get(new FakeRenderer(), directory.Path).Outcome);
	}

	[TestMethod]
	public void Get_APathThatDoesNotExist_ReturnsNotFoundWithoutAskingTheRenderer()
	{
		var renderer = new FakeRenderer();

		FileIconResult result = Get(renderer, Path.Combine(Path.GetTempPath(), $"nope-{Guid.NewGuid():N}"));

		Assert.AreEqual(FileIconOutcome.NotFound, result.Outcome);
		Assert.IsEmpty(renderer.Calls);
	}

	[TestMethod]
	public void Get_ARendererThatDrawsNothing_ReturnsNoIcon()
	{
		using var directory = new TemporaryFolder("icons-mac-");
		Assert.AreEqual(FileIconOutcome.NoIcon, Get(new FakeRenderer(draws: false), directory.Path).Outcome);
	}

	[TestMethod]
	public void Get_AnObjectiveCRuntimeThatCannotBeReached_ReturnsFailed()
	{
		using var directory = new TemporaryFolder("icons-mac-");

		FileIconResult result = Get(new ThrowingRenderer(), directory.Path);

		Assert.AreEqual(FileIconOutcome.Failed, result.Outcome);
		Assert.Contains("Objective-C", result.Message!);
		Assert.IsInstanceOfType<DllNotFoundException>(result.Exception);
	}

	[TestMethod]
	public void Unpremultiply_APixelWithAlpha_RestoresTheStraightColor()
	{
		byte[] straight = new byte[4];

		ShellPixelOperations.Unpremultiply([100, 50, 25, 200], straight);

		Assert.AreSequenceEqual(new byte[] { 128, 64, 32, 200 }, straight);
	}

	[TestMethod]
	public void Unpremultiply_AFullyTransparentPixel_BecomesZero()
	{
		byte[] straight = [9, 9, 9, 9];

		ShellPixelOperations.Unpremultiply([0, 0, 0, 0], straight);

		Assert.AreSequenceEqual(new byte[] { 0, 0, 0, 0 }, straight);
	}

	[TestMethod]
	public void Unpremultiply_AnOpaquePixel_IsUnchanged()
	{
		byte[] straight = new byte[4];

		ShellPixelOperations.Unpremultiply([1, 2, 3, 255], straight);

		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 255 }, straight);
	}

	private sealed class FakeRenderer(bool draws = true) : IMacOSFileIconRenderer
	{
		internal List<(string Path, int Size)> Calls { get; } = [];

		public RasterImage? Render(string filePath, int pixelSize)
		{
			Calls.Add((filePath, pixelSize));
			return draws ? IcnsTestHelpers.Pattern(pixelSize, 5) : null;
		}
	}

	private sealed class ThrowingRenderer : IMacOSFileIconRenderer
	{
		public RasterImage? Render(string filePath, int pixelSize) => throw new DllNotFoundException("libobjc is missing.");
	}
}
