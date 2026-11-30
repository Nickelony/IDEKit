using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.EditorConfig.Tests;

[TestClass]
public sealed class EditorConfigReaderTests
{
	private static string Write(TemporaryFolder directory, string relativePath, string text)
	{
		string path = Path.Combine(directory.Path, relativePath.Replace('/', Path.DirectorySeparatorChar));

		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text);

		return path;
	}

	[TestMethod]
	public void Read_NoEditorConfigFile_ReturnsEmptySettings()
	{
		using var directory = new TemporaryFolder("editorconfig-");
		string file = Write(directory, "src/a.cs", "x");

		// A root file at the top of the test tree keeps a file of the machine above it from leaking in.
		Write(directory, ".editorconfig", "root = true\n");

		Assert.AreEqual(EditorConfigSettings.Empty, EditorConfigReader.Read(file));
	}

	[TestMethod]
	public void Read_TheFourSettings_ComeFromTheMatchingSection()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(
			directory,
			".editorconfig",

			"""
			root = true

			[*.cs]
			indent_style = space
			indent_size = 4
			end_of_line = crlf
			charset = utf-8-bom
			insert_final_newline = true
			trim_trailing_whitespace = false
			"""
		);

		EditorConfigSettings settings = EditorConfigReader.Read(Write(directory, "src/a.cs", "x"));

		Assert.AreEqual(IndentStyle.Spaces, settings.IndentStyle);
		Assert.AreEqual(4, settings.IndentSize);
		Assert.AreEqual(4, settings.TabWidth);
		Assert.AreEqual(LineTerminatorStyle.CrLf, settings.EndOfLine);
		Assert.AreEqual(CharsetKind.Utf8Bom, settings.Charset);
		Assert.IsTrue(settings.InsertFinalNewline);
		Assert.IsFalse(settings.TrimTrailingWhitespace);
	}

	[TestMethod]
	public void Read_ASectionThatDoesNotMatch_GivesNothing()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*.lua]\nindent_style = tab\n");

		Assert.AreEqual(EditorConfigSettings.Empty, EditorConfigReader.Read(Write(directory, "a.cs", "x")));
	}

	[TestMethod]
	public void Read_NestedFiles_TheNearestOneWinsAndTheRestStillApply()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*]\nindent_style = space\nindent_size = 2\nend_of_line = lf\n");
		Write(directory, "src/.editorconfig", "[*.cs]\nindent_size = 4\n");
		Write(directory, "src/deep/.editorconfig", "[*.cs]\nend_of_line = crlf\n");

		EditorConfigSettings settings = EditorConfigReader.Read(Write(directory, "src/deep/a.cs", "x"));

		Assert.AreEqual(IndentStyle.Spaces, settings.IndentStyle);
		Assert.AreEqual(4, settings.IndentSize);
		Assert.AreEqual(LineTerminatorStyle.CrLf, settings.EndOfLine);
	}

	[TestMethod]
	public void Read_ARootFile_StopsTheSearch()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*]\nindent_style = tab\nend_of_line = lf\n");
		Write(directory, "src/.editorconfig", "root = true\n[*]\nindent_style = space\n");

		EditorConfigSettings settings = EditorConfigReader.Read(Write(directory, "src/a.cs", "x"));

		Assert.AreEqual(IndentStyle.Spaces, settings.IndentStyle);
		Assert.IsNull(settings.EndOfLine);
	}

	[TestMethod]
	public void Read_Unset_RemovesTheValueAnEarlierSectionOrFileGave()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*]\nindent_style = tab\nend_of_line = lf\ncharset = utf-8\n");
		Write(directory, "src/.editorconfig", "[*.cs]\nindent_style = unset\n[*.cs]\nend_of_line = UNSET\n");

		EditorConfigSettings settings = EditorConfigReader.Read(Write(directory, "src/a.cs", "x"));

		Assert.IsNull(settings.IndentStyle);
		Assert.IsNull(settings.EndOfLine);
		Assert.AreEqual(CharsetKind.Utf8, settings.Charset);
	}

	[TestMethod]
	public void Read_ALaterSectionOfOneFile_OverridesAnEarlierOne()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*]\nindent_size = 2\n[*.cs]\nindent_size = 8\n");

		Assert.AreEqual(8, EditorConfigReader.Read(Write(directory, "a.cs", "x")).IndentSize);
		Assert.AreEqual(2, EditorConfigReader.Read(Write(directory, "a.lua", "x")).IndentSize);
	}

	[TestMethod]
	public void Read_KeysAndValues_AreCaseInsensitive_AndCommentsAreIgnored()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "ROOT = TRUE\n# a comment\n; another\n[*]\nIndent_Style = TAB\nEnd_Of_Line = CRLF\n");

		EditorConfigSettings settings = EditorConfigReader.Read(Write(directory, "a.txt", "x"));

		Assert.AreEqual(IndentStyle.Tabs, settings.IndentStyle);
		Assert.AreEqual(LineTerminatorStyle.CrLf, settings.EndOfLine);
	}

	[TestMethod]
	public void Read_IndentSizeTab_FollowsTheTabWidth()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*]\nindent_style = tab\nindent_size = tab\ntab_width = 8\n");

		EditorConfigSettings settings = EditorConfigReader.Read(Write(directory, "a.txt", "x"));

		Assert.AreEqual(8, settings.IndentSize);
		Assert.AreEqual(8, settings.TabWidth);
	}

	[TestMethod]
	public void Read_TabsWithNoIndentSize_UseTheTabWidth()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*]\nindent_style = tab\ntab_width = 6\n");

		Assert.AreEqual(6, EditorConfigReader.Read(Write(directory, "a.txt", "x")).IndentSize);
	}

	[TestMethod]
	[DataRow("latin1", CharsetKind.Latin1)]
	[DataRow("utf-8", CharsetKind.Utf8)]
	[DataRow("utf-8-bom", CharsetKind.Utf8Bom)]
	[DataRow("utf-16be", CharsetKind.Utf16BigEndian)]
	[DataRow("utf-16le", CharsetKind.Utf16LittleEndian)]
	[DataRow("UTF-16LE", CharsetKind.Utf16LittleEndian)]
	public void Read_ACharset_IsReadAsItsKind(string value, CharsetKind expected)
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", $"root = true\n[*]\ncharset = {value}\n");

		Assert.AreEqual(expected, EditorConfigReader.Read(Write(directory, "a.txt", "x")).Charset);
	}

	[TestMethod]
	public void Read_ValuesTheSpecificationDoesNotDefine_LeaveTheSettingUnset()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(
			directory,
			".editorconfig",
			"root = true\n[*]\nindent_style = mixed\nindent_size = many\nend_of_line = nl\ncharset = ebcdic\ninsert_final_newline = maybe\ntrim_trailing_whitespace = sometimes\n"
		);

		Assert.AreEqual(EditorConfigSettings.Empty, EditorConfigReader.Read(Write(directory, "a.txt", "x")));
	}

	[TestMethod]
	[DataRow("*.cs", "a.cs", true)]
	[DataRow("*.cs", "src/deep/a.cs", true)]
	[DataRow("*.cs", "a.csx", false)]
	[DataRow("*.{cs,vb}", "a.vb", true)]
	[DataRow("*.{cs,vb}", "a.fs", false)]
	[DataRow("src/*.cs", "src/a.cs", true)]
	[DataRow("src/*.cs", "src/deep/a.cs", false)]
	[DataRow("/src/*.cs", "src/a.cs", true)]
	[DataRow("src/**.cs", "src/deep/a.cs", true)]
	[DataRow("src/**/a.cs", "src/deep/er/a.cs", true)]
	[DataRow("file?.txt", "file1.txt", true)]
	[DataRow("file?.txt", "file12.txt", false)]
	[DataRow("file[0-9].txt", "file5.txt", true)]
	[DataRow("file[0-9].txt", "filex.txt", false)]
	[DataRow("file[!0-9].txt", "filex.txt", true)]
	[DataRow("file[!0-9].txt", "file5.txt", false)]
	[DataRow("part{1..3}.txt", "part2.txt", true)]
	[DataRow("part{1..3}.txt", "part4.txt", false)]
	[DataRow("part{-2..2}.txt", "part-1.txt", true)]
	[DataRow("{lib,src}/*.cs", "lib/a.cs", true)]
	[DataRow("{lib,src}/*.cs", "bin/a.cs", false)]
	[DataRow("{a,{b,c}}.txt", "c.txt", true)]
	[DataRow("{single}.txt", "{single}.txt", true)]
	[DataRow(@"a\*b.txt", "a*b.txt", true)]
	[DataRow(@"a\*b.txt", "axb.txt", false)]
	[DataRow("Makefile", "sub/Makefile", true)]
	[DataRow("Makefile", "sub/makefile", false)]
	[DataRow("a[b.txt", "a[b.txt", true)]
	public void Glob_MatchesAsTheSpecificationSays(string glob, string relativePath, bool expected) =>
		Assert.AreEqual(expected, EditorConfigGlob.Parse(glob).IsMatch(relativePath));

	[TestMethod]
	[DataRow("*.CS", "src/a.cs", true)]
	[DataRow("*.cs", "src/A.CS", true)]
	[DataRow("SRC/*.cs", "src/a.cs", true)]
	[DataRow("{LIB,Src}/*.cs", "lib/a.cs", true)]
	[DataRow("file[A-C].txt", "fileb.txt", true)]
	[DataRow("file[!a-c].txt", "fileB.txt", false)]
	[DataRow("PART{1..3}.txt", "part2.txt", true)]
	[DataRow("MAKEFILE", "sub/makefile", true)]
	[DataRow("*.CS", "src/a.vb", false)]
	[DataRow("src/*.cs", "SRC/deep/a.cs", false)]
	public void Glob_OnACaseInsensitiveFileSystem_IgnoresTheCaseOfLetters(string glob, string relativePath, bool expected) =>
		Assert.AreEqual(expected, EditorConfigGlob.Parse(glob, ignoreCase: true).IsMatch(relativePath));

	[TestMethod]
	[DataRow("*.CS", "src/a.cs")]
	[DataRow("{LIB,Src}/*.cs", "lib/a.cs")]
	[DataRow("file[A-C].txt", "fileb.txt")]
	public void Glob_OnACaseSensitiveFileSystem_StillSeparatesTheCaseOfLetters(string glob, string relativePath) =>
		Assert.IsFalse(EditorConfigGlob.Parse(glob).IsMatch(relativePath));

	[TestMethod]
	public void Read_AGlobThatDiffersInCase_AppliesExactlyWhenTheFolderIgnoresCase()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[*.CS]\nindent_style = tab\n");

		string file = Write(directory, "src/a.cs", "x");
		bool folderIgnoresCase = File.Exists(Path.Combine(directory.Path, ".EDITORCONFIG"));

		Assert.AreEqual(folderIgnoresCase ? IndentStyle.Tabs : null, EditorConfigReader.Read(file).IndentStyle);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Read_OnWindows_AGlobThatDiffersInCase_Applies()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\n[SRC/*.CS]\nindent_style = tab\n");

		Assert.AreEqual(IndentStyle.Tabs, EditorConfigReader.Read(Write(directory, "src/a.cs", "x")).IndentStyle);
	}

	[TestMethod]
	[DataRow("[z-a].cs")]
	[DataRow("[!].cs")]
	[DataRow(@"[\p].cs")]
	public void Read_AMalformedGlob_SkipsThatSectionAndKeepsTheRest(string glob)
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", $"root = true\n[{glob}]\nindent_style = tab\n[*]\nindent_size = 4\n");

		EditorConfigSettings settings = EditorConfigReader.Read(Write(directory, "a.cs", "x"));

		Assert.IsNull(settings.IndentStyle);
		Assert.AreEqual(4, settings.IndentSize);
	}

	[TestMethod]
	[DataRow("[z-a].cs", "z.cs")]
	[DataRow("[z-a].cs", "m.cs")]
	[DataRow("[!].cs", "a.cs")]
	[DataRow("[!].cs", "!.cs")]
	public void Glob_AMalformedSet_MatchesNoPath(string glob, string relativePath) =>
		Assert.IsFalse(EditorConfigGlob.Parse(glob).IsMatch(relativePath));

	[TestMethod]
	public void Read_APathWithNoDirectory_UsesTheCurrentDirectory()
	{
		// The file need not exist, and the walk up ends at the root of the file system without a failure.
		_ = EditorConfigReader.Read("no-such-file-for-editorconfig.txt");
	}

	[TestMethod]
	public void Read_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorConfigReader.Read(null!));
		Assert.ThrowsExactly<ArgumentException>(() => EditorConfigReader.Read(string.Empty));
	}

	[TestMethod]
	public void FileName_IsTheConfigurationFileName() => Assert.AreEqual(".editorconfig", EditorConfigReader.FileName);
}
