using Nickelony.Toolkit.Icons.Host;

namespace Nickelony.Toolkit.Icons.Tests;

/// <summary>Covers the lookup of file icons through the Windows shell on a Windows machine: the four sizes of a document, a folder and an executable.</summary>
[TestClass]
public sealed class WindowsFileIconPlatformTests
{
	private static readonly FileIconSizeKind[] s_sizes = [FileIconSizeKind.Small, FileIconSizeKind.Large, FileIconSizeKind.ExtraLarge, FileIconSizeKind.Jumbo];

	public required TestContext TestContext { get; set; }

	private static RasterImage Solid(int edge, byte red, byte green, byte blue)
	{
		byte[] pixels = new byte[edge * edge * 4];

		for (int i = 0; i < pixels.Length; i += 4)
		{
			pixels[i] = red;
			pixels[i + 1] = green;
			pixels[i + 2] = blue;
			pixels[i + 3] = 255;
		}

		return new RasterImage(edge, edge, pixels);
	}

	private static void RequireWindows()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The shell lookup belongs to Windows.");
	}

	private static string SystemExecutable()
	{
		string path = Path.Combine(Environment.SystemDirectory, "hostname.exe");

		if (!File.Exists(path))
			Assert.Inconclusive($"{path} does not exist.");

		return path;
	}

	private static bool IsVisible(RasterImage image) => image.Pixels.Span.ToArray().Where((value, index) => index % 4 == 3).Any(alpha => alpha > 0);

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void Get_ADocumentAtEverySize_ReturnsGrowingVisibleImages()
	{
		RequireWindows();

		using var directory = new TemporaryDirectory("icons-shell-");
		string document = directory.GetFilePath("notes.txt");

		File.WriteAllText(document, "text");

		AssertGrowingImages(document);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void Get_AFolderAtEverySize_ReturnsGrowingVisibleImages()
	{
		RequireWindows();

		using var directory = new TemporaryDirectory("icons-shell-");

		AssertGrowingImages(directory.Path);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void Get_AnExecutableAtEverySize_ReturnsGrowingVisibleImages()
	{
		RequireWindows();
		AssertGrowingImages(SystemExecutable());
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void Get_TheJumboSizeOfAnExecutable_IsAtLeastAsLargeAsTheExtraLargeOne()
	{
		RequireWindows();

		var service = new FileIconService();
		string path = SystemExecutable();

		IconImage jumbo = service.Get(path, FileIconSizeKind.Jumbo).Image!;
		IconImage extraLarge = service.Get(path, FileIconSizeKind.ExtraLarge).Image!;

		Assert.IsGreaterThanOrEqualTo(extraLarge.Width, jumbo.Width);
		Assert.IsGreaterThanOrEqualTo(48, jumbo.Width);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task Get_TheJumboSizeOfAnExecutableWithOnlySmallImages_HasTheSizeOfTheExtraLargeOne()
	{
		RequireWindows();

		using var directory = new TemporaryDirectory("icons-shell-");
		string path = await ShellTestExecutables.CopyWithIconAsync(directory, new IconImageSet([IconImage.FromBitmap(Solid(edge: 32, red: 220, green: 30, blue: 90))]), TestContext.CancellationToken);

		var service = new FileIconService();

		IconImage extraLarge = service.Get(path, FileIconSizeKind.ExtraLarge).Image!;
		IconImage jumbo = service.Get(path, FileIconSizeKind.Jumbo).Image!;

		Assert.AreEqual(extraLarge.Width, jumbo.Width, "The low-resolution check jumbo.Width == extraLarge.Width must hold.");
		Assert.AreEqual(extraLarge.Height, jumbo.Height);
		Assert.IsLessThan(256, jumbo.Width);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task Get_TheJumboSizeOfAnExecutableWithA256PixelImage_KeepsTheFullCanvas()
	{
		RequireWindows();

		using var directory = new TemporaryDirectory("icons-shell-");
		var icon = new IconImageSet([IconImage.FromBitmap(Solid(edge: 32, red: 220, green: 30, blue: 90)), IconImage.FromPng(Solid(edge: 256, red: 20, green: 200, blue: 90))]);

		string path = await ShellTestExecutables.CopyWithIconAsync(directory, icon, TestContext.CancellationToken);

		var service = new FileIconService();

		IconImage extraLarge = service.Get(path, FileIconSizeKind.ExtraLarge).Image!;
		IconImage jumbo = service.Get(path, FileIconSizeKind.Jumbo).Image!;

		Assert.AreEqual(256, jumbo.Width);
		Assert.IsLessThan(jumbo.Width, extraLarge.Width);
		Assert.AreEqual((20, 200, 90, 255), ShellTestExecutables.Center(jumbo.Decode()));
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void Get_APathThatDoesNotExist_ReturnsNotFound()
	{
		RequireWindows();

		FileIconResult result = new FileIconService().Get(Path.Combine(Path.GetTempPath(), $"nope-{Guid.NewGuid():N}.txt"), FileIconSizeKind.Large);

		Assert.AreEqual(FileIconOutcome.NotFound, result.Outcome);
		Assert.IsNull(result.Image);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void Get_APixelSizeInsteadOfAShellSize_TakesTheNearestShellSizeAbove()
	{
		RequireWindows();

		var service = new FileIconService();
		string path = SystemExecutable();

		FileIconResult byPixels = service.Get(new FileIconRequest { FilePath = path, PixelSize = 20 });
		FileIconResult byKind = service.Get(path, FileIconSizeKind.Large);

		Assert.AreEqual(byKind.Image!.Width, byPixels.Image!.Width);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public void ToIcoBytes_AFoundIcon_IsAnIcoFileWithThatImage()
	{
		RequireWindows();

		FileIconResult result = new FileIconService().Get(SystemExecutable(), FileIconSizeKind.Large);

		IconImageSet ico = IconFileCodec.Decode(result.ToIcoBytes());

		Assert.HasCount(1, ico);
		Assert.AreEqual(result.Image!.Width, ico[0].Width);
		Assert.AreSequenceEqual(result.Image.Decode().Pixels.ToArray(), ico[0].Decode().Pixels.ToArray());
	}

	private static void AssertGrowingImages(string path)
	{
		var service = new FileIconService();
		int previous = 0;

		foreach (FileIconSizeKind size in s_sizes)
		{
			FileIconResult result = service.Get(path, size);

			Assert.AreEqual(FileIconOutcome.Found, result.Outcome, $"{path} at {size}: {result.Detail}");
			Assert.IsNotNull(result.Image);
			Assert.IsTrue(result.Image.IsPng);

			RasterImage pixels = result.Image.Decode();

			Assert.AreEqual(pixels.Width, pixels.Height);
			Assert.IsTrue(IsVisible(pixels), $"{path} at {size} is blank.");
			Assert.IsGreaterThanOrEqualTo(previous, pixels.Width, $"{path}: {size} is smaller than the size before.");

			previous = pixels.Width;
		}

		Assert.IsGreaterThanOrEqualTo(32, previous, $"{path}: the jumbo icon is {previous} pixels.");
	}
}
