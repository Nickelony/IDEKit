using System.Xml.Linq;
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.NativeIcons;

namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>
/// Covers the desktop entry, the MIME package and the tool calls of an association, against scripted tools so the suite
/// runs on every platform.
/// </summary>
[TestClass]
public sealed class LinuxFileAssociationPlatformTests
{
	private const string Identifier = "Tomb_Editor.prj2";
	private const string DesktopId = "Tomb_Editor.prj2.desktop";
	private const string MimeType = "application/x-tomb_editor.prj2";

	private readonly string _dataHome = Path.Combine(Path.GetTempPath(), $"nickelony-assoc-{Guid.NewGuid():N}");
	private readonly ScriptedProcessRunner _runner = new();

	public required TestContext TestContext { get; set; }

	[TestCleanup]
	public void DeleteDataHome()
	{
		if (Directory.Exists(_dataHome))
			Directory.Delete(_dataHome, recursive: true);
	}

	private LinuxFileAssociationPlatform Platform(params string[] systemDataDirectories) => new(_dataHome, _runner, systemDataDirectories);

	private string DesktopPath => Path.Combine(_dataHome, "applications", DesktopId);

	private string PackagePath => Path.Combine(path1: _dataHome, path2: "mime", path3: "packages", path4: $"{Identifier}.xml");

	[TestMethod]
	public void Set_AFreshDataHome_WritesTheDesktopEntryAndTheMimePackage()
	{
		FileAssociationResult result = Platform().Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);

		string[] entry = File.ReadAllLines(DesktopPath);

		Assert.AreEqual("[Desktop Entry]", entry[0]);
		Assert.Contains($"Exec={LinuxFileAssociationPlatform.QuoteExec(FileAssociationTestHelpers.Executable).Replace("\\", "\\\\")} %f", entry);
		Assert.Contains($"MimeType={MimeType};", entry);
		Assert.Contains("NoDisplay=true", entry);
		Assert.Contains($"Icon={FileAssociationTestHelpers.Icon.Replace("\\", "\\\\")}", entry);
		Assert.Contains("Name=Tomb Editor", entry);

		XNamespace ns = "http://www.freedesktop.org/standards/shared-mime-info";
		XElement type = XDocument.Load(PackagePath).Root!.Element(ns + "mime-type")!;

