using System.Text;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the bundle writer end to end on real folders: the icon file, the property list, and the cases it refuses.
/// </summary>
[TestClass]
public sealed class AppBundleIconWriterTests
{
	private static readonly int[] s_allSizes = [16, 32, 64, 128, 256, 512, 1024];

	public required TestContext TestContext { get; set; }

	private static IconImageSet Source(int size) => new([IconImage.FromPng(IcnsTestHelpers.Pattern(size, 7))]);

	private static string MakeBundle(TemporaryFolder directory, byte[]? plist = null)
	{
		string bundle = directory.GetFilePath("Test.app");

		Directory.CreateDirectory(Path.Combine(bundle, "Contents", "MacOS"));
		File.WriteAllText(Path.Combine(path1: bundle, path2: "Contents", path3: "MacOS", path4: "Test"), "binary");
		File.WriteAllBytes(Path.Combine(bundle, "Contents", "Info.plist"), plist ?? Encoding.UTF8.GetBytes(InfoPlistWriterTests.Sample));

		return bundle;
	}

	private async Task AssertPropertyListIsLeftAloneAsync(TemporaryFolder directory, byte[] plist)
	{
		string bundle = MakeBundle(directory, plist);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.UnsupportedPropertyList, result.Outcome, result.Message);
		Assert.IsEmpty(result.WrittenPaths);
		Assert.IsFalse(Directory.Exists(Path.Combine(bundle, "Contents", "Resources")));
		Assert.AreSequenceEqual(plist, await File.ReadAllBytesAsync(Path.Combine(bundle, "Contents", "Info.plist"), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task WriteAsync_AOne024PixelSource_WritesAnIcnsWithEverySizeAndSetsTheIconFile()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(1024), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.Written, result.Outcome, result.Message);
		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(IconTargetKind.MacOSBundle, result.Kind);
		Assert.IsEmpty(result.MissingSizes);

		string icnsPath = Path.Combine(path1: bundle, path2: "Contents", path3: "Resources", path4: "AppIcon.icns");
		string plistPath = Path.Combine(bundle, "Contents", "Info.plist");

		Assert.AreSequenceEqual([Path.GetFullPath(icnsPath), Path.GetFullPath(plistPath)], [.. result.WrittenPaths]);

		byte[] icns = await File.ReadAllBytesAsync(icnsPath, TestContext.CancellationToken);
		IcnsDecodeResult decoded = IcnsCodec.Decode(icns);

		Assert.AreSequenceEqual(s_allSizes, [.. decoded.Images.Select(image => image.Width)]);
		Assert.IsEmpty(decoded.SkippedTypes);

		foreach (IconImage image in decoded.Images)
			Assert.AreEqual(image.Width, image.Decode().Width);

		foreach ((string type, byte[] data) in IcnsTestHelpers.Parse(icns))
			Assert.AreEqual(PngCodec.Decode(data).GetImage().Width, IcnsTypeTable.PngTypes.First(entry => entry.Type == type).Size, type);

		string plist = await File.ReadAllTextAsync(plistPath, TestContext.CancellationToken);

		Assert.AreEqual(
			InfoPlistWriterTests.Sample.Replace(
				"\t</array>\n</dict>",
				"\t</array>\n\t<key>CFBundleIconFile</key>\n\t<string>AppIcon</string>\n</dict>",
				StringComparison.Ordinal
			),

			plist
		);

		Assert.AreEqual(
			"binary",
			await File.ReadAllTextAsync(Path.Combine(path1: bundle, path2: "Contents", path3: "MacOS", path4: "Test"), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task WriteAsync_ADamagedImageOfASizeTheFileNeeds_ReportsFailedAndWritesNothing()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);

		var source = new IconImageSet([
			IconImage.FromPng(IcnsTestHelpers.Pattern(1024, 7)),
			new IconImage(width: 16, height: 16, bitsPerPixel: 32, data: new byte[] { 1, 2, 3, 4, 5 }),
		]);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, source, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.Failed, result.Outcome);
		Assert.Contains("16 pixels", result.Message!);
		Assert.IsInstanceOfType<InvalidDataException>(result.Exception);
		Assert.IsEmpty(result.WrittenPaths);
		Assert.IsFalse(Directory.Exists(Path.Combine(bundle, "Contents", "Resources")));

		Assert.AreEqual(
			InfoPlistWriterTests.Sample,
			await File.ReadAllTextAsync(Path.Combine(bundle, "Contents", "Info.plist"), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task WriteAsync_ASource256PixelsWide_ReportsTheLargerSizesAsMissing()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.WrittenWithMissingSizes, result.Outcome);
		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual([512, 1024], [.. result.MissingSizes]);

		Assert.AreSequenceEqual(
			[16, 32, 64, 128, 256],

			[
				.. IcnsCodec
					.Decode(
						await File.ReadAllBytesAsync(
							Path.Combine(path1: bundle, path2: "Contents", path3: "Resources", path4: "AppIcon.icns"),
							TestContext.CancellationToken
						)
					)
					.Images.Select(image => image.Width),
			]
		);
	}

	[TestMethod]
	public async Task WriteAsync_WithUpscalingAllowed_FillsTheMissingSizesAndReportsThem()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(
			bundlePath: bundle,
			source: Source(256),
			options: new AppBundleIconOptions { AllowUpscaling = true },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.Written, result.Outcome);
		Assert.IsEmpty(result.MissingSizes);
		Assert.AreSequenceEqual([512, 1024], [.. result.UpscaledSizes]);
	}

