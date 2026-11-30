using System.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.EditorConfig.Tests;

/// <summary>
/// Pins the parser, the lookup and the property rules of the reader to the behavior that the EditorConfig specification and
/// the parser, file-tree and property cases of the official core test suite describe. The cases are written from that
/// documented behavior. The glob cases are in <see cref="EditorConfigGlobConformanceTests"/>.
/// </summary>
[TestClass]
public sealed class EditorConfigReaderConformanceTests
{
	private static string Write(TemporaryFolder directory, string relativePath, string text, Encoding? encoding = null)
	{
		string path = Path.Combine(directory.Path, relativePath.Replace('/', Path.DirectorySeparatorChar));

		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text, encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

		return path;
	}

	// The tree is rooted at its own folder, so a file of the machine above it never leaks in.
	private static string Sandbox(TemporaryFolder directory, string config, string? preamble = "root = true\n")
	{
		return Write(directory, ".editorconfig", preamble + config);
	}

	private static EditorConfigSettings ReadWith(string config, string relativePath, string? preamble = "root = true\n")
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Sandbox(directory, config, preamble);

		return EditorConfigReader.Read(Write(directory, relativePath, "x"));
	}

	[TestMethod]
	public void Parse_WhitespaceAroundKeysValuesAndHeaders_IsTrimmed()
	{
		string[] lines =
		[
			"root = true",
			string.Empty,
			"  [test.c]  ",
			"  key  =   value  ",
			string.Empty,
			"other=1",
		];

		EditorConfigFile file = EditorConfigFile.Parse(lines);

		Assert.IsTrue(file.IsRoot);
		Assert.HasCount(1, file.Sections);
		Assert.IsTrue(file.Sections[0].Glob.IsMatch("test.c"));
		CollectionAssert.AreEqual(new[] { ("key", "value"), ("other", "1") }, file.Sections[0].Properties.ToArray());
	}

	[TestMethod]
	public void Parse_ASpaceInsideAHeaderOrAKeyOrAValue_IsKept()
	{
		EditorConfigFile file = EditorConfigFile.Parse(["[ test 7 ]", "ke y = value with  whitespace inside"]);

		Assert.IsTrue(file.Sections[0].Glob.IsMatch(" test 7 "));
		Assert.IsFalse(file.Sections[0].Glob.IsMatch("test 7"));
		CollectionAssert.AreEqual(new[] { ("ke y", "value with  whitespace inside") }, file.Sections[0].Properties.ToArray());
	}

	[TestMethod]
	public void Parse_ALineSplitsAtTheFirstEqualsSign()
	{
		EditorConfigFile file = EditorConfigFile.Parse(["[*]", "key = a = b"]);

		CollectionAssert.AreEqual(new[] { ("key", "a = b") }, file.Sections[0].Properties.ToArray());
	}

	[TestMethod]
	public void Parse_AColonIsNoSeparator()
	{
		EditorConfigFile file = EditorConfigFile.Parse(["[*]", "indent_size: 4", "key:value=x"]);

		CollectionAssert.AreEqual(new[] { ("key:value", "x") }, file.Sections[0].Properties.ToArray());
	}

	[TestMethod]
	public void Parse_CommentsAreWholeLines_AndMarkersInsideTextAreText()
	{
		string[] lines =
		[
			"; a comment before the preamble",
			"root = true",
			"[test.c]",
			"; before",
			"key1=value; not comment",
			"# between",
			"key2=value # not comment",
			"key3=value \\; not comment",
			"key4=value# not comment",
			"key5=value \\# not comment",
		];

		EditorConfigFile file = EditorConfigFile.Parse(lines);

		CollectionAssert.AreEqual(
			new[]
			{
				("key1", "value; not comment"),
				("key2", "value # not comment"),
				("key3", "value \\; not comment"),
				("key4", "value# not comment"),
				("key5", "value \\# not comment"),
			},

			file.Sections[0].Properties.ToArray()
		);
	}

	[TestMethod]
	public void Parse_AnEmptyValue_IsAValueOfNoCharacters()
	{
		EditorConfigFile file = EditorConfigFile.Parse(["[test1]", "; set to empty", "key1=", "key2=  ", "key3="]);

		CollectionAssert.AreEqual(new[] { ("key1", string.Empty), ("key2", string.Empty), ("key3", string.Empty) }, file.Sections[0].Properties.ToArray());
	}

	[TestMethod]
	[DataRow(new string[0], DisplayName = "an empty file")]
	[DataRow(new[] { "", "", "" }, DisplayName = "newlines only")]
	[DataRow(new[] { "; one", "# two" }, DisplayName = "comments only")]
	[DataRow(new[] { "; one", "", "# two", "" }, DisplayName = "comments and newlines")]
	public void Parse_AFileWithNoSectionOrRoot_IsNotRootAndHasNoSections(string[] lines)
	{
		EditorConfigFile file = EditorConfigFile.Parse(lines);

		Assert.IsFalse(file.IsRoot);
		Assert.IsEmpty(file.Sections);
	}

	[TestMethod]
	public void Parse_RootIsRead_OnlyInThePreamble_AndItsValueIgnoresCase()
	{
		Assert.IsTrue(EditorConfigFile.Parse(["ROOT = TRUE"]).IsRoot);
		Assert.IsFalse(EditorConfigFile.Parse(["root = false"]).IsRoot);
		Assert.IsFalse(EditorConfigFile.Parse(["[*]", "root = true"]).IsRoot);
		Assert.IsFalse(EditorConfigFile.Parse(["indent_size = 4", "[*]"]).IsRoot);
	}

	[TestMethod]
	public void Parse_ALineThatIsNoHeaderAndNoPair_IsIgnored()
	{
		EditorConfigFile file = EditorConfigFile.Parse(["[*.c] ; trailing text", "[unclosed", "no separator", "=value", "[*]", "key=1"]);

		Assert.HasCount(1, file.Sections);
		Assert.IsTrue(file.Sections[0].Glob.IsMatch("anything"));
		CollectionAssert.AreEqual(new[] { ("key", "1") }, file.Sections[0].Properties.ToArray());
	}

	[TestMethod]
	public void Parse_TheLongestKeyValueAndHeaderTheSpecificationRequires_AreAccepted()
	{
		string key = new('k', 1024);
		string value = new('v', 4096);
		string header = new string('s', 1020) + ".txt";

		EditorConfigFile file = EditorConfigFile.Parse([$"[{header}]", $"{key}={value}"]);

		Assert.IsTrue(file.Sections[0].Glob.IsMatch(header));
		CollectionAssert.AreEqual(new[] { (key, value) }, file.Sections[0].Properties.ToArray());
	}

	[TestMethod]
	public void Read_AFileWithAByteOrderMarkAndCrLf_IsRead()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, ".editorconfig", "root = true\r\n[*]\r\nindent_size = 3\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

		Assert.AreEqual(3, EditorConfigReader.Read(Write(directory, "a.txt", "x")).IndentSize);
	}

	[TestMethod]
	public void Read_AFileWithOnlyNoise_GivesNothing()
	{
		Assert.AreEqual(EditorConfigSettings.Empty, ReadWith("; nothing\n\n# here\n", "a.txt"));
	}

	[TestMethod]
	public void Read_SectionsOfOneFile_RepeatAndCascadeInFileOrder()
	{
		const string Config = "[*.a]\nindent_size = 1\n[*.a]\ntab_width = 2\n[*.b]\nindent_size = 3\ncharset = latin1\n[b.b]\nindent_size = 4\n[*.b]\ncharset = utf-8\n";

		EditorConfigSettings repeated = ReadWith(Config, "a.a");
		EditorConfigSettings cascaded = ReadWith(Config, "b.b");

		Assert.AreEqual(1, repeated.IndentSize);
		Assert.AreEqual(2, repeated.TabWidth);
		Assert.AreEqual(4, cascaded.IndentSize);
		Assert.AreEqual(CharsetKind.Utf8, cascaded.Charset);
	}

	[TestMethod]
	public void Read_AFileInAParentFolder_AppliesAndTheNearerFileWins()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Sandbox(directory, "[test.a]\nindent_size = 1\n[test.b]\nindent_size = 2\ncharset = latin1\n[test.c]\nindent_size = 3\n[test.d]\nindent_size = 4\n");
		Write(directory, "parent/.editorconfig", "[test.b]\ntab_width = 8\n[test.c]\nindent_size = 5\n[test.d]\nindent_size = 6\n[test.d]\nindent_size = 7\n");

		Assert.AreEqual(1, EditorConfigReader.Read(Write(directory, "parent/test.a", "x")).IndentSize);

		EditorConfigSettings both = EditorConfigReader.Read(Write(directory, "parent/test.b", "x"));

		Assert.AreEqual(2, both.IndentSize);
		Assert.AreEqual(8, both.TabWidth);
		Assert.AreEqual(CharsetKind.Latin1, both.Charset);
		Assert.AreEqual(5, EditorConfigReader.Read(Write(directory, "parent/test.c", "x")).IndentSize);
		Assert.AreEqual(7, EditorConfigReader.Read(Write(directory, "parent/test.d", "x")).IndentSize);
	}

	[TestMethod]
	public void Read_ARootFile_StopsTheSearch_WhateverTheCaseOfItsValue()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Sandbox(directory, "[*.a]\nindent_size = 1\n");
		Write(directory, "root_file/.editorconfig", "ROOT = True\n[root]\nindent_size = 9\n");

		Assert.IsNull(EditorConfigReader.Read(Write(directory, "root_file/test.a", "x")).IndentSize);
		Assert.AreEqual(9, EditorConfigReader.Read(Write(directory, "root_file/root", "x")).IndentSize, "A root file still applies its own sections.");
	}

	[TestMethod]
	public void Read_AGlobWithASeparator_IsRelativeToTheFolderOfItsFile()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Sandbox(directory, "[path/separator]\nindent_size = 1\n[/top/of/path]\nindent_size = 2\n[windows\\\\separator2]\nindent_size = 4\n");

		Assert.AreEqual(1, EditorConfigReader.Read(Write(directory, "path/separator", "x")).IndentSize);
		Assert.IsNull(EditorConfigReader.Read(Write(directory, "nested/path/separator", "x")).IndentSize);
		Assert.AreEqual(2, EditorConfigReader.Read(Write(directory, "top/of/path", "x")).IndentSize);
		Assert.IsNull(EditorConfigReader.Read(Write(directory, "not/top/of/path", "x")).IndentSize);
		Assert.IsNull(EditorConfigReader.Read(Write(directory, "windows/separator2", "x")).IndentSize);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Read_ABackslashInAFileName_IsACharacterOfTheName()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Sandbox(directory, "[windows\\\\separator2]\nindent_size = 4\n");

		Assert.AreEqual(4, EditorConfigReader.Read(Path.Combine(directory.Path, "windows\\separator2")).IndentSize);
	}

	[TestMethod]
	public void Read_AFolderWithASpecialCharacterInItsName_DoesNotChangeTheMatch()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Write(directory, "path_with_special_[chars/.editorconfig", "root = true\n[test.a]\nindent_size = 6\n");

		Assert.AreEqual(6, EditorConfigReader.Read(Write(directory, "path_with_special_[chars/test.a", "x")).IndentSize);
	}

	[TestMethod]
	public void Read_APathWithNoFolderOnTheDisk_IsReadAsIfTheFolderExisted()
	{
		using var directory = new TemporaryFolder("editorconfig-");

		Sandbox(directory, "[*.a]\nindent_size = 2\n");

		Assert.AreEqual(2, EditorConfigReader.Read(Path.Combine(directory.Path, "not", "there", "x.a")).IndentSize);
	}

	[TestMethod]
	public void Read_Unset_RemovesEveryPropertyAnEarlierSectionGave()
	{
		const string Config =
			"[*.txt]\ncharset = utf-8\nend_of_line = lf\nindent_size = 2\nindent_style = space\ninsert_final_newline = true\ntab_width = 4\ntrim_trailing_whitespace = true\n"
			+ "[*.txt]\ncharset = unset\nend_of_line = unset\nindent_size = unset\nindent_style = unset\ninsert_final_newline = unset\ntab_width = unset\ntrim_trailing_whitespace = unset\n";

		Assert.AreEqual(EditorConfigSettings.Empty, ReadWith(Config, "a.txt"));
	}

	[TestMethod]
	public void Read_AnUnsetProperty_IsSetAndSoHasNoDefault()
	{
		EditorConfigSettings unsetSize = ReadWith("[*]\nindent_style = tab\ntab_width = 4\nindent_size = unset\n", "a.txt");
		EditorConfigSettings unsetWidth = ReadWith("[*]\nindent_size = 2\ntab_width = unset\n", "a.txt");

		Assert.IsNull(unsetSize.IndentSize, "Tabs imply an indent size only when no file set it, and unset is set.");
		Assert.AreEqual(4, unsetSize.TabWidth);
		Assert.AreEqual(2, unsetWidth.IndentSize);
		Assert.IsNull(unsetWidth.TabWidth, "A tab width follows the indent size only when no file set it.");
	}

	[TestMethod]
	public void Read_Defaults_TabWidthFollowsTheIndentSize_AndATabIndentFollowsTheTabWidth()
	{
		EditorConfigSettings spaces = ReadWith("[*]\nindent_style = space\nindent_size = 4\n", "a.c");
		EditorConfigSettings tabSize = ReadWith("[*]\nindent_style = tab\nindent_size = tab\n", "a.c");
		EditorConfigSettings tabs = ReadWith("[*]\nindent_style = tab\n", "a.c");
		EditorConfigSettings tabsWithWidth = ReadWith("[*]\nindent_style = tab\ntab_width = 2\n", "a.c");
		EditorConfigSettings spacesAlone = ReadWith("[*]\nindent_style = space\n", "a.c");

		Assert.AreEqual(4, spaces.TabWidth);
		Assert.AreEqual(4, spaces.IndentSize);
		Assert.IsNull(tabSize.IndentSize, "No file gives a tab width, so a tab size is the tab size of the editor.");
		Assert.IsNull(tabs.IndentSize);
		Assert.AreEqual(2, tabsWithWidth.IndentSize);
		Assert.AreEqual(2, tabsWithWidth.TabWidth);
		Assert.IsNull(spacesAlone.IndentSize);
	}

	[TestMethod]
	public void Read_NamesAndTheValuesOfKnownProperties_IgnoreCase()
	{
		EditorConfigSettings settings = ReadWith(
			"[*]\nIndent_Style = Space\nEND_OF_LINE = CRLF\nCharset = UTF-8\nInsert_Final_Newline = TRUE\nTrim_Trailing_Whitespace = FALSE\nINDENT_SIZE = 2\n",
			"a.c"
		);

		Assert.AreEqual(IndentStyle.Spaces, settings.IndentStyle);
		Assert.AreEqual(LineTerminatorStyle.CrLf, settings.EndOfLine);
		Assert.AreEqual(CharsetKind.Utf8, settings.Charset);
		Assert.IsTrue(settings.InsertFinalNewline);
		Assert.IsFalse(settings.TrimTrailingWhitespace);
		Assert.AreEqual(2, settings.IndentSize);
	}

	[TestMethod]
	public void Read_APairInThePreambleOtherThanRoot_HasNoEffect()
	{
		Assert.AreEqual(EditorConfigSettings.Empty, ReadWith("indent_size = 4\n", "a.c", preamble: "root = true\n"));
	}
}