		Assert.AreEqual(MimeType, (string?)type.Attribute("type"));
		Assert.AreEqual("*.prj2", (string?)type.Element(ns + "glob")!.Attribute("pattern"));
		Assert.AreEqual("TombEditor Project File", type.Element(ns + "comment")!.Value);
	}

	[TestMethod]
	public void Set_AFreshDataHome_RegistersTheTypeThenMakesTheEntryTheDefault()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request());

		Assert.AreSequenceEqual(
			[
				$"update-mime-database {Path.Combine(_dataHome, "mime")}",
				$"update-desktop-database {Path.Combine(_dataHome, "applications")}",
				$"xdg-mime query default {MimeType}",
				$"xdg-mime default {DesktopId} {MimeType}",
			],

			_runner.CommandLines
		);
	}

	[TestMethod]
	public void Set_WithoutAnIconPath_WritesNoIconKey()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request(withIcon: false));
		Assert.DoesNotContain("Icon=", File.ReadAllText(DesktopPath));
	}

	[TestMethod]
	public void Set_WithAnIconName_WritesTheNameAndNotThePath()
	{
		FileAssociationRequest request = FileAssociationTestHelpers.Request() with { IconName = "tomb-editor" };

		_ = Platform().Set(request);

		string[] entry = File.ReadAllLines(DesktopPath);

		Assert.Contains("Icon=tomb-editor", entry);
		Assert.HasCount(1, entry.Where(line => line.StartsWith("Icon=", StringComparison.Ordinal)).ToArray());
	}

	[TestMethod]
	public async Task Set_WithTheNameOfAnIconThemeTree_NamesTheIconThatTheWriterLaidOut()
	{
		var source = new IconImageSet([IconImage.FromPng(new RasterImage(64, 64, new byte[64 * 64 * 4]))]);

		IconTargetResult written = await IconThemeWriter.WriteAsync(
			prefixFolderPath: Path.Combine(_dataHome, "prefix"),
			iconName: "tomb-editor",
			source,
			options: new IconThemeOptions { Sizes = [32, 64] },
			cancellationToken: TestContext.CancellationToken
		);

		_ = Platform().Set(FileAssociationTestHelpers.Request() with { IconName = "tomb-editor" });

		string iconName = File.ReadAllLines(DesktopPath).Single(line => line.StartsWith("Icon=", StringComparison.Ordinal))["Icon=".Length..];

		Assert.IsTrue(written.Succeeded);
		Assert.AreEqual("tomb-editor", iconName);
		Assert.IsTrue(written.WrittenPaths.All(file => Path.GetFileNameWithoutExtension(file) == iconName));
		Assert.IsTrue(File.Exists(Path.Combine(_dataHome, "prefix", "share", "icons", "hicolor", "64x64", "apps", $"{iconName}.png")));
	}

	[TestMethod]
	public void Set_WithOnlyAnIconName_WritesTheName()
	{
		FileAssociationRequest request = FileAssociationTestHelpers.Request(withIcon: false) with { IconName = "org.example.Tomb_Editor" };

		_ = Platform().Set(request);

		Assert.Contains("Icon=org.example.Tomb_Editor", File.ReadAllLines(DesktopPath));
	}

	[TestMethod]
	public void Set_WhenTheFilesExistAndTheDefaultIsTheEntry_ReportsUnchangedAndRunsNoWrite()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request());
		_runner.Answer($"xdg-mime query default {MimeType}", 0, $"{DesktopId}\n");
		int before = _runner.CommandLines.Count;

		FileAssociationResult result = Platform().Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Unchanged, result.Outcome);
		Assert.AreSequenceEqual([$"xdg-mime query default {MimeType}"], [.. _runner.CommandLines.Skip(before)]);
	}

	[TestMethod]
	public void Set_WhenAnotherEntryIsTheDefault_AssignsTheEntryWithoutRewritingFiles()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request());
		_runner.Answer($"xdg-mime query default {MimeType}", 0, "other.desktop\n");
		int before = _runner.CommandLines.Count;

		FileAssociationResult result = Platform().Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);

		Assert.AreSequenceEqual(
			[$"xdg-mime query default {MimeType}", $"xdg-mime default {DesktopId} {MimeType}"],
			[.. _runner.CommandLines.Skip(before)]
		);
	}

	[TestMethod]
	public void Set_WhenXdgMimeIsMissing_ReportsFailedAndNamesTheTool()
	{
		_runner.Missing($"xdg-mime default {DesktopId} {MimeType}");

		FileAssociationResult result = Platform().Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Failed, result.Outcome);
		Assert.Contains("xdg-mime could not start", result.Message!);
		Assert.IsInstanceOfType<FileNotFoundException>(result.Exception);
	}

	[TestMethod]
	public void Set_WhenTheMimeDatabaseUpdateFails_ReportsFailedBeforeTheDefaultIsAssigned()
	{
		_runner.Answer($"update-mime-database {Path.Combine(_dataHome, "mime")}", 3);

		FileAssociationResult result = Platform().Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Failed, result.Outcome);
		Assert.DoesNotContain(commandLine => commandLine.StartsWith("xdg-mime default", StringComparison.Ordinal), _runner.CommandLines);
	}

	[TestMethod]
	public void Set_AnExecutableWithSpecialCharacters_QuotesAndEscapesTheExecKey()
	{
		string executable = Path.Combine(path1: Path.GetTempPath(), path2: "100%", path3: "my $app", path4: "tomb.exe");

		_ = Platform().Set(FileAssociationTestHelpers.Request(executable: executable));

		string exec = File.ReadAllLines(Path.Combine(_dataHome, "applications", "tomb.prj2.desktop"))
			.Single(line => line.StartsWith("Exec=", StringComparison.Ordinal));

		Assert.Contains("100%%", exec);
		Assert.Contains("my \\\\$app", exec);
	}

	[TestMethod]
	public void Set_ADescriptionWithMarkup_IsEscapedInTheMimePackage()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request(description: "Rock & <Roll>"));

		XNamespace ns = "http://www.freedesktop.org/standards/shared-mime-info";
		Assert.AreEqual("Rock & <Roll>", XDocument.Load(PackagePath).Root!.Element(ns + "mime-type")!.Element(ns + "comment")!.Value);
	}

	[TestMethod]
	public void Clear_AnAssociationThatWasSet_RemovesBothFilesAndUpdatesTheDatabases()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request());
		int before = _runner.CommandLines.Count;

		FileAssociationResult result = Platform().Clear(".prj2", FileAssociationTestHelpers.Executable, Identifier);

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.IsFalse(File.Exists(DesktopPath));
		Assert.IsFalse(File.Exists(PackagePath));

		Assert.AreSequenceEqual(
			[$"update-mime-database {Path.Combine(_dataHome, "mime")}", $"update-desktop-database {Path.Combine(_dataHome, "applications")}"],
			[.. _runner.CommandLines.Skip(before)]
		);
	}

	[TestMethod]
	public void Clear_OneExtension_LeavesTheFilesOfAnother()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request(".prj2"));
		_ = Platform().Set(FileAssociationTestHelpers.Request(".wad2"));

		_ = Platform().Clear(".prj2", FileAssociationTestHelpers.Executable, Identifier);

		Assert.IsTrue(File.Exists(Path.Combine(path1: _dataHome, path2: "mime", path3: "packages", path4: "Tomb_Editor.wad2.xml")));
		Assert.IsTrue(File.Exists(Path.Combine(_dataHome, "applications", "Tomb_Editor.wad2.desktop")));
	}

	[TestMethod]
	public void Clear_NothingWasSet_ReportsUnchangedAndRunsNoTool()
	{
		FileAssociationResult result = Platform().Clear(".prj2", FileAssociationTestHelpers.Executable, Identifier);

		Assert.AreEqual(FileAssociationOutcome.Unchanged, result.Outcome);
		Assert.IsEmpty(_runner.CommandLines);
	}

	[TestMethod]
	public void Clear_APackageAndAnEntryOfAnotherProgramThatDeclareTheSameGlob_AreLeftAlone()
	{
		string packages = Path.Combine(_dataHome, "mime", "packages");
		string applications = Path.Combine(_dataHome, "applications");

		_ = Directory.CreateDirectory(packages);
		_ = Directory.CreateDirectory(applications);

		string otherPackage = Path.Combine(packages, "code-prj2.xml");
		string otherEntry = Path.Combine(applications, "code-prj2.desktop");

		File.WriteAllText(
			otherPackage,
			"<mime-info xmlns=\"http://www.freedesktop.org/standards/shared-mime-info\"><mime-type type=\"text/x-prj2\"><glob pattern=\"*.prj2\"/></mime-type></mime-info>"
		);

		File.WriteAllText(otherEntry, "[Desktop Entry]\nType=Application\nExec=/usr/bin/code %F\n");

		FileAssociationResult result = Platform().Clear(".prj2", FileAssociationTestHelpers.Executable, Identifier);

		Assert.AreEqual(FileAssociationOutcome.Unchanged, result.Outcome);
		Assert.IsEmpty(_runner.CommandLines);
		Assert.IsTrue(File.Exists(otherPackage));
		Assert.IsTrue(File.Exists(otherEntry));
	}

	[TestMethod]
	public void Clear_AfterASetAndAnotherProgramsFiles_RemovesOnlyTheFilesOfTheIdentifier()
	{
		string applications = Path.Combine(_dataHome, "applications");
		string otherEntry = Path.Combine(applications, "code-prj2.desktop");

		_ = Platform().Set(FileAssociationTestHelpers.Request());
		File.WriteAllText(otherEntry, "[Desktop Entry]\nType=Application\nExec=/usr/bin/code %F\n");

		FileAssociationResult result = Platform().Clear(".prj2", FileAssociationTestHelpers.Executable, Identifier);

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.IsFalse(File.Exists(DesktopPath));
		Assert.IsFalse(File.Exists(PackagePath));
		Assert.IsTrue(File.Exists(otherEntry));
	}

	[TestMethod]
	public void EscapeValue_ALineBreakOrATab_IsEscapedSoItCannotStartAnotherKey() =>
		Assert.AreEqual(@"a\\b\nInjected=1\r\t", LinuxFileAssociationPlatform.EscapeValue("a\\b\nInjected=1\r\t"));

	[TestMethod]
	public void GetAssociatedExecutablePath_WhenTheTypeAndTheDefaultAreKnown_ReadsTheExecKey()
	{
		_ = Platform().Set(FileAssociationTestHelpers.Request());
		_runner.Answer($"xdg-mime query default {MimeType}", 0, $"{DesktopId}\n");

		string probeAnswer = $"{MimeType}\n";

		_runner.AnswerAny("xdg-mime query filetype ", 0, probeAnswer);

		Assert.AreEqual(FileAssociationTestHelpers.Executable, Platform().GetAssociatedExecutablePath(".prj2"));
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_FromASystemDirectory_ReadsTheExecKey()
	{
		string system = Path.Combine(_dataHome, "system");
		_ = Directory.CreateDirectory(Path.Combine(system, "applications"));

		File.WriteAllText(
			Path.Combine(system, "applications", "viewer.desktop"),
			"[Desktop Entry]\nType=Application\nExec=/usr/bin/viewer --open %f\n[Desktop Action x]\nExec=/bin/no\n"
		);

		_runner.AnswerAny("xdg-mime query filetype ", 0, "image/x-demo\n");
		_runner.Answer("xdg-mime query default image/x-demo", 0, "viewer.desktop\n");

		Assert.AreEqual("/usr/bin/viewer", Platform(system).GetAssociatedExecutablePath(".demo"));
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_WhenNoDefaultIsRegistered_ReturnsNull()
	{
		_runner.AnswerAny("xdg-mime query filetype ", 0, "image/x-demo\n");
		Assert.IsNull(Platform().GetAssociatedExecutablePath(".demo"));
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_WhenXdgMimeIsMissing_ReturnsNull()
	{
		_runner.MissingAny("xdg-mime query filetype ");
		Assert.IsNull(Platform().GetAssociatedExecutablePath(".demo"));
	}

	[TestMethod]
	[DataRow("/usr/bin/app", "\"/usr/bin/app\"")]
	[DataRow("/my app/$x", "\"/my app/\\$x\"")]
	[DataRow("/a\"b", "\"/a\\\"b\"")]
	[DataRow("/50%/a", "\"/50%%/a\"")]
	public void QuoteExec_AProgram_QuotesReservedCharactersAndDoublesPercentSigns(string program, string expected) =>
		Assert.AreEqual(expected, LinuxFileAssociationPlatform.QuoteExec(program));
}
