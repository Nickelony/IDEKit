using Nickelony.CodeKit.Editor.Output;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class OutputLinkScannerTests
{
	private static readonly string s_root = Path.Combine(Path.GetTempPath(), "output-links");
	private static readonly string s_game = Path.Combine(s_root, "src", "Game.cs");
	private static readonly string s_script = Path.Combine(s_root, "scripts", "main.lua");
	private static readonly string s_project = Path.Combine(s_root, "src", "Game.csproj");
	private static readonly string s_spaced = Path.Combine(s_root, "My Project", "Game.cs");
	private static readonly string s_top = Path.Combine(s_root, "Top.cs");

	private static OutputLinkScanner Scanner(params string[] existing)
	{
		HashSet<string> files = new(existing.Select(LocalPath.Normalize), StringComparer.OrdinalIgnoreCase);
		return new OutputLinkScanner(new OutputLinkScannerOptions { Folders = [s_root], FileExists = files.Contains });
	}

	private static OutputFileTarget FileTarget(OutputLink link) => (OutputFileTarget)link.Target;

	[TestMethod]
	public void Scan_ACompilerMessage_LinksTheFileAtTheOneBasedLineAndColumn()
	{
		string line = $"{s_game}(12,5): error CS0103: The name x does not exist";

		OutputLink link = Scanner(s_game).Scan(line).Single();

		Assert.AreEqual(0, link.Range.Offset);
		Assert.AreEqual($"{s_game}(12,5)".Length, link.Range.Length);
		Assert.AreEqual(DocumentUri.FromLocalPath(s_game), FileTarget(link).DocumentUri);
		Assert.AreEqual(new TextPosition(11, 4), FileTarget(link).Position);
	}

	[TestMethod]
	public void Scan_ACompilerMessageWithALineOnly_LinksTheStartOfTheLine()
	{
		OutputLink link = Scanner(s_game).Scan($"{s_game}(9): warning X").Single();
		Assert.AreEqual(new TextPosition(8, 0), FileTarget(link).Position);
	}

	[TestMethod]
	[DataRow("(12,5,12,9)", 11, 4, DisplayName = "a range of line and column pairs")]
	[DataRow("(12,5-14,8)", 11, 4, DisplayName = "a range that ends on another line")]
	[DataRow("(12-14)", 11, 0, DisplayName = "a range of lines")]
	public void Scan_ARangeOfAMessage_LinksTheFileAtTheStartOfTheRange(string place, int line, int character)
	{
		OutputLink link = Scanner(s_game).Scan($"{s_game}{place}: error CS0103").Single();

		Assert.AreEqual($"{s_game}{place}".Length, link.Range.Length);
		Assert.AreEqual(new TextPosition(line, character), FileTarget(link).Position);
	}

	[TestMethod]
	public void Scan_TheSamePlaceInTwoForms_GivesEqualTargets()
	{
		OutputLinkTarget compilerForm = Scanner(s_game).Scan($"{s_game}(12,5): error CS0103").Single().Target;
		OutputLinkTarget linterForm = Scanner(s_game).Scan($"{s_game}:12:5: error").Single().Target;

		Assert.AreEqual(compilerForm, linterForm);
		Assert.AreNotEqual(compilerForm, new OutputFileTarget(DocumentUri.FromLocalPath(s_game), Position: null));
	}

	[TestMethod]
	public void Scan_ARelativeCompilerMessage_ResolvesAgainstTheFolders()
	{
		OutputLink link = Scanner(s_game).Scan(Path.Combine("src", "Game.cs") + "(3,1): error CS1002: ; expected").Single();
		Assert.AreEqual(DocumentUri.FromLocalPath(s_game), FileTarget(link).DocumentUri);
	}

	[TestMethod]
	public void Scan_ADotNetStackFrame_LinksThePathAndTheLineNumber()
	{
		string line = $"   at Game.Run() in {s_game}:line 42";

		OutputLink link = Scanner(s_game).Scan(line).Single();

		Assert.AreEqual(line.IndexOf(s_game, StringComparison.Ordinal), link.Range.Offset);
		Assert.AreEqual($"{s_game}:line 42".Length, link.Range.Length);
		Assert.AreEqual(new TextPosition(41, 0), FileTarget(link).Position);
	}

	[TestMethod]
	public void Scan_AStackFrameOfADeterministicBuild_ResolvesTheSourceRootPrefixAsRelative()
	{
		OutputLink link = Scanner(s_game).Scan("   at Game.Run() in /_/src/Game.cs:line 7").Single();
		Assert.AreEqual(DocumentUri.FromLocalPath(s_game), FileTarget(link).DocumentUri);
	}

	[TestMethod]
	public void Scan_APathWithALineAndColumn_LinksItAsAnInterpreterOrALinterPrintsIt()
	{
		string line = $"{s_script}:3:14: syntax error near end";

		OutputLink link = Scanner(s_script).Scan(line).Single();

		Assert.AreEqual($"{s_script}:3:14".Length, link.Range.Length);
		Assert.AreEqual(new TextPosition(2, 13), FileTarget(link).Position);
	}

	[TestMethod]
	public void Scan_APathAlone_LinksTheFileWithNoPosition()
	{
		OutputLink link = Scanner(s_script).Scan($"wrote {s_script} in 3 ms").Single();
		Assert.IsNull(FileTarget(link).Position);
	}

	[TestMethod]
	public void Scan_AWebAddress_LinksItWithoutTheTrailingPunctuation()
	{
		OutputLink link = Scanner().Scan("see https://example.com/docs/page?x=1, then retry.").Single();

		Assert.AreEqual(new Uri("https://example.com/docs/page?x=1"), ((OutputWebTarget)link.Target).Address);
		Assert.AreEqual("https://example.com/docs/page?x=1".Length, link.Range.Length);
		Assert.AreEqual(4, link.Range.Offset);
	}

	[TestMethod]
	public void Scan_ARelativePathAlone_LinksItWithoutTheFullStopThatEndsTheSentence()
	{
		string relative = Path.Combine("src", "Game.cs");

		OutputLink link = Scanner(s_game).Scan($"wrote {relative}.").Single();

		Assert.AreEqual(6, link.Range.Offset);
		Assert.AreEqual(relative.Length, link.Range.Length);
		Assert.AreEqual(DocumentUri.FromLocalPath(s_game), FileTarget(link).DocumentUri);
		Assert.IsNull(FileTarget(link).Position);
	}

	[TestMethod]
	public void Scan_AQuotedRelativePath_LinksThePathWithoutTheQuotes()
	{
		OutputLink link = Scanner(s_game).Scan("failed in \"src/Game.cs\" twice").Single();

		Assert.AreEqual(11, link.Range.Offset);
		Assert.AreEqual("src/Game.cs".Length, link.Range.Length);
	}

	[TestMethod]
	public void Scan_AFileNameWithNoDirectory_IsNoLink() => Assert.IsEmpty(Scanner(s_top).Scan("see Top.cs for the entry point"));

	[TestMethod]
	public void Scan_AMessageOfABuildThatNamesTheProjectInBrackets_LinksTheFileAndTheProject()
	{
		string line = $"{s_game}(12,5): error CS1002: ; expected [{s_project}]";

		IReadOnlyList<OutputLink> links = Scanner(s_game, s_project).Scan(line);

		Assert.HasCount(2, links);
		Assert.AreEqual(DocumentUri.FromLocalPath(s_project), FileTarget(links[1]).DocumentUri);
		Assert.AreEqual(line.IndexOf(s_project, StringComparison.Ordinal), links[1].Range.Offset);
		Assert.AreEqual(s_project.Length, links[1].Range.Length);
	}

	[TestMethod]
	public void Scan_AStackFrameWithASpaceInThePath_LinksTheWholePath()
	{
		OutputLink link = Scanner(s_spaced).Scan($"   at Game.Run() in {s_spaced}:line 3").Single();

		Assert.AreEqual(DocumentUri.FromLocalPath(s_spaced), FileTarget(link).DocumentUri);
		Assert.AreEqual($"{s_spaced}:line 3".Length, link.Range.Length);
	}

	[TestMethod]
	public void Scan_APathInsideAWebAddress_IsNeverTestedOnDisk()
	{
		List<string> tested = [];

		var scanner = new OutputLinkScanner(
			new OutputLinkScannerOptions
			{
				Folders = [s_root],

				FileExists = path =>
				{
					tested.Add(path);
					return true;
				},
			}
		);

		OutputLink link = scanner.Scan("see https://example.com/docs/page.html").Single();

		Assert.IsInstanceOfType<OutputWebTarget>(link.Target);
		Assert.IsEmpty(tested);
	}

	private static OutputLinkScanner RecordingScanner(List<string> tested, params string[] allowedUncHosts)
	{
		return new(
			new OutputLinkScannerOptions
			{
				Folders = [s_root],
				AllowedUncHosts = allowedUncHosts,

				FileExists = path =>
				{
					tested.Add(path);
					return true;
				},
			}
		);
	}

	[TestMethod]
	[DataRow(@"\\10.255.255.1\share\x.cs(1,1): error", DisplayName = "a compiler message")]
	[DataRow(@"\\evil.example\share\x.h(1,1)", DisplayName = "a compiler message that ends the line")]
	[DataRow("//evil.example/share/x.cs:12", DisplayName = "a path with a line and forward slashes")]
	[DataRow(@"see \\evil.example\share\x.cs here", DisplayName = "a path alone")]
	[DataRow(@"   at Game.Run() in \\evil.example\share\x.cs:line 3", DisplayName = "a stack frame")]
	[DataRow(@"\/evil.example/share\x.cs:3", DisplayName = "mixed separators")]
	[DataRow(@"/_///evil.example/share/x.cs:3", DisplayName = "a source root prefix that hides the separators")]
	[DataRow(@"   at Game.Run() in \\?\UNC\evil.example\share\x.cs:line 3", DisplayName = "an extended UNC path")]
	[DataRow(@"\\.\pipe\x.cs(1,1)", DisplayName = "a device path")]
	[DataRow(@"   at Game.Run() in \\?\C:\x.cs:line 3", DisplayName = "an extended drive path")]
	[DataRow(@"   at Game.Run() in \??\UNC\evil.example\share\x.cs:line 3", DisplayName = "an NT UNC path")]
	[DataRow(@"   at Game.Run() in \??\GLOBALROOT\Device\Mup\evil.example\share\x.cs:line 3", DisplayName = "an NT path through the redirector")]
	[DataRow(@"   at Game.Run() in \??\C:\x.cs:line 3", DisplayName = "an NT drive path")]
	public void Scan_ANetworkOrDevicePathOfAHostThatIsNotAllowed_IsNoLinkAndNeverTestedOnDisk(string line)
	{
		List<string> tested = [];

		Assert.IsEmpty(RecordingScanner(tested, "other.example").Scan(line));
		Assert.IsEmpty(tested);
	}

	[TestMethod]
	public void Scan_AUncPathOfAnAllowedHost_IsTestedAndLinked()
	{
		List<string> tested = [];

		OutputLink link = RecordingScanner(tested, "FILES.example").Scan("//files.example/share/x.cs:12").Single();

		Assert.AreEqual(new TextPosition(11, 0), FileTarget(link).Position);
		Assert.IsTrue(tested.Single().Contains("files.example", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Scan_AnExtendedUncPathOfAnAllowedHost_CountsAsAUncPathOfThatHost()
	{
		List<string> tested = [];

		Assert.HasCount(1, RecordingScanner(tested, "files.example").Scan(@"   at Game.Run() in \\?\UNC\files.example\share\x.cs:line 3"));
		Assert.HasCount(1, tested);
	}

	[TestMethod]
	public void Scan_ADevicePath_IsNoLinkWhateverTheAllowedHostsHold()
	{
		List<string> tested = [];

		Assert.IsEmpty(
			RecordingScanner(tested, ".", "?", "??", "GLOBALROOT", "C:")
				.Scan(@"   at Game.Run() in \??\GLOBALROOT\Device\Mup\files.example\x.cs:line 3")
		);

		Assert.IsEmpty(RecordingScanner(tested, ".", "?", "pipe", "C:").Scan(@"\\.\pipe\x.cs(1,1)"));
		Assert.IsEmpty(RecordingScanner(tested, ".", "?", "pipe", "C:").Scan(@"   at Game.Run() in \\?\C:\x.cs:line 3"));
		Assert.IsEmpty(tested);
	}

	[TestMethod]
	public void Scan_ALocalPath_IsUnaffectedByTheUncGuard()
	{
		List<string> tested = [];

		Assert.HasCount(1, RecordingScanner(tested).Scan($"{s_game}(12,5): error"));
		Assert.HasCount(1, RecordingScanner(tested).Scan("see src/Game.cs:3 for it"));
	}

	[TestMethod]
	public void AllowedUncHosts_IsEmptyByDefault_AndRejectsNull()
	{
		Assert.IsEmpty(OutputLinkScannerOptions.Default.AllowedUncHosts);
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new OutputLinkScannerOptions { AllowedUncHosts = null! });
	}

	[TestMethod]
	public void AllowedUncHosts_ANullEntry_IsRejected() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new OutputLinkScannerOptions { AllowedUncHosts = ["files.example", null!] });

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void AllowedUncHosts_ABlankEntry_IsRejected(string entry) =>
		Assert.ThrowsExactly<ArgumentException>(() => _ = new OutputLinkScannerOptions { AllowedUncHosts = [entry] });

	[TestMethod]
	public void Scan_ARootedPathWithAnEmptyHost_IsNoLinkWhateverTheAllowedHostsHold()
	{
		List<string> tested = [];

		Assert.IsEmpty(RecordingScanner(tested, "files.example").Scan("///x/y.cs:3"));
		Assert.IsEmpty(tested);
	}

	[TestMethod]
	public void Scan_APathOfAFileThatDoesNotExist_IsNoLink()
	{
		Assert.IsEmpty(Scanner().Scan($"{s_game}(12,5): error CS0103"));
		Assert.IsEmpty(Scanner().Scan($"{s_script}:3:14: syntax error"));
	}

	[TestMethod]
	public void Scan_ATimeOfDay_IsNoLink() => Assert.IsEmpty(Scanner(s_game).Scan("started at 12:30:45 and ended 12:31:10"));

	[TestMethod]
	public void Scan_ALinkInsideAWebAddress_BelongsToTheAddressAlone()
	{
		OutputLink link = Scanner(s_script).Scan($"https://example.com/{s_script}:3:14").Single();
		Assert.IsInstanceOfType<OutputWebTarget>(link.Target);
	}

	[TestMethod]
	public void Scan_SeveralLinks_ComeInTheOrderTheyStart()
	{
		string line = $"{s_game}(1,1): see https://example.com/a and {s_script}:2:3";

		IReadOnlyList<OutputLink> links = Scanner(s_game, s_script).Scan(line);

		Assert.HasCount(3, links);
		Assert.IsInstanceOfType<OutputFileTarget>(links[0].Target);
		Assert.IsInstanceOfType<OutputWebTarget>(links[1].Target);
		Assert.IsInstanceOfType<OutputFileTarget>(links[2].Target);
		Assert.IsLessThan(links[1].Range.Offset, links[0].Range.Offset);
		Assert.IsLessThan(links[2].Range.Offset, links[1].Range.Offset);
	}

	[TestMethod]
	public void Scan_ALineOverTheLimitOrEmpty_HasNoLinks()
	{
		var scanner = new OutputLinkScanner(new OutputLinkScannerOptions { MaxLineCharacters = 12, FileExists = _ => true });

		Assert.IsEmpty(scanner.Scan(string.Empty));
		Assert.IsEmpty(scanner.Scan("https://example.com/very/long"));
		Assert.HasCount(1, scanner.Scan("http://a.io/"));
	}

	[TestMethod]
	public void Scan_NullLine_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => Scanner().Scan(null!));
}
