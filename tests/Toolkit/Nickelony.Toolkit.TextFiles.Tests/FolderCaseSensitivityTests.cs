using System.Diagnostics;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.TextFiles.Tests;

/// <summary>
/// Pins how a folder that holds an <c>.editorconfig</c> file is judged to ignore the case of names, against folders that Windows switches to
/// case-sensitive names, which a file system probe cannot tell from the names alone.
/// </summary>
[TestClass]
public sealed class FolderCaseSensitivityTests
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

		Assert.IsFalse(FolderCaseSensitivity.IgnoresCase(directory.Path, EditorConfigReader.FileName));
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

		Assert.IsFalse(FolderCaseSensitivity.IgnoresCase(directory.Path, EditorConfigReader.FileName));
		Assert.IsNull(EditorConfigReader.Read(Write(directory.Path, "src/a.cs", "x")).IndentStyle);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void AnOrdinaryFolderOnWindows_IsReadAsCaseInsensitive()
	{
		using var directory = new TemporaryFolder("casing-");

		_ = Write(directory.Path, ".editorconfig", "root = true\n");

		Assert.IsTrue(FolderCaseSensitivity.IgnoresCase(directory.Path, EditorConfigReader.FileName));
	}

	[TestMethod]
	[DataRow(true, false)]
	[DataRow(false, true)]
	public void TheFlagOfTheFolder_DecidesBeforeTheNamesInIt(bool isCaseSensitive, bool expected)
	{
		using var directory = new TemporaryFolder("casing-");

		// Two spellings of the name, which the names alone read as case-sensitive on any system that can hold both, and one on Windows.
		_ = Write(directory.Path, ".editorconfig", "root = true\n");

		Assert.AreEqual(expected, FolderCaseSensitivity.IgnoresCase(directory.Path, EditorConfigReader.FileName, _ => isCaseSensitive));
	}

	[TestMethod]
	public void AFlagThatCannotBeRead_LeavesTheAnswerToTheNamesOfTheFolder()
	{
		using var directory = new TemporaryFolder("casing-");

		_ = Write(directory.Path, ".editorconfig", "root = true\n");

		bool foundUnderUpperCase = File.Exists(Path.Combine(directory.Path, ".EDITORCONFIG"));

		Assert.AreEqual(foundUnderUpperCase, FolderCaseSensitivity.IgnoresCase(directory.Path, EditorConfigReader.FileName, _ => null));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public void TheFlagOfAFolder_IsReadFromWindows()
	{
		using var ordinary = new TemporaryFolder("casing-");
		using var sensitive = new TemporaryFolder("casing-");

		MakeCaseSensitive(sensitive.Path);

		Assert.AreEqual(false, FolderCaseSensitivity.TryReadFlag(ordinary.Path));
		Assert.AreEqual(true, FolderCaseSensitivity.TryReadFlag(sensitive.Path));
		Assert.IsNull(FolderCaseSensitivity.TryReadFlag(Path.Combine(ordinary.Path, "missing")));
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

		Assert.IsFalse(FolderCaseSensitivity.ProbeSpellings(directory.Path, EditorConfigReader.FileName), "Two spellings are two entries.");
	}
}
