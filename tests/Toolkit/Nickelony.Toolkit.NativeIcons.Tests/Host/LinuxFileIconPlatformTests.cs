using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the lookup of a file icon on Linux against a desktop built in a temporary folder: a MIME database,
/// themes and settings.
/// </summary>
[TestClass]
public sealed class LinuxFileIconPlatformTests : IDisposable
{
	private const string GsettingsCommand = "gsettings get org.gnome.desktop.interface icon-theme";

	private readonly DesktopTreeTestHost _tree = new();
	private readonly ScriptedProcessRunner _runner = new();

	public void Dispose() => _tree.Dispose();

	private XdgRoots Roots() => _tree.Roots with { PixmapsFolder = Path.Combine(_tree.SystemData, "pixmaps") };

	private LinuxFileIconPlatform Platform() => new(Roots(), _ => null, _runner);

	private FileIconResult Get(string path, int size = 48, bool allowVector = true) =>
		Platform().Get(filePath: path, sizeKind: FileIconService.NearestKind(size), pixelSize: size, allowVector);

	private void WriteMimeDatabase() =>
		_tree.Write(Path.Combine("usr-share", "mime", "globs2"), "50:text/plain:*.txt\n50:image/png:*.png\n50:application/x-prj2:*.prj2\n");

	private string WritePng(string theme, string directory, string name, int size, string dataFolder = "usr-share") =>
		_tree.WriteBytes(Path.Combine(dataFolder, "icons", theme, directory, $"{name}.png"), PngCodec.Encode(IcnsTestHelpers.Pattern(size, size)));