	[TestMethod]
	public async Task WriteAsync_ACustomNameAndSizes_AreUsedForTheFileAndTheKey()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(
			bundlePath: bundle,
			source: Source(512),
			options: new AppBundleIconOptions { IconFileName = "Custom Icon", Sizes = [32, 128] },
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(result.Succeeded);

		string icnsPath = Path.Combine(path1: bundle, path2: "Contents", path3: "Resources", path4: "Custom Icon.icns");

		Assert.AreSequenceEqual(
			[32, 128],
			[.. IcnsCodec.Decode(await File.ReadAllBytesAsync(icnsPath, TestContext.CancellationToken)).Images.Select(image => image.Width)]
		);

		Assert.Contains(
			"<string>Custom Icon</string>",
			await File.ReadAllTextAsync(Path.Combine(bundle, "Contents", "Info.plist"), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task WriteAsync_ASecondRun_WritesOnlyTheIconFileBecauseThePlistAlreadyNamesIt()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);

		await AppBundleIconWriter.WriteAsync(bundle, Source(512), cancellationToken: TestContext.CancellationToken);
		IconTargetResult second = await AppBundleIconWriter.WriteAsync(bundle, Source(512), cancellationToken: TestContext.CancellationToken);

		Assert.HasCount(1, second.WrittenPaths);
		Assert.EndsWith("AppIcon.icns", second.WrittenPaths[0]);
	}

	[TestMethod]
	public async Task WriteAsync_ABinaryPropertyList_IsReportedAndNothingIsWritten()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		byte[] binary = [.. "bplist00"u8.ToArray(), 1, 2, 3];
		string bundle = MakeBundle(directory, binary);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.BinaryPropertyList, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.IsEmpty(result.WrittenPaths);
		Assert.IsFalse(Directory.Exists(Path.Combine(bundle, "Contents", "Resources")));
		Assert.AreSequenceEqual(binary, await File.ReadAllBytesAsync(Path.Combine(bundle, "Contents", "Info.plist"), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListInUtf16_IsReportedUnsupportedAndNothingIsWritten()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		byte[] utf16 =
		[
			.. Encoding.Unicode.GetPreamble(),
			.. Encoding.Unicode.GetBytes(InfoPlistWriterTests.Sample.Replace("UTF-8", "UTF-16", StringComparison.Ordinal)),
		];

		await AssertPropertyListIsLeftAloneAsync(directory, utf16);
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListWithBytesThatAreNoUtf8_IsReportedUnsupportedAndNothingIsWritten()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		byte[] latin1 = Encoding.Latin1.GetBytes(InfoPlistWriterTests.Sample.Replace("Test</string>", "Café</string>", StringComparison.Ordinal));

		await AssertPropertyListIsLeftAloneAsync(directory, latin1);
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListThatDeclaresAnotherEncoding_IsReportedUnsupportedAndNothingIsWritten()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		await AssertPropertyListIsLeftAloneAsync(
			directory,
			Encoding.ASCII.GetBytes(InfoPlistWriterTests.Sample.Replace("UTF-8", "ISO-8859-1", StringComparison.Ordinal))
		);
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListWithAnUtf8DeclarationInAnyCase_IsWritten()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		string bundle = MakeBundle(
			directory,
			Encoding.UTF8.GetBytes(InfoPlistWriterTests.Sample.Replace("encoding=\"UTF-8\"", "encoding = 'utf-8'", StringComparison.Ordinal))
		);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.WrittenWithMissingSizes, result.Outcome, result.Message);
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListWithNonAsciiText_KeepsItsBytesOutsideTheNewKey()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		string text = InfoPlistWriterTests.Sample.Replace("Test</string>", "Café テスト</string>", StringComparison.Ordinal);
		string bundle = MakeBundle(directory, Encoding.UTF8.GetBytes(text));

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded, result.Message);

		string written = await File.ReadAllTextAsync(Path.Combine(bundle, "Contents", "Info.plist"), Encoding.UTF8, TestContext.CancellationToken);

		Assert.AreEqual(
			text.Replace(
				"\t</array>\n</dict>",
				"\t</array>\n\t<key>CFBundleIconFile</key>\n\t<string>AppIcon</string>\n</dict>",
				StringComparison.Ordinal
			),

			written
		);
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListThatIsNoXmlDictionary_IsReportedAndLeftAlone()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory, "not a plist"u8.ToArray());

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.UnsupportedPropertyList, result.Outcome);
		Assert.IsFalse(Directory.Exists(Path.Combine(bundle, "Contents", "Resources")));
	}

	[TestMethod]
	public async Task WriteAsync_ABundleWithoutAnInfoPlist_IsReported()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);
		File.Delete(Path.Combine(bundle, "Contents", "Info.plist"));

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.InfoPlistMissing, result.Outcome);
	}

	[TestMethod]
	public async Task WriteAsync_AMissingBundle_IsReported()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(
			directory.GetFilePath("Nope.app"),
			Source(256),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.TargetNotFound, result.Outcome);
	}

	[TestMethod]
	public async Task WriteAsync_ASourceWithoutASquareImage_ReportsNoImagesAndWritesNothing()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);

		var source = new IconImageSet([
			new IconImage(width: 64, height: 32, bitsPerPixel: 32, data: PngCodec.Encode(new RasterImage(64, 32, new byte[64 * 32 * 4]))),
		]);

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, source, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.NoImages, result.Outcome);
		Assert.AreSequenceEqual(s_allSizes, [.. result.MissingSizes]);
		Assert.IsFalse(Directory.Exists(Path.Combine(bundle, "Contents", "Resources")));
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListThatNamesAnAssetCatalogIcon_SaysThatItWinsOverTheFile()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		string plist = InfoPlistWriterTests.Sample.Replace(
			"</dict>\n</plist>",
			"\t<key>CFBundleIconName</key>\n\t<string>AppIcon</string>\n</dict>\n</plist>",
			StringComparison.Ordinal
		);

		string bundle = MakeBundle(directory, Encoding.UTF8.GetBytes(plist));

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.Contains("CFBundleIconName", result.Message!);
	}

	[TestMethod]
	public async Task WriteAsync_APropertyListWithAByteOrderMark_KeepsIt()
	{
		using var directory = new TemporaryFolder("icons-bundle-");

		byte[] withBom = [.. Encoding.UTF8.Preamble.ToArray(), .. Encoding.UTF8.GetBytes(InfoPlistWriterTests.Sample)];
		string bundle = MakeBundle(directory, withBom);

		await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: TestContext.CancellationToken);

		byte[] written = await File.ReadAllBytesAsync(Path.Combine(bundle, "Contents", "Info.plist"), TestContext.CancellationToken);

		Assert.AreSequenceEqual(Encoding.UTF8.Preamble.ToArray(), written[..3]);
		Assert.IsFalse(Encoding.UTF8.GetString(written, 3, written.Length - 3).StartsWith('﻿'));
	}

	[TestMethod]
	public async Task WriteAsync_ACanceledToken_ReportsCanceled()
	{
		using var directory = new TemporaryFolder("icons-bundle-");
		string bundle = MakeBundle(directory);
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		IconTargetResult result = await AppBundleIconWriter.WriteAsync(bundle, Source(256), cancellationToken: cancellation.Token);

		Assert.AreEqual(IconTargetOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	[DataRow("a/b")]
	[DataRow("a\\b")]
	[DataRow("name.icns")]
	[DataRow("a:b")]
	public void Options_AnIconFileNameThatIsNoPlainName_ThrowsArgumentException(string name) =>
		Assert.ThrowsExactly<ArgumentException>(() => _ = new AppBundleIconOptions { IconFileName = name });

	[TestMethod]
	public void Options_NoSizesOrASizeTheFormatLacks_ThrowsArgumentException()
	{
		Assert.ThrowsExactly<ArgumentException>(() => _ = new AppBundleIconOptions { Sizes = [] });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new AppBundleIconOptions { Sizes = [48] });
	}

	[TestMethod]
	public void Default_UsesAppIconAndEverySize()
	{
		Assert.AreEqual("AppIcon", AppBundleIconOptions.Default.IconFileName);
		Assert.AreSequenceEqual(s_allSizes, [.. AppBundleIconOptions.Default.Sizes]);
		Assert.IsFalse(AppBundleIconOptions.Default.AllowUpscaling);
	}

	[TestMethod]
	public async Task WriteAsync_ABlankPath_ThrowsArgumentException()
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			AppBundleIconWriter.WriteAsync(" ", Source(16), cancellationToken: TestContext.CancellationToken)
		);
	}
}
