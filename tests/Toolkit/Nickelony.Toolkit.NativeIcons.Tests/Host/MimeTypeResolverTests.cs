using Nickelony.Toolkit.NativeIcons.Host;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Covers the MIME type of a file from a database in a temporary folder, the tool that stands in for the magic numbers, and the icon names of a type.</summary>
[TestClass]
public sealed class MimeTypeResolverTests : IDisposable
{
	private readonly DesktopTreeTestHost _tree = new();
	private readonly ScriptedProcessRunner _runner = new();

	public void Dispose() => _tree.Dispose();

	private MimeTypeResolver Resolver() => new(_tree.Roots.MimeFolders, _runner);

	private void WriteGlobs(params string[] lines) =>
		_tree.Write(Path.Combine("usr-share", "mime", "globs2"), "# comment\n" + string.Join('\n', lines) + "\n");

	private string File(string name, string content = "x") => _tree.Write(name, content);

	[TestMethod]
	public void Resolve_AnExtensionOfTheDatabase_ReturnsItsType()
	{
		WriteGlobs("50:text/plain:*.txt", "50:image/png:*.png");
		Assert.AreEqual("image/png", Resolver().Resolve(File("a.png")));
	}

	[TestMethod]
	public void Resolve_TheExtensionInAnotherCase_StillMatchesUnlessTheRuleIsCaseSensitive()
	{
		WriteGlobs("50:text/plain:*.txt", "50:text/x-cs:*.CS:cs");

		Assert.AreEqual("text/plain", Resolver().Resolve(File("NOTES.TXT")));
		Assert.AreEqual("application/octet-stream", Resolver().Resolve(File("code.cs", "\0\u0001\u0002")));
		Assert.AreEqual("text/x-cs", Resolver().Resolve(File("CODE.CS")));
	}

	[TestMethod]
	public void Resolve_ALiteralNameAndAPattern_PrefersTheLiteralName()
	{
		WriteGlobs("80:text/x-generic:*file", "20:text/x-makefile:Makefile");
		Assert.AreEqual("text/x-makefile", Resolver().Resolve(File("Makefile")));
	}

	[TestMethod]
	public void Resolve_TwoPatterns_TakesTheHigherWeightThenTheLongerPattern()
	{
		WriteGlobs("50:application/gzip:*.gz", "50:application/x-compressed-tar:*.tar.gz", "70:application/x-special:*.z");

		Assert.AreEqual("application/x-compressed-tar", Resolver().Resolve(File("a.tar.gz")));
		Assert.AreEqual("application/x-special", Resolver().Resolve(File("b.z")));
	}

	[TestMethod]
	public void Resolve_APatternWithWildcards_IsMatchedAsAGlob()
	{
		WriteGlobs("50:text/x-readme:README*", "50:text/x-make:[Mm]akefile.?");

		Assert.AreEqual("text/x-readme", Resolver().Resolve(File("README.md")));
		Assert.AreEqual("text/x-make", Resolver().Resolve(File("makefile.1")));
	}

	[TestMethod]
	public void Resolve_AFolder_ReturnsTheDirectoryType()
	{
		WriteGlobs("50:text/plain:*.txt");

		string folder = Directory.CreateDirectory(Path.Combine(_tree.Home, "folder.txt")).FullName;

		Assert.AreEqual("inode/directory", Resolver().Resolve(folder));
	}

	[TestMethod]
	public void Resolve_TheDatabasesOfTwoFolders_AreMerged()
	{
		_tree.Write(Path.Combine("home", ".local", "share", "mime", "globs2"), "50:application/x-mine:*.mine\n");
		WriteGlobs("50:text/plain:*.txt");

		Assert.AreEqual("application/x-mine", Resolver().Resolve(File("a.mine")));
		Assert.AreEqual("text/plain", Resolver().Resolve(File("a.txt")));
	}

	[TestMethod]
	public void Resolve_ANameNoPatternMatches_AsksTheTool()
	{
		WriteGlobs("50:text/plain:*.txt");
		string path = File("mystery");
		_runner.Answer($"xdg-mime query filetype {path}", 0, "application/x-sqlite3\n");

		Assert.AreEqual("application/x-sqlite3", Resolver().Resolve(path));
	}

	[TestMethod]
	public void Resolve_AToolAnswerThatIsNoType_FallsBackToTheContent()
	{
		WriteGlobs("50:text/plain:*.txt");
		string path = File("mystery", "plain text\n");
		_runner.Answer($"xdg-mime query filetype {path}", 0, "not a type at all\n");

		Assert.AreEqual("text/plain", Resolver().Resolve(path));
	}

	[TestMethod]
	public void Resolve_WithoutTheToolAndPatterns_TellsContentApart()
	{
		WriteGlobs("50:text/plain:*.txt");

		Assert.AreEqual("application/x-zerosize", Resolver().Resolve(File("empty", string.Empty)));
		Assert.AreEqual("text/plain", Resolver().Resolve(File("note", "héllo wörld\n")));
		Assert.AreEqual("application/x-shellscript", Resolver().Resolve(File("run", "#!/bin/sh\necho\n")));
		Assert.AreEqual("application/x-executable", Resolver().Resolve(_tree.WriteBytes("prog", [0x7F, (byte)'E', (byte)'L', (byte)'F', 2, 1, 1])));
		Assert.AreEqual("application/octet-stream", Resolver().Resolve(_tree.WriteBytes("blob", [0, 1, 2, 3, 4, 5, 0xFF, 0xFE])));
	}

	[TestMethod]
	public void Resolve_ATextCutInTheMiddleOfACharacter_IsStillText()
	{
		byte[] text = [.. new byte[510].Select(_ => (byte)'a'), 0xE2, 0x82];
		Assert.AreEqual("text/plain", Resolver().Resolve(_tree.WriteBytes("cut", text)));
	}

	[TestMethod]
	public void IconNamesOf_ATypeWithoutDeclarations_NamesTheTypeAndTheGenericIconOfItsMedia()
	{
		Assert.AreSequenceEqual(new[] { "text-x-csrc", "text-x-generic" }, Resolver().IconNamesOf("text/x-csrc").ToArray());
		Assert.AreSequenceEqual(new[] { "application-octet-stream", "application-x-generic" }, Resolver().IconNamesOf("application/octet-stream").ToArray());
	}

	[TestMethod]
	public void IconNamesOf_ADatabaseWithIconFiles_UsesTheDeclaredNames()
	{
		_tree.Write(Path.Combine("usr-share", "mime", "icons"), "text/x-special:x-special-icon\n");
		_tree.Write(Path.Combine("usr-share", "mime", "generic-icons"), "text/x-special:text-x-script\n");

		Assert.AreSequenceEqual(new[] { "x-special-icon", "text-x-special", "text-x-script" }, Resolver().IconNamesOf("text/x-special").ToArray());
	}

	[TestMethod]
	public void IconNamesOf_ADirectory_NamesTheFolderIcon() =>
		Assert.AreSequenceEqual(new[] { "inode-directory", "folder" }, Resolver().IconNamesOf("inode/directory").ToArray());
}