	[TestMethod]
	public void Get_ADocumentWhoseTypeTheThemeKnows_ReturnsTheIconOfTheNearestSize()
	{
		WriteMimeDatabase();
		_runner.Answer(GsettingsCommand, 0, "'Adwaita'\n");
		_tree.WriteTheme("usr-share", "Adwaita", string.Empty, "16x16/mimetypes|Fixed|16", "48x48/mimetypes|Fixed|48", "256x256/mimetypes|Fixed|256");
		WritePng(theme: "Adwaita", directory: "16x16/mimetypes", name: "text-plain", size: 16);
		string expected = WritePng(theme: "Adwaita", directory: "48x48/mimetypes", name: "text-plain", size: 48);
		WritePng(theme: "Adwaita", directory: "256x256/mimetypes", name: "text-plain", size: 256);

		FileIconResult result = Get(_tree.Write("notes.txt", "hello"), size: 48);

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome, result.Message);
		Assert.AreEqual(48, result.Image!.Width);
		Assert.AreSequenceEqual(File.ReadAllBytes(expected), result.Image.Data.ToArray());
	}

	[TestMethod]
	public void Get_ATypeThatTheThemeNamesOnlyGenerically_ReturnsTheGenericIcon()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/mimetypes|Fixed|48");
		string generic = WritePng(theme: "hicolor", directory: "48x48/mimetypes", name: "image-x-generic", size: 48);

		FileIconResult result = Get(_tree.Write("picture.png", "x"));

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreSequenceEqual(File.ReadAllBytes(generic), result.Image!.Data.ToArray());
	}

	[TestMethod]
	public void Get_AFolder_ReturnsTheFolderIcon()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/places|Fixed|48");
		WritePng(theme: "hicolor", directory: "48x48/places", name: "folder", size: 48);

		FileIconResult result = Get(Directory.CreateDirectory(Path.Combine(_tree.Home, "docs")).FullName);

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreEqual(48, result.Image!.Height);
	}

	[TestMethod]
	public void Get_ATypeIconThatOnlyExistsAsSvg_ReturnsTheVectorWhenAllowed()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "scalable/mimetypes|Scalable|64|8|512");
		_tree.Write(Path.Combine("usr-share", "icons", "hicolor", "scalable", "mimetypes", "text-plain.svg"), "<svg/>");

		FileIconResult result = Get(_tree.Write("notes.txt", "hello"));

		Assert.AreEqual(FileIconOutcome.FoundVector, result.Outcome);
		Assert.IsNull(result.Image);
		Assert.AreSequenceEqual("<svg/>"u8.ToArray(), result.Svg!.Value.ToArray());
	}

	[TestMethod]
	public void Get_AThemeWithOnlyAnSvgAndAHicolorPng_ReturnsTheVectorOfTheThemeWhenVectorsAreAllowed()
	{
		WriteMimeDatabase();
		_runner.Answer(GsettingsCommand, 0, "'breeze'\n");

		_tree.WriteTheme("usr-share", "breeze", "hicolor", "scalable/mimetypes|Scalable|64|8|512");
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/mimetypes|Fixed|48");

		_tree.Write(Path.Combine("usr-share", "icons", "breeze", "scalable", "mimetypes", "text-plain.svg"), "<svg id='breeze'/>");

		string hicolor = WritePng(theme: "hicolor", directory: "48x48/mimetypes", name: "text-plain", size: 48);
		string notes = _tree.Write("notes.txt", "hello");

		FileIconResult vector = Get(notes);
		FileIconResult raster = Get(notes, allowVector: false);

		Assert.AreEqual(FileIconOutcome.FoundVector, vector.Outcome, vector.Message);
		Assert.AreSequenceEqual("<svg id='breeze'/>"u8.ToArray(), vector.Svg!.Value.ToArray());
		Assert.AreEqual(FileIconOutcome.Found, raster.Outcome, raster.Message);
		Assert.AreSequenceEqual(File.ReadAllBytes(hicolor), raster.Image!.Data.ToArray());
	}

	[TestMethod]
	public void Get_AThemeSvgForTheTypeAndALoosePixmap_ReturnsTheThemeSvgBecausePixmapsComeLast()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "scalable/mimetypes|Scalable|64|8|512");
		_tree.Write(Path.Combine("usr-share", "icons", "hicolor", "scalable", "mimetypes", "text-plain.svg"), "<svg/>");
		_tree.WriteBytes(Path.Combine("usr-share", "pixmaps", "text-plain.png"), PngCodec.Encode(IcnsTestHelpers.Pattern(32, 1)));

		Assert.AreEqual(FileIconOutcome.FoundVector, Get(_tree.Write("notes.txt", "hello")).Outcome);
	}

	[TestMethod]
	public void Get_WhenVectorsAreRefused_GoesOnToTheNextIconNameInsteadOfAnSvg()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "scalable/mimetypes|Scalable|64|8|512", "48x48/mimetypes|Fixed|48");
		_tree.Write(Path.Combine("usr-share", "icons", "hicolor", "scalable", "mimetypes", "text-plain.svg"), "<svg/>");
		string generic = WritePng(theme: "hicolor", directory: "48x48/mimetypes", name: "text-x-generic", size: 48);

		FileIconResult result = Get(_tree.Write("notes.txt", "hello"), allowVector: false);

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreSequenceEqual(File.ReadAllBytes(generic), result.Image!.Data.ToArray());
	}

	[TestMethod]
	public void Get_ALooseFileInThePixmapsFolder_IsTheLastResort()
	{
		WriteMimeDatabase();
		_tree.WriteBytes(Path.Combine("usr-share", "pixmaps", "text-plain.png"), PngCodec.Encode(IcnsTestHelpers.Pattern(32, 1)));

		FileIconResult result = Get(_tree.Write("notes.txt", "hello"));

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreEqual(32, result.Image!.Width);
	}

	[TestMethod]
	public void Get_ADamagedPng_IsSkippedForTheNextCandidate()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/mimetypes|Fixed|48");
		_tree.Write(Path.Combine("usr-share", "icons", "hicolor", "48x48", "mimetypes", "text-plain.png"), "not a png");
		string generic = WritePng(theme: "hicolor", directory: "48x48/mimetypes", name: "text-x-generic", size: 48);

		FileIconResult result = Get(_tree.Write("notes.txt", "hello"));

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreSequenceEqual(File.ReadAllBytes(generic), result.Image!.Data.ToArray());
	}

	[TestMethod]
	[DataRow(0x80000000u, 1u)]
	[DataRow(0xFFFFFFFFu, 0xFFFFFFFFu)]
	public void Get_APngWhoseHeaderStatesAnImpossibleSize_IsSkippedForTheNextCandidate(uint width, uint height)
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/mimetypes|Fixed|48");

		_tree.WriteBytes(
			Path.Combine("usr-share", "icons", "hicolor", "48x48", "mimetypes", "text-plain.png"),
			PngTestHelpers.HeaderOnly(width, height)
		);

		string generic = WritePng(theme: "hicolor", directory: "48x48/mimetypes", name: "text-x-generic", size: 48);

		FileIconResult result = Get(_tree.Write("notes.txt", "hello"));

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreSequenceEqual(File.ReadAllBytes(generic), result.Image!.Data.ToArray());
	}

	[TestMethod]
	public void Get_AThemePngLargerThanAnIconCanBe_IsSkippedForTheNextCandidateWithoutDecodingIt()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/mimetypes|Fixed|48");
		_tree.WriteBytes(Path.Combine("usr-share", "icons", "hicolor", "48x48", "mimetypes", "text-plain.png"), PngTestHelpers.DecompressionBomb());

		string generic = WritePng(theme: "hicolor", directory: "48x48/mimetypes", name: "text-x-generic", size: 48);
		string notes = _tree.Write("notes.txt", "hello");

		long before = GC.GetAllocatedBytesForCurrentThread();

		FileIconResult result = Get(notes);

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome);
		Assert.AreSequenceEqual(File.ReadAllBytes(generic), result.Image!.Data.ToArray());
		Assert.IsLessThan(8L << 20, allocated, $"The lookup allocated {allocated:N0} bytes.");
	}

	[TestMethod]
	public void Get_AThemePngWithinTheSizeAskedFor_IsReadEvenWhenItExceedsTheUsualIconSize()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "2000x2000/mimetypes|Fixed|2000");

		_tree.WriteBytes(
			Path.Combine("usr-share", "icons", "hicolor", "2000x2000", "mimetypes", "text-plain.png"),
			PngTestHelpers.ZeroImage(2000, 2000)
		);

		FileIconResult result = Get(_tree.Write("notes.txt", "hello"), size: 2000);

		Assert.AreEqual(FileIconOutcome.Found, result.Outcome, result.Message);
		Assert.AreEqual(2000, result.Image!.Width);
	}

	[TestMethod]
	public void Get_ATypeNoThemeHasAnIconFor_ReturnsNoIconNamingTheType()
	{
		WriteMimeDatabase();
		_tree.WriteTheme("usr-share", "hicolor", string.Empty, "48x48/mimetypes|Fixed|48");

		FileIconResult result = Get(_tree.Write("data.prj2", "x"));

		Assert.AreEqual(FileIconOutcome.NoIcon, result.Outcome);
		Assert.Contains("application/x-prj2", result.Message!);
	}

	[TestMethod]
	public void Get_APathThatDoesNotExist_ReturnsNotFound()
	{
		FileIconResult result = Get(Path.Combine(_tree.Home, "nope.txt"));
		Assert.AreEqual(FileIconOutcome.NotFound, result.Outcome);
	}

	[TestMethod]
	public void Get_TheThemeSetting_IsReadOnceAndKept()
	{
		WriteMimeDatabase();
		_runner.Answer(GsettingsCommand, 0, "'Adwaita'\n");
		_tree.WriteTheme("usr-share", "Adwaita", string.Empty, "48x48/mimetypes|Fixed|48");
		WritePng(theme: "Adwaita", directory: "48x48/mimetypes", name: "text-plain", size: 48);
		LinuxFileIconPlatform platform = Platform();

		_ = platform.Get(filePath: _tree.Write("a.txt", "x"), sizeKind: FileIconSizeKind.ExtraLarge, pixelSize: 48, allowVector: true);
		_ = platform.Get(filePath: _tree.Write("b.txt", "x"), sizeKind: FileIconSizeKind.ExtraLarge, pixelSize: 48, allowVector: true);

		Assert.AreEqual(1, _runner.CommandLines.Count(line => line == GsettingsCommand));
	}
}
