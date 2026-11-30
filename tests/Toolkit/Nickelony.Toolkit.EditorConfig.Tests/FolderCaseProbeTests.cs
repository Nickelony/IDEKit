using System.Diagnostics;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.EditorConfig.Tests;

/// <summary>
/// Pins how a folder that holds an <c>.editorconfig</c> file is judged to ignore the case of names, against folders that Windows switches to
/// case-sensitive names, which a file system probe cannot tell from the names alone.
/// </summary>
[TestClass]
public sealed class FolderCaseProbeTests
{
	// Enables the case-sensitive names of an empty folder, or reports that this machine does not let the test do it.
	[SupportedOSPlatform("windows")]
	private static void MakeCaseSensitive(string folder)
	{
		using Process? process = Process.Start(
			new ProcessStartInfo("fsutil.exe", ["file", "setCaseSensitiveInfo", folder, "enable"])
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			}
		);

		if (process is null)
			Assert.Inconclusive("fsutil did not start.");

		process.WaitForExit();

		if (process.ExitCode != 0)
			Assert.Inconclusive("The machine does not let this test switch a folder to case-sensitive names.");
	}

	private static string Write(string folder, string name, string text)
	{
		string path = Path.Combine(folder, name);

		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text);

		return path;
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void AFolderOfCaseSensitiveNames_HoldingBothSpellings_IsReadAsCaseSensitive()
	{
		using var directory = new TemporaryFolder("casing-");

		MakeCaseSensitive(directory.Path);

		_ = Write(directory.Path, ".editorconfig", "root = true\n[*.CS]\nindent_style = tab\n");
		_ = Write(directory.Path, ".EDITORCONFIG", "unrelated = true\n");

		Assert.IsFalse(FolderCaseProbe.IgnoresCase(directory.Path, EditorConfigReader.FileName));
		Assert.IsNull(EditorConfigReader.Read(Write(directory.Path, "src/a.cs", "x")).IndentStyle);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void AFolderOfCaseSensitiveNames_HoldingOneSpelling_IsReadAsCaseSensitive()
	{
		using var directory = new TemporaryFolder("casing-");

		MakeCaseSensitive(directory.Path);

		_ = Write(directory.Path, ".editorconfig", "root = true\n[*.CS]\nindent_style = tab\n");

		Assert.IsFalse(FolderCaseProbe.IgnoresCase(directory.Path, EditorConfigReader.FileName));
		Assert.IsNull(EditorConfigReader.Read(Write(directory.Path, "src/a.cs", "x")).IndentStyle);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void AnOrdinaryFolderOnWindows_IsReadAsCaseInsensitive()
	{
		using var directory = new TemporaryFolder("casing-");

		_ = Write(directory.Path, ".editorconfig", "root = true\n");

		Assert.IsTrue(FolderCaseProbe.IgnoresCase(directory.Path, EditorConfigReader.FileName));
	}

	[TestMethod]
	[DataRow(true, false)]
	[DataRow(false, true)]
	public void TheFlagOfTheFolder_DecidesBeforeTheNamesInIt(bool isCaseSensitive, bool expected)
	{
		using var directory = new TemporaryFolder("casing-");

		// One file, which the names alone read as case-insensitive where an upper case spelling of it exists, so only the flag can say otherwise.
		_ = Write(directory.Path, ".editorconfig", "root = true\n");

		Assert.AreEqual(expected, FolderCaseProbe.IgnoresCase(directory.Path, EditorConfigReader.FileName, _ => isCaseSensitive));
	}

	[TestMethod]
	public void AFlagThatCannotBeRead_LeavesTheAnswerToTheNamesOfTheFolder()
	{
		using var directory = new TemporaryFolder("casing-");

		_ = Write(directory.Path, ".editorconfig", "root = true\n");

		bool foundUnderUpperCase = File.Exists(Path.Combine(directory.Path, ".EDITORCONFIG"));

		Assert.AreEqual(foundUnderUpperCase, FolderCaseProbe.IgnoresCase(directory.Path, EditorConfigReader.FileName, _ => null));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void TheFlagOfAFolder_IsReadFromWindows()
	{
		using var ordinary = new TemporaryFolder("casing-");
		using var sensitive = new TemporaryFolder("casing-");

		MakeCaseSensitive(sensitive.Path);

		Assert.AreEqual(false, FolderCaseProbe.ReadFlag(ordinary.Path));
		Assert.AreEqual(true, FolderCaseProbe.ReadFlag(sensitive.Path));
		Assert.IsNull(FolderCaseProbe.ReadFlag(Path.Combine(ordinary.Path, "missing")));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void TwoHiddenSpellingsInAFolderOfCaseSensitiveNames_AreCountedAsTwoEntries()
	{
		using var directory = new TemporaryFolder("casing-");

		MakeCaseSensitive(directory.Path);

		string lower = Write(directory.Path, ".editorconfig", "root = true\n");
		string upper = Write(directory.Path, ".EDITORCONFIG", "unrelated = true\n");

		// Windows hides a file by an attribute, which the enumeration skips unless it is told to count them.
		File.SetAttributes(lower, FileAttributes.Hidden);
		File.SetAttributes(upper, FileAttributes.Hidden);

		Assert.IsFalse(FolderCaseProbe.ProbeSpellings(directory.Path, EditorConfigReader.FileName));
	}

	[TestMethod]
	public void TwoSpellingsInAFileSystemOfCaseSensitiveNames_AreCountedAsTwoEntries_AlsoWhereADotHidesAFile()
	{
		using var directory = new TemporaryFolder("casing-");

		_ = Write(directory.Path, ".editorconfig", "root = true\n");
		_ = Write(directory.Path, ".EDITORCONFIG", "unrelated = true\n");

		// A file system that ignores case holds one file under both spellings, and there is nothing to count.
		if (Directory.GetFiles(directory.Path).Length < 2)
			Assert.Inconclusive("The file system ignores the case of names.");

		Assert.IsFalse(FolderCaseProbe.ProbeSpellings(directory.Path, EditorConfigReader.FileName));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"C:\folder\sub", @"\\?\C:\folder\sub")]
	[DataRow(@"\\server\share\folder", @"\\?\UNC\server\share\folder")]
	[DataRow(@"\\?\C:\folder", @"\\?\C:\folder")]
	[DataRow(@"\\?\UNC\server\share", @"\\?\UNC\server\share")]
	[DataRow(@"\\.\C:\folder", @"\\.\C:\folder")]
	public void TheExtendedPathOfAFolder_IsPrefixedOnceAndNeverMangledForADevice(string path, string expected) =>
		Assert.AreEqual(expected, FolderCaseProbe.ToExtendedPath(path));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void TheFlagOfAFolderWithALongPath_IsReadAsForAnyOther()
	{
		using var root = new TemporaryFolder("casing-");

		string deep = root.Path;

		while (deep.Length < 300)
			deep = Path.Combine(deep, new string('d', 50));

		Directory.CreateDirectory(deep);

		Assert.AreEqual(false, FolderCaseProbe.ReadFlag(deep));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void TheNamesOfAFolder_TellASecondSpellingFromACaseInsensitiveFolder()
	{
		using var directory = new TemporaryFolder("casing-");

		MakeCaseSensitive(directory.Path);

		_ = Write(directory.Path, ".editorconfig", "root = true\n");
		_ = Write(directory.Path, ".EDITORCONFIG", "unrelated = true\n");

		Assert.IsFalse(FolderCaseProbe.ProbeSpellings(directory.Path, EditorConfigReader.FileName), "Two spellings are two entries.");
	}
}
