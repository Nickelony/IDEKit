using System.Text;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the theme tree the writer lays out: the paths, the sizes, the SVG and the cases it reports.
/// </summary>
[TestClass]
public sealed class IconThemeWriterTests
{
	private static readonly int[] s_defaultSizes = [16, 22, 24, 32, 48, 64, 128, 256, 512];

	public required TestContext TestContext { get; set; }

	private static IconImageSet Source(params int[] sizes) => new(sizes.Select(size => IconImage.FromPng(IcnsTestHelpers.Pattern(size, 3))));

	private static string IconPath(string prefixFolderPath, int size, string name = "tomb-editor", string theme = "hicolor", string context = "apps") =>
		Path.Combine(prefixFolderPath, "share", "icons", theme, $"{size}x{size}", context, $"{name}.png");

	[TestMethod]
	public async Task WriteAsync_ASource1024PixelsWide_WritesAPngForEveryDefaultSizeAtTheRightPath()
	{
		using var directory = new TemporaryFolder("icons-theme-");

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "tomb-editor",
			source: Source(1024),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.Written, result.Outcome, result.Message);
		Assert.AreEqual(IconTargetKind.LinuxIconTheme, result.Kind);
		Assert.HasCount(s_defaultSizes.Length, result.WrittenPaths);

		foreach (int size in s_defaultSizes)
		{
			string path = IconPath(directory.Path, size);

			Assert.Contains(Path.GetFullPath(path), result.WrittenPaths);

			RasterImage png = PngCodec.Decode(await File.ReadAllBytesAsync(path, TestContext.CancellationToken)).GetImage();

			Assert.AreEqual(size, png.Width, path);
			Assert.AreEqual(size, png.Height, path);
		}
	}

	[TestMethod]
	public async Task WriteAsync_ASvg_IsWrittenToTheScalableFolder()
	{
		using var directory = new TemporaryFolder("icons-theme-");
		byte[] svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\"/>");

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "tomb-editor",
			source: Source(256),
			options: new IconThemeOptions { Svg = svg, Sizes = [32] },
			cancellationToken: TestContext.CancellationToken
		);

		string path = Path.Combine(directory.Path, "share", "icons", "hicolor", "scalable", "apps", "tomb-editor.svg");

		Assert.AreSequenceEqual(svg, await File.ReadAllBytesAsync(path, TestContext.CancellationToken));
		Assert.Contains(Path.GetFullPath(path), result.WrittenPaths);
		Assert.HasCount(2, result.WrittenPaths);
	}

	[TestMethod]
	public async Task WriteAsync_ASourceWithoutTheLargeSizes_WritesTheOthersAndReportsTheMissingOnes()
	{
		using var directory = new TemporaryFolder("icons-theme-");

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source: Source(256),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.WrittenWithMissingSizes, result.Outcome);
		Assert.AreSequenceEqual([512], [.. result.MissingSizes]);
		Assert.IsTrue(File.Exists(IconPath(directory.Path, 256, "app")));
		Assert.IsFalse(Directory.Exists(Path.Combine(directory.Path, "share", "icons", "hicolor", "512x512")));
	}

	[TestMethod]
	public async Task WriteAsync_WithUpscalingAllowed_WritesTheLargeSizeAndReportsIt()
	{
		using var directory = new TemporaryFolder("icons-theme-");

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source: Source(256),
			options: new IconThemeOptions { AllowUpscaling = true },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.Written, result.Outcome);
		Assert.AreSequenceEqual([512], [.. result.UpscaledSizes]);

		Assert.AreEqual(
			512,
			PngCodec.Decode(await File.ReadAllBytesAsync(IconPath(directory.Path, 512, "app"), TestContext.CancellationToken)).GetImage().Width
		);
	}

	[TestMethod]
	public async Task WriteAsync_ACustomThemeContextAndSizes_AreUsedForThePaths()
	{
		using var directory = new TemporaryFolder("icons-theme-");

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "application-x-prj2",
			source: Source(128),

			options: new IconThemeOptions
			{
				ThemeName = "mytheme",
				Context = "mimetypes",
				Sizes = [48, 96],
			},

			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.Written, result.Outcome);
		Assert.IsTrue(File.Exists(IconPath(prefixFolderPath: directory.Path, size: 48, name: "application-x-prj2", theme: "mytheme", context: "mimetypes")));
		Assert.IsTrue(File.Exists(IconPath(prefixFolderPath: directory.Path, size: 96, name: "application-x-prj2", theme: "mytheme", context: "mimetypes")));
		Assert.HasCount(2, result.WrittenPaths);
	}

	[TestMethod]
	public async Task WriteAsync_AnImageOfTheExactSize_KeepsItsStoredBytes()
	{
		using var directory = new TemporaryFolder("icons-theme-");
		IconImageSet source = Source(48, 256);

		await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source,
			options: new IconThemeOptions { Sizes = [48] },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(
			source[0].Data.ToArray(),
			await File.ReadAllBytesAsync(IconPath(directory.Path, 48, "app"), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task WriteAsync_AnIcoSourceWithBitmapImages_WritesPngFiles()
	{
		using var directory = new TemporaryFolder("icons-theme-");
		RasterImage raster = IcnsTestHelpers.Pattern(32, 4);
		var source = new IconImageSet([IconImage.FromBitmap(raster)]);

		await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source,
			options: new IconThemeOptions { Sizes = [32] },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(
			raster.Pixels.ToArray(),
			PngCodec.Decode(await File.ReadAllBytesAsync(IconPath(directory.Path, 32, "app"), TestContext.CancellationToken)).GetImage().Pixels.ToArray()
		);
	}

	[TestMethod]
	public async Task WriteAsync_ARunOnAnExistingTree_ReplacesTheFiles()
	{
		using var directory = new TemporaryFolder("icons-theme-");
		string path = IconPath(directory.Path, 32, "app");

		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		await File.WriteAllTextAsync(path, "old", TestContext.CancellationToken);

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source: Source(64),
			options: new IconThemeOptions { Sizes = [32] },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(32, PngCodec.Decode(await File.ReadAllBytesAsync(path, TestContext.CancellationToken)).GetImage().Width);
	}

	[TestMethod]
	public async Task WriteAsync_ARootThatDoesNotExistYet_IsCreated()
	{
		using var directory = new TemporaryFolder("icons-theme-");
		string prefixFolderPath = Path.Combine(directory.Path, "staging", "usr");

		await IconThemeWriter.WriteAsync(
			prefixFolderPath: prefixFolderPath,
			iconName: "app",
			source: Source(64),
			options: new IconThemeOptions { Sizes = [16] },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(File.Exists(IconPath(prefixFolderPath, 16, "app")));
	}

	[TestMethod]
	public async Task WriteAsync_OnlyASvgAndNoSquareImage_WritesTheSvgAndReportsTheSizes()
	{
		using var directory = new TemporaryFolder("icons-theme-");

		var source = new IconImageSet([
			new IconImage(width: 64, height: 32, bitsPerPixel: 32, data: PngCodec.Encode(new RasterImage(64, 32, new byte[64 * 32 * 4]))),
		]);

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source,
			options: new IconThemeOptions { Svg = "<svg/>"u8.ToArray(), Sizes = [16, 32] },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.WrittenWithMissingSizes, result.Outcome);
		Assert.HasCount(1, result.WrittenPaths);
		Assert.AreSequenceEqual([16, 32], [.. result.MissingSizes]);
	}

	[TestMethod]
	public async Task WriteAsync_NoSquareImageAndNoSvg_ReportsNoImagesAndWritesNothing()
	{
		using var directory = new TemporaryFolder("icons-theme-");

		var source = new IconImageSet([
			new IconImage(width: 64, height: 32, bitsPerPixel: 32, data: PngCodec.Encode(new RasterImage(64, 32, new byte[64 * 32 * 4]))),
		]);

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.NoImages, result.Outcome);
		Assert.IsFalse(Directory.Exists(Path.Combine(directory.Path, "share")));
	}

	[TestMethod]
	public async Task WriteAsync_ACanceledToken_ReportsCanceled()
	{
		using var directory = new TemporaryFolder("icons-theme-");
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: directory.Path,
			iconName: "app",
			source: Source(64),
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(IconTargetOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	public async Task WriteAsync_ARootBelowAFile_ReportsFailed()
	{
		using var directory = new TemporaryFolder("icons-theme-");
		string file = directory.GetFilePath("file");

		await File.WriteAllTextAsync(file, "x", TestContext.CancellationToken);

		IconTargetResult result = await IconThemeWriter.WriteAsync(
			prefixFolderPath: Path.Combine(file, "below"),
			iconName: "app",
			source: Source(64),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.Failed, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.IsNotNull(result.Exception);
		Assert.AreEqual(result.Exception.Message, result.Message);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("a/b")]
	[DataRow("a\\b")]
	[DataRow("..")]
	[DataRow(".hidden")]
	[DataRow("with space")]
	public async Task WriteAsync_AnInvalidIconName_ThrowsArgumentException(string name)
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			IconThemeWriter.WriteAsync(prefixFolderPath: "root", iconName: name, source: Source(16), cancellationToken: TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task WriteAsync_ABlankRoot_ThrowsArgumentException()
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			IconThemeWriter.WriteAsync(prefixFolderPath: " ", iconName: "app", source: Source(16), cancellationToken: TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public void Default_UsesHicolorAppsAndTheNineSizes()
	{
		Assert.AreEqual("hicolor", IconThemeOptions.Default.ThemeName);
		Assert.AreEqual("apps", IconThemeOptions.Default.Context);
		Assert.AreSequenceEqual(s_defaultSizes, [.. IconThemeOptions.Default.Sizes]);
		Assert.IsNull(IconThemeOptions.Default.Svg);
		Assert.IsFalse(IconThemeOptions.Default.AllowUpscaling);
	}

	[TestMethod]
	public void Options_InvalidValues_Throw()
	{
		Assert.ThrowsExactly<ArgumentException>(() => _ = new IconThemeOptions { ThemeName = "a/b" });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new IconThemeOptions { Context = "" });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new IconThemeOptions { Sizes = [] });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new IconThemeOptions { Sizes = [0] });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new IconThemeOptions { Sizes = [16385] });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new IconThemeOptions { Svg = "not an svg"u8.ToArray() });
	}
}
