using Nickelony.Toolkit.NativeIcons.Host;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the reading of the INI-style files of the desktop: comments, sections, the first equals sign
/// and duplicate keys.
/// </summary>
[TestClass]
public sealed class IniReaderTests
{
	[TestMethod]
	public void Read_CommentsSectionsAndDuplicates_AreReadAsTheFormatSays()
	{
		using var directory = new TemporaryDirectory("icons-ini-");
		string path = directory.GetFilePath("a.ini");

		File.WriteAllText(path, "# comment\n; other\nTop=1\n[One]\nKey = value = more \nKey=second\nName[de]=x\n\n[Two]\nEmpty=\n");

		Dictionary<string, Dictionary<string, string>> sections = IniReader.Read(path);

		Assert.AreEqual("1", sections[string.Empty]["Top"]);
		Assert.AreEqual("second", sections["One"]["Key"]);
		Assert.AreEqual("x", sections["One"]["Name[de]"]);
		Assert.IsNull(IniReader.ReadValue(path, "Two", "Empty"));
		Assert.IsNull(IniReader.ReadValue(path, "Three", "Key"));
	}

	[TestMethod]
	public void Read_TheFirstEqualsSign_SplitsTheKeyFromTheValue()
	{
		using var directory = new TemporaryDirectory("icons-ini-");
		string path = directory.GetFilePath("a.ini");

		File.WriteAllText(path, "[S]\nExec=prog --opt=1\n");

		Assert.AreEqual("prog --opt=1", IniReader.ReadValue(path, "S", "Exec"));
	}

	[TestMethod]
	public void Read_AMissingFile_ReadsAsNoSection()
	{
		using var directory = new TemporaryDirectory("icons-ini-");
		Assert.IsEmpty(IniReader.Read(directory.GetFilePath("missing.ini")));
	}
}
