namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>Covers how the program of an open command is found on <c>PATH</c> and compared with an executable.</summary>
[TestClass]
public sealed class AssociatedProgramMatcherTests
{
	private static readonly string s_firstFolder = Path.Combine(Path.GetTempPath(), "first");
	private static readonly string s_secondFolder = Path.Combine(Path.GetTempPath(), "second");

	private static string PathOf(params string[] folders) => string.Join(Path.PathSeparator, folders);

	[TestMethod]
	public void FindOnPath_AFileInTwoFolders_ReturnsTheFirstFolderOfPath()
	{
		string expected = Path.Combine(s_firstFolder, "code");
		string other = Path.Combine(s_secondFolder, "code");

		string? found = AssociatedProgramMatcher.FindOnPath(
			"code",
			PathOf(s_firstFolder, s_secondFolder),
			pathExtensions: null,
			isWindows: false,
			fileExists: candidate => candidate == expected || candidate == other
		);

		Assert.AreEqual(expected, found);
	}

	[TestMethod]
	public void FindOnPath_APathWithRelativeFolders_SkipsThemWhateverTheWorkingDirectoryHolds()
	{
		string expected = Path.Combine(s_secondFolder, "code");

		string? found = AssociatedProgramMatcher.FindOnPath(
			"code",
			PathOf(".", "bin", s_secondFolder),
			pathExtensions: null,
			isWindows: false,
			fileExists: candidate => candidate == expected || candidate == Path.Combine(".", "code") || candidate == Path.Combine("bin", "code")
		);

		Assert.AreEqual(expected, found);
	}

	[TestMethod]
	public void FindOnPath_APathWithEmptyEntries_SkipsThem()
	{
		string expected = Path.Combine(s_secondFolder, "code");

		string? found = AssociatedProgramMatcher.FindOnPath(
			"code",
			$"{Path.PathSeparator}{Path.PathSeparator}{s_secondFolder}",
			pathExtensions: null,
			isWindows: false,
			fileExists: candidate => candidate == expected
		);

		Assert.AreEqual(expected, found);
	}

	[TestMethod]
	public void FindOnPath_NoFolderHoldsTheProgram_ReturnsNull()
	{
		Assert.IsNull(AssociatedProgramMatcher.FindOnPath("code", PathOf(s_firstFolder), null, isWindows: false, static _ => false));
		Assert.IsNull(AssociatedProgramMatcher.FindOnPath("code", path: null, null, isWindows: false, static _ => true));
		Assert.IsNull(AssociatedProgramMatcher.FindOnPath("code", path: string.Empty, null, isWindows: false, static _ => true));
	}

	[TestMethod]
	public void FindOnPath_OnWindows_TriesTheNameAsGivenBeforeTheExtensionsOfPathExt()
	{
		string bare = Path.Combine(s_firstFolder, "code");
		string withExtension = bare + ".cmd";

		Assert.AreEqual(bare, AssociatedProgramMatcher.FindOnPath("code", PathOf(s_firstFolder), ".cmd", true, candidate => candidate == bare || candidate == withExtension));
		Assert.AreEqual(withExtension, AssociatedProgramMatcher.FindOnPath("code", PathOf(s_firstFolder), ".exe;.cmd", true, candidate => candidate == withExtension));
	}

	[TestMethod]
	public void FindOnPath_OnWindowsWithoutPathExt_TriesTheDefaultExtensions()
	{
		string expected = Path.Combine(s_secondFolder, "code") + ".EXE";

		string? found = AssociatedProgramMatcher.FindOnPath("code", PathOf(s_firstFolder, s_secondFolder), null, isWindows: true, candidate => candidate == expected);

		Assert.AreEqual(expected, found);
	}

	[TestMethod]
	public void FindOnPath_OffWindows_TriesNoExtension()
	{
		string withExtension = Path.Combine(s_firstFolder, "code") + ".cmd";

		Assert.IsNull(AssociatedProgramMatcher.FindOnPath("code", PathOf(s_firstFolder), ".cmd", isWindows: false, candidate => candidate == withExtension));
	}

	[TestMethod]
	public void Matches_ARootedProgram_ComparesFullPathsAndNeverAsksPath()
	{
		string program = Path.Combine(s_firstFolder, "app", "tool.exe");
		int lookups = 0;

		string? Lookup(string name)
		{
			lookups++;
			return null;
		}

		Assert.IsTrue(AssociatedProgramMatcher.Matches(program, Path.Combine(s_firstFolder, "app", "..", "app", "tool.exe"), Lookup, StringComparison.Ordinal));
		Assert.IsFalse(AssociatedProgramMatcher.Matches(program, Path.Combine(s_secondFolder, "app", "tool.exe"), Lookup, StringComparison.Ordinal));
		Assert.AreEqual(0, lookups);
	}

	[TestMethod]
	public void Matches_ABareNameThatPathResolves_ComparesTheResolvedFullPath()
	{
		string resolved = Path.Combine(s_firstFolder, "code");

		string? Lookup(string name) => name == "code" ? resolved : null;

		Assert.IsTrue(AssociatedProgramMatcher.Matches("code", resolved, Lookup, StringComparison.Ordinal));
		Assert.IsFalse(AssociatedProgramMatcher.Matches("code", Path.Combine(s_secondFolder, "code"), Lookup, StringComparison.Ordinal), "The same file name in another folder is another program.");
	}

	[TestMethod]
	public void Matches_ABareNameThatPathDoesNotHold_ComparesTheFileNames()
	{
		Assert.IsTrue(AssociatedProgramMatcher.Matches("code", Path.Combine(s_secondFolder, "code"), static _ => null, StringComparison.Ordinal));
		Assert.IsFalse(AssociatedProgramMatcher.Matches("code", Path.Combine(s_secondFolder, "other"), static _ => null, StringComparison.Ordinal));
	}

	[TestMethod]
	public void Matches_ARelativeProgramWithAFolder_ComparesTheFileNamesWithoutAskingPath()
	{
		int lookups = 0;

		string? Lookup(string name)
		{
			lookups++;
			return null;
		}

		string relative = Path.Combine("bin", "code");

		Assert.IsTrue(AssociatedProgramMatcher.Matches(relative, Path.Combine(s_secondFolder, "code"), Lookup, StringComparison.Ordinal));
		Assert.AreEqual(0, lookups);
	}

	[TestMethod]
	public void Matches_TheFileNamesDifferOnlyInCase_FollowTheComparison()
	{
		string executable = Path.Combine(s_secondFolder, "CODE");

		Assert.IsTrue(AssociatedProgramMatcher.Matches("code", executable, static _ => null, StringComparison.OrdinalIgnoreCase));
		Assert.IsFalse(AssociatedProgramMatcher.Matches("code", executable, static _ => null, StringComparison.Ordinal));
	}
}
