using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Text;
using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the one-call writer end to end: every target from one source on this host, and the targets that cannot take
/// an icon.
/// </summary>
[TestClass]
public sealed class ApplicationIconWriterTests
{
	private static readonly int[] s_windowsSizes = [16, 20, 24, 32, 40, 48, 64, 256];
	private static readonly int[] s_macSizes = [16, 32, 64, 128, 256, 512, 1024];

	public required TestContext TestContext { get; set; }

	private static IconImageSet Source(int size) => new([IconImage.FromPng(IcnsTestHelpers.Pattern(size, 9))]);

	private static byte[] PeFile()
	{
		return PeImageTestHelpers.Build(
			PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1), PeImageTestHelpers.Square(32, 2)]))
		);
	}

	private static string MakeBundle(TemporaryFolder directory, byte[]? plist = null)
	{
		string bundle = directory.GetFilePath("Test.app");

		Directory.CreateDirectory(Path.Combine(bundle, "Contents"));
		File.WriteAllBytes(Path.Combine(bundle, "Contents", "Info.plist"), plist ?? Encoding.UTF8.GetBytes(InfoPlistWriterTests.Sample));

		return bundle;
	}

	private static ApplicationIconRequest EveryTarget(TemporaryFolder directory, IconImageSet source, string executable)
	{
		return new()
		{
			Source = source,
			ExecutablePath = executable,
			IcoFilePath = directory.GetFilePath("app.ico"),
			BundlePath = MakeBundle(directory),
			IcnsFilePath = directory.GetFilePath("app.icns"),
			ThemePrefixFolderPath = directory.GetFilePath("staging"),
			ThemeIconName = "tomb-editor",
		};
	}

	private static string ThemeFile(TemporaryFolder directory, int size) =>
		Path.Combine(directory.Path, "staging", "share", "icons", "hicolor", $"{size}x{size}", "apps", "tomb-editor.png");

	[TestMethod]
	public async Task WriteAsync_OneLargePngForEveryTarget_WritesAnExecutableAnIcoABundleAnIcnsAndALinuxTree()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			EveryTarget(directory, Source(1024), executable),
			TestContext.CancellationToken
		);

		Assert.IsTrue(result.Succeeded);

		Assert.AreSequenceEqual(
			[
				IconTargetKind.WindowsExecutable,
				IconTargetKind.WindowsIconFile,
				IconTargetKind.MacOSBundle,
				IconTargetKind.MacOSIconFile,
				IconTargetKind.LinuxIconTheme,
			],

			[.. result.Targets.Select(target => target.Kind)]
		);

		Assert.IsTrue(
			result.Targets.All(target => target.Outcome == IconTargetOutcome.Written),
			string.Join(", ", result.Targets.Select(target => $"{target.Kind}: {target.Outcome} {target.Message}"))
		);

		// The executable holds the Windows sizes, the bitmaps below 256 pixels and a PNG at 256.
		IconImageSet exeIcon = ExecutableIconReader.Read(await File.ReadAllBytesAsync(executable, TestContext.CancellationToken))!;

		Assert.AreSequenceEqual(s_windowsSizes, [.. exeIcon.Select(image => image.Width).Order()]);
		Assert.IsTrue(exeIcon.Where(image => image.Width < 256).All(image => !image.IsPng));
		Assert.IsTrue(exeIcon.Single(image => image.Width == 256).IsPng);

		// The .ico file holds the same images.
		IconImageSet ico = IcoCodec.Decode(await File.ReadAllBytesAsync(directory.GetFilePath("app.ico"), TestContext.CancellationToken));

		Assert.AreSequenceEqual(s_windowsSizes, [.. ico.Select(image => image.Width).Order()]);

		// The bundle holds an .icns with every size and a plist that names it, and the standalone .icns holds the same sizes.
		IcnsDecodeResult bundleIcns = IcnsCodec.Decode(
			await File.ReadAllBytesAsync(
				Path.Combine(directory.Path, "Test.app", "Contents", "Resources", "AppIcon.icns"),
				TestContext.CancellationToken
			)
		);

		IcnsDecodeResult fileIcns = IcnsCodec.Decode(await File.ReadAllBytesAsync(directory.GetFilePath("app.icns"), TestContext.CancellationToken));

		Assert.AreSequenceEqual(s_macSizes, [.. bundleIcns.Images.Select(image => image.Width)]);
		Assert.AreSequenceEqual(s_macSizes, [.. fileIcns.Images.Select(image => image.Width)]);

		Assert.Contains(
			"<key>CFBundleIconFile</key>",

			await File.ReadAllTextAsync(
				Path.Combine(path1: directory.Path, path2: "Test.app", path3: "Contents", path4: "Info.plist"),
				TestContext.CancellationToken
			)
		);

		// The Linux tree holds a PNG for each default size.
		foreach (int size in new[] { 16, 22, 24, 32, 48, 64, 128, 256, 512 })
			Assert.AreEqual(size, PngCodec.Decode(await File.ReadAllBytesAsync(ThemeFile(directory, size), TestContext.CancellationToken)).GetImage().Width);
	}

	[TestMethod]
	public async Task WriteAsync_TheSameSizeOnEveryTarget_HoldsTheSamePixels()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);
		await ApplicationIconWriter.WriteAsync(EveryTarget(directory, Source(1024), executable), TestContext.CancellationToken);

		byte[] fromIco = IcoCodec
			.Decode(await File.ReadAllBytesAsync(directory.GetFilePath("app.ico"), TestContext.CancellationToken))
			.Single(image => image.Width == 32)
			.Decode()
			.Pixels.ToArray();

		byte[] fromExe = ExecutableIconReader
			.Read(await File.ReadAllBytesAsync(executable, TestContext.CancellationToken))!
			.Single(image => image.Width == 32)
			.Decode()
			.Pixels.ToArray();

		byte[] fromIcns = IcnsCodec
			.Decode(await File.ReadAllBytesAsync(directory.GetFilePath("app.icns"), TestContext.CancellationToken))
			.Images.Single(image => image.Width == 32)
			.Decode()
			.Pixels.ToArray();

		byte[] fromTheme = PngCodec.Decode(await File.ReadAllBytesAsync(ThemeFile(directory, 32), TestContext.CancellationToken)).GetImage().Pixels.ToArray();
		byte[] expected = IcnsTestHelpers.Pattern(1024, 9).Resize(32, 32).Pixels.ToArray();

		Assert.AreSequenceEqual(expected, fromIco);
		Assert.AreSequenceEqual(expected, fromExe);
		Assert.AreSequenceEqual(expected, fromIcns);
		Assert.AreSequenceEqual(expected, fromTheme);
	}

	[TestMethod]
	public async Task WriteAsync_ASource256PixelsWide_ReportsTheLargeSizesOfTheMacAndLinuxTargetsAsMissing()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			EveryTarget(directory, Source(256), executable),
			TestContext.CancellationToken
		);

		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(IconTargetOutcome.Written, result.Targets[0].Outcome);
		Assert.AreEqual(IconTargetOutcome.Written, result.Targets[1].Outcome);
		Assert.AreEqual(IconTargetOutcome.WrittenWithMissingSizes, result.Targets[2].Outcome);
		Assert.AreSequenceEqual([512, 1024], [.. result.Targets[2].MissingSizes]);
		Assert.AreSequenceEqual([512, 1024], [.. result.Targets[3].MissingSizes]);
		Assert.AreSequenceEqual([512], [.. result.Targets[4].MissingSizes]);
	}

	[TestMethod]
	public async Task WriteAsync_WithUpscalingAllowed_FillsTheLargeSizesOfEveryTargetAndReportsThem()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);

		ApplicationIconRequest request = EveryTarget(directory, Source(128), executable) with { AllowUpscaling = true };

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(request, TestContext.CancellationToken);

		Assert.IsTrue(result.Targets.All(target => target.Outcome == IconTargetOutcome.Written));
		Assert.AreSequenceEqual([256], [.. result.Targets[0].UpscaledSizes]);
		Assert.AreSequenceEqual([256, 512, 1024], [.. result.Targets[2].UpscaledSizes]);
		Assert.AreSequenceEqual([256, 512], [.. result.Targets[4].UpscaledSizes]);
	}

	[TestMethod]
	public async Task WriteAsync_UpscalingAllowedByTheBundleOptionsAlone_EnlargesTheMacTargetsOnly()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);

		ApplicationIconRequest request = EveryTarget(directory, Source(128), executable) with
		{
			BundleOptions = new AppBundleIconOptions { AllowUpscaling = true },
		};

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(request, TestContext.CancellationToken);

		Assert.AreEqual(IconTargetOutcome.WrittenWithMissingSizes, result.Targets[0].Outcome);
		Assert.AreSequenceEqual([256], [.. result.Targets[0].MissingSizes]);
		Assert.IsEmpty(result.Targets[0].UpscaledSizes);

		Assert.AreEqual(IconTargetOutcome.Written, result.Targets[2].Outcome);
		Assert.AreSequenceEqual([256, 512, 1024], [.. result.Targets[2].UpscaledSizes]);
		Assert.AreSequenceEqual([256, 512, 1024], [.. result.Targets[3].UpscaledSizes]);

		Assert.AreEqual(IconTargetOutcome.WrittenWithMissingSizes, result.Targets[4].Outcome);
		Assert.AreSequenceEqual([256, 512], [.. result.Targets[4].MissingSizes]);
		Assert.IsEmpty(result.Targets[4].UpscaledSizes);
	}

	[TestMethod]
	public async Task WriteAsync_ATargetThatCannotTakeTheIcon_IsReportedAndTheOthersAreStillWritten()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);

		ApplicationIconRequest request = EveryTarget(directory, Source(512), executable) with
		{
			BundlePath = MakeBundle(directory, [.. "bplist00"u8.ToArray(), 1]),
		};

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(request, TestContext.CancellationToken);

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(IconTargetOutcome.BinaryPropertyList, result.Targets[2].Outcome);
		Assert.IsTrue(new[] { 0, 1, 3, 4 }.All(index => result.Targets[index].Succeeded));
		Assert.IsTrue(File.Exists(ThemeFile(directory, 64)));
	}

	[TestMethod]
	public async Task WriteAsync_ADamagedImageOfASizeOneTargetNeeds_FailsThatTargetAndWritesTheOthers()
	{
		using var directory = new TemporaryFolder("icons-all-");

		var source = new IconImageSet([
			IconImage.FromPng(IcnsTestHelpers.Pattern(1024, 9)),
			new IconImage(width: 16, height: 16, bitsPerPixel: 32, data: new byte[] { 1, 2, 3, 4, 5 }),
		]);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest
			{
				Source = source,
				BundlePath = MakeBundle(directory),
				IcnsFilePath = directory.GetFilePath("app.icns"),
				ThemePrefixFolderPath = directory.GetFilePath("staging"),
				ThemeIconName = "tomb-editor",
				ThemeOptions = new IconThemeOptions { Sizes = [32, 128] },
			},

			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(
			[IconTargetKind.MacOSBundle, IconTargetKind.MacOSIconFile, IconTargetKind.LinuxIconTheme],
			[.. result.Targets.Select(target => target.Kind)]
		);

		Assert.AreEqual(IconTargetOutcome.Failed, result.Targets[0].Outcome, result.Targets[0].Message);
		Assert.AreEqual(IconTargetOutcome.Failed, result.Targets[1].Outcome, result.Targets[1].Message);
		Assert.Contains("16 pixels", result.Targets[1].Message!);
		Assert.IsFalse(File.Exists(directory.GetFilePath("app.icns")));
		Assert.AreEqual(IconTargetOutcome.Written, result.Targets[2].Outcome, result.Targets[2].Message);
		Assert.AreEqual(128, PngCodec.Decode(await File.ReadAllBytesAsync(ThemeFile(directory, 128), TestContext.CancellationToken)).GetImage().Width);
	}

	[TestMethod]
	public async Task WriteAsync_ADamagedImageOfAWindowsSize_FailsTheExecutableAndTheIcoFileAndWritesTheOthers()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);

		byte[] executableBefore = await File.ReadAllBytesAsync(executable, TestContext.CancellationToken);

		var source = new IconImageSet([
			IconImage.FromPng(IcnsTestHelpers.Pattern(1024, 9)),
			new IconImage(width: 16, height: 16, bitsPerPixel: 32, data: new byte[] { 1, 2, 3, 4, 5 }),
		]);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest
			{
				Source = source,
				ExecutablePath = executable,
				IcoFilePath = directory.GetFilePath("app.ico"),
				ThemePrefixFolderPath = directory.GetFilePath("staging"),
				ThemeIconName = "tomb-editor",
				ThemeOptions = new IconThemeOptions { Sizes = [32, 128] },
			},

			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(
			[IconTargetKind.WindowsExecutable, IconTargetKind.WindowsIconFile, IconTargetKind.LinuxIconTheme],
			[.. result.Targets.Select(target => target.Kind)]
		);

		Assert.AreEqual(IconTargetOutcome.Failed, result.Targets[0].Outcome, result.Targets[0].Message);
		Assert.AreEqual(IconTargetOutcome.Failed, result.Targets[1].Outcome, result.Targets[1].Message);
		Assert.Contains("16 by 16 pixels", result.Targets[1].Message!);
		Assert.IsFalse(File.Exists(directory.GetFilePath("app.ico")));
		Assert.AreSequenceEqual(executableBefore, await File.ReadAllBytesAsync(executable, TestContext.CancellationToken));
		Assert.AreEqual(IconTargetOutcome.Written, result.Targets[2].Outcome, result.Targets[2].Message);
		Assert.AreEqual(128, PngCodec.Decode(await File.ReadAllBytesAsync(ThemeFile(directory, 128), TestContext.CancellationToken)).GetImage().Width);
	}

	[TestMethod]
	public async Task WriteAsync_AnExecutableWithNoResourceSection_ReportsNoResourceSection()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeImageTestHelpers.Build(null), TestContext.CancellationToken);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest { Source = Source(256), ExecutablePath = executable },
			TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.NoResourceSection, result.Targets.Single().Outcome);
	}

	[TestMethod]
	public async Task WriteAsync_AResourceDirectoryThatDoesNotStartItsSection_ReportsUnsupportedExecutableAndKeepsTheFile()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");
		ResourceDirectory tree = PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)]));
		byte[] image = PeImageTestHelpers.Build(tree);

		PEHeaders headers = PeImageTestHelpers.Headers(image);
		SectionHeader section = headers.SectionHeaders.Single(header => header.Name == ".rsrc");

		// The tree moves 0x10 bytes into its section, and the third entry of the data directory table, 16 bytes in, names it there.
		byte[] moved = tree.Serialize((uint)(section.VirtualAddress + 0x10));
		int resourceEntry = headers.PEHeaderStartOffset + 112 + 16;

		Assert.IsLessThanOrEqualTo(section.SizeOfRawData, 0x10 + moved.Length);

		moved.CopyTo(image.AsSpan(section.PointerToRawData + 0x10));
		BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(resourceEntry), section.VirtualAddress + 0x10);

		await File.WriteAllBytesAsync(executable, image, TestContext.CancellationToken);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest { Source = Source(256), ExecutablePath = executable },
			TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.UnsupportedExecutable, result.Targets.Single().Outcome, result.Targets.Single().Message);
		Assert.Contains("does not start at the start of its section", result.Targets.Single().Message!);
		Assert.AreSequenceEqual(image, await File.ReadAllBytesAsync(executable, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task WriteAsync_ASignedExecutable_ReportsUnsupportedExecutableAndKeepsTheFile()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");
		byte[] signed = PeImageTestHelpers.Build(
			PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)])),
			new StubPeLayout { Certificate = new byte[16] }
		);

		await File.WriteAllBytesAsync(executable, signed, TestContext.CancellationToken);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest { Source = Source(256), ExecutablePath = executable },
			TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.UnsupportedExecutable, result.Targets.Single().Outcome);
		Assert.Contains("RemoveSignature", result.Targets.Single().Message!);
		Assert.AreSequenceEqual(signed, await File.ReadAllBytesAsync(executable, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task WriteAsync_ASignedExecutableWithRemoveSignature_WritesTheIconAndDropsTheSignature()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(
			executable,
			PeImageTestHelpers.Build(
				PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)])),
				new StubPeLayout { Certificate = new byte[16] }
			),
			TestContext.CancellationToken
		);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest
			{
				Source = Source(256),
				ExecutablePath = executable,
				ExecutableOptions = new ExecutableIconOptions { RemoveSignature = true },
			},
			TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.Written, result.Targets.Single().Outcome, result.Targets.Single().Message);
		Assert.AreEqual(0, PeImageTestHelpers.Headers(await File.ReadAllBytesAsync(executable, TestContext.CancellationToken)).PEHeader!.CertificateTableDirectory.Size);
	}

	[TestMethod]
	public async Task WriteAsync_AFileThatIsNoExecutable_ReportsNotAnExecutableAndKeepsTheFile()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string file = directory.GetFilePath("PLAY.exe");

		await File.WriteAllTextAsync(file, "not a pe file", TestContext.CancellationToken);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest { Source = Source(256), ExecutablePath = file },
			TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.NotAnExecutable, result.Targets.Single().Outcome);
		Assert.AreEqual("not a pe file", await File.ReadAllTextAsync(file, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task WriteAsync_AMissingExecutable_ReportsTargetNotFound()
	{
		using var directory = new TemporaryFolder("icons-all-");

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest { Source = Source(256), ExecutablePath = directory.GetFilePath("nope.exe") },
			TestContext.CancellationToken
		);

		Assert.AreEqual(IconTargetOutcome.TargetNotFound, result.Targets.Single().Outcome);
	}

	[TestMethod]
	public async Task WriteAsync_ExecutableOptions_ChooseTheResourceIds()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);

		await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest
			{
				Source = Source(256),
				ExecutablePath = executable,
				ExecutableOptions = new ExecutableIconOptions { GroupId = 3, FirstImageId = 50 },
				WindowsSizes = [32, 256],
			},

			TestContext.CancellationToken
		);

		SortedDictionary<int, (int Language, int[] ImageIds)> groups = PeImageTestHelpers.Groups(
			await File.ReadAllBytesAsync(executable, TestContext.CancellationToken)
		);

		Assert.AreSequenceEqual([50, 51], groups[3].ImageIds);
	}

	[TestMethod]
	public async Task WriteAsync_ABundleNameAndSizes_AreUsedForTheBundleAndTheStandaloneIcnsFile()
	{
		using var directory = new TemporaryFolder("icons-all-");

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest
			{
				Source = Source(512),
				BundlePath = MakeBundle(directory),
				IcnsFilePath = directory.GetFilePath("custom.icns"),
				BundleOptions = new AppBundleIconOptions { IconFileName = "Custom", Sizes = [32, 128] },
			},

			TestContext.CancellationToken
		);

		Assert.IsTrue(result.Succeeded);
		Assert.IsTrue(File.Exists(Path.Combine(directory.Path, "Test.app", "Contents", "Resources", "Custom.icns")));

		Assert.AreSequenceEqual(
			[32, 128],

			[
				.. IcnsCodec
					.Decode(await File.ReadAllBytesAsync(directory.GetFilePath("custom.icns"), TestContext.CancellationToken))
					.Images.Select(image => image.Width),
			]
		);
	}

	[TestMethod]
	public async Task WriteAsync_ACanceledToken_ReportsCanceledForEveryTarget()
	{
		using var directory = new TemporaryFolder("icons-all-");
		string executable = directory.GetFilePath("PLAY.exe");
		using var cancellation = new CancellationTokenSource();

		await File.WriteAllBytesAsync(executable, PeFile(), TestContext.CancellationToken);
		await cancellation.CancelAsync();

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(EveryTarget(directory, Source(256), executable), cancellation.Token);

		Assert.IsFalse(result.Succeeded);
		Assert.IsTrue(result.Targets.All(target => target.Outcome == IconTargetOutcome.Canceled));
		Assert.IsFalse(File.Exists(directory.GetFilePath("app.ico")));
	}

	[TestMethod]
	public async Task WriteAsync_ARequestWithNoTarget_ThrowsArgumentException()
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			ApplicationIconWriter.WriteAsync(new ApplicationIconRequest { Source = Source(16) }, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task WriteAsync_ALinuxRootWithoutAName_ThrowsArgumentException()
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			ApplicationIconWriter.WriteAsync(
				new ApplicationIconRequest { Source = Source(16), ThemePrefixFolderPath = "root" },
				TestContext.CancellationToken
			)
		);
	}

	[TestMethod]
	[DataRow("ThemeIconName", "bad/name")]
	[DataRow("ThemeIconName", ".hidden")]
	[DataRow("BundlePath", " ")]
	[DataRow("ThemePrefixFolderPath", " ")]
	[DataRow("IcnsFilePath", "")]
	public async Task WriteAsync_AnArgumentOfALaterTargetThatIsInvalid_ThrowsBeforeAnyTargetIsWritten(string property, string value)
	{
		using var directory = new TemporaryFolder("icons-all-");

		string executable = directory.GetFilePath("PLAY.exe");
		byte[] original = PeFile();

		await File.WriteAllBytesAsync(executable, original, TestContext.CancellationToken);

		ApplicationIconRequest request = EveryTarget(directory, Source(1024), executable);

		request = property switch
		{
			"ThemeIconName" => request with { ThemeIconName = value },
			"BundlePath" => request with { BundlePath = value },
			"ThemePrefixFolderPath" => request with { ThemePrefixFolderPath = value },
			_ => request with { IcnsFilePath = value },
		};

		await Assert.ThrowsExactlyAsync<ArgumentException>(() => ApplicationIconWriter.WriteAsync(request, TestContext.CancellationToken));

		Assert.AreSequenceEqual(original, await File.ReadAllBytesAsync(executable, TestContext.CancellationToken));
		Assert.IsFalse(File.Exists(directory.GetFilePath("app.ico")));
		Assert.IsFalse(Directory.Exists(Path.Combine(path1: directory.Path, path2: "Test.app", path3: "Contents", path4: "Resources")));
		Assert.IsFalse(Directory.Exists(directory.GetFilePath("staging")));
	}

	[TestMethod]
	public async Task WriteAsync_ARequestWhoseSourceIsNull_ThrowsArgumentNullBeforeAnyTargetIsWritten()
	{
		using var directory = new TemporaryFolder("icons-all-");

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			ApplicationIconWriter.WriteAsync(
				new ApplicationIconRequest { Source = null!, IcoFilePath = directory.GetFilePath("app.ico") },
				TestContext.CancellationToken
			)
		);

		Assert.IsFalse(File.Exists(directory.GetFilePath("app.ico")));
	}

	[TestMethod]
	public async Task WriteAsync_ANullRequest_ThrowsArgumentNull() =>
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => ApplicationIconWriter.WriteAsync(null!, TestContext.CancellationToken));

	[TestMethod]
	public void WindowsSizes_InvalidValues_Throw()
	{
		Assert.ThrowsExactly<ArgumentException>(() => _ = new ApplicationIconRequest { Source = Source(16), WindowsSizes = [] });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ApplicationIconRequest { Source = Source(16), WindowsSizes = [512] });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ApplicationIconRequest { Source = Source(16), WindowsSizes = [0] });
	}

	[TestMethod]
	public void Succeeded_NoTarget_IsFalse() => Assert.IsFalse(new ApplicationIconResult { Targets = [] }.Succeeded);

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task WriteAsync_ACopyOfAnExecutableWhoseIconTheShellReads_MakesTheShellShowTheNewIconAtEverySize()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The shell belongs to Windows.");

		using var directory = new TemporaryFolder("icons-all-");

		string copy = await ShellExecutableTestHelpers.CopyWithIconAsync(
			directory,
			new IconImageSet([IconImage.FromBitmap(ShellExecutableTestHelpers.Solid(edge: 32, red: 0, green: 255, blue: 0))]),
			TestContext.CancellationToken
		);

		var source = new IconImageSet([IconImage.FromPng(ShellExecutableTestHelpers.Solid(edge: 1024, red: 200, green: 30, blue: 120))]);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest { Source = source, ExecutablePath = copy },
			TestContext.CancellationToken
		);

		Assert.IsTrue(result.Succeeded, result.Targets.Single().Message);
		Assert.IsGreaterThan(0, ShellExecutableTestHelpers.CountIcons(copy));

		var service = new FileIconService();

		foreach (
			FileIconSizeKind size in new[] { FileIconSizeKind.Small, FileIconSizeKind.Large, FileIconSizeKind.ExtraLarge, FileIconSizeKind.Jumbo }
		)
		{
			FileIconResult shell = service.Get(copy, size);

			Assert.AreEqual(FileIconOutcome.Found, shell.Outcome, $"{size}: {shell.Message}");

			(byte red, byte green, byte blue, byte alpha) = ShellExecutableTestHelpers.Center(shell.Image!.Decode());

			Assert.IsTrue(
				Math.Abs(red - 200) <= 3 && Math.Abs(green - 30) <= 3 && Math.Abs(blue - 120) <= 3 && alpha == 255,
				$"The shell shows ({red}, {green}, {blue}, {alpha}) at {size}, not the new icon."
			);
		}
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task WriteAsync_ACopyOfASystemExecutable_StillRunsAndHoldsTheIconOfEverySize()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The system executables are Windows files.");

		string source = Path.Combine(Environment.SystemDirectory, "hostname.exe");

		if (!File.Exists(source))
			Assert.Inconclusive($"{source} does not exist.");

		using var directory = new TemporaryFolder("icons-all-");
		string copy = directory.GetFilePath("hostname.exe");

		File.Copy(source, copy);

		ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(
			new ApplicationIconRequest { Source = Source(1024), ExecutablePath = copy },
			TestContext.CancellationToken
		);

		if (result.Targets.Single().Outcome == IconTargetOutcome.NoResourceSection)
			Assert.Inconclusive("The layout of this system executable has no room for the new resources.");

		Assert.IsTrue(result.Succeeded, result.Targets.Single().Message);
		Assert.AreSequenceEqual(s_windowsSizes, [.. ExecutableIconReader.Read(copy)!.Select(image => image.Width).Order()]);

		using var process = Process.Start(
			new ProcessStartInfo(copy)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				CreateNoWindow = true,
			}
		);

		Assert.IsNotNull(process);
		await process.WaitForExitAsync(TestContext.CancellationToken);
		Assert.AreEqual(0, process.ExitCode);
	}
}
