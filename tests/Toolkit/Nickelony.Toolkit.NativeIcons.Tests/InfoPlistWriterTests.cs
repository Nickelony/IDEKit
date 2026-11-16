namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the in-place edit of an XML property list: what changes, and the bytes that must stay as they were.
/// </summary>
[TestClass]
public sealed class InfoPlistWriterTests
{
	private const string Header =
		"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
		+ "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
		+ "<plist version=\"1.0\">\n";

	internal const string Sample =
		Header
		+ "<dict>\n"
		+ "\t<key>CFBundleExecutable</key>\n"
		+ "\t<string>Test</string>\n"
		+ "\t<!-- <key>CFBundleIconFile</key><string>Commented</string> -->\n"
		+ "\t<key>NSHighResolutionCapable</key>\n"
		+ "\t<true/>\n"
		+ "\t<key>CFBundleDocumentTypes</key>\n"
		+ "\t<array>\n"
		+ "\t\t<dict>\n"
		+ "\t\t\t<key>CFBundleIconFile</key>\n"
		+ "\t\t\t<string>Nested</string>\n"
		+ "\t\t</dict>\n"
		+ "\t</array>\n"
		+ "</dict>\n"
		+ "</plist>\n";

	[TestMethod]
	public void SetString_AMissingKey_IsInsertedAsTheLastEntryAndNothingElseChanges()
	{
		(string text, bool changed) = InfoPlistWriter.SetString(Sample, "CFBundleIconFile", "AppIcon");

		Assert.IsTrue(changed);

		string expected = Sample.Replace(
			"\t</array>\n</dict>",
			"\t</array>\n\t<key>CFBundleIconFile</key>\n\t<string>AppIcon</string>\n</dict>",
			StringComparison.Ordinal
		);

		Assert.AreEqual(expected, text);
	}

	[TestMethod]
	public void SetString_AnExistingString_IsReplacedInPlace()
	{
		string plist = Sample.Replace("\t<!--", "\t<key>CFBundleIconFile</key>\n\t<string>Old</string>\n\t<!--", StringComparison.Ordinal);

		(string text, bool changed) = InfoPlistWriter.SetString(plist, "CFBundleIconFile", "AppIcon");

		Assert.IsTrue(changed);
		Assert.AreEqual(plist.Replace("<string>Old</string>", "<string>AppIcon</string>", StringComparison.Ordinal), text);
	}

	[TestMethod]
	public void SetString_AnEmptyStringValue_IsFilled()
	{
		string plist = Sample.Replace("\t<!--", "\t<key>CFBundleIconFile</key>\n\t<string/>\n\t<!--", StringComparison.Ordinal);

		(string text, _) = InfoPlistWriter.SetString(plist, "CFBundleIconFile", "AppIcon");

		Assert.AreEqual(plist.Replace("<string/>", "<string>AppIcon</string>", StringComparison.Ordinal), text);
	}

	[TestMethod]
	public void SetString_AValueOfAnotherType_IsReplacedByAString()
	{
		string plist = Sample.Replace(
			"\t<!--",
			"\t<key>CFBundleIconFile</key>\n\t<array><string>x</string></array>\n\t<!--",
			StringComparison.Ordinal
		);

		(string text, _) = InfoPlistWriter.SetString(plist, "CFBundleIconFile", "AppIcon");

		Assert.AreEqual(plist.Replace("<array><string>x</string></array>", "<string>AppIcon</string>", StringComparison.Ordinal), text);
	}

	[TestMethod]
	public void SetString_TheSameValue_ChangesNothing()
	{
		string plist = InfoPlistWriter.SetString(Sample, "CFBundleIconFile", "AppIcon").Text;

		(string text, bool changed) = InfoPlistWriter.SetString(plist, "CFBundleIconFile", "AppIcon");

		Assert.IsFalse(changed);
		Assert.AreSame(plist, text);
	}

	[TestMethod]
	public void SetString_AKeyInACommentOrANestedDictionary_IsNotTheRootKey()
	{
		(string text, _) = InfoPlistWriter.SetString(Sample, "CFBundleIconFile", "AppIcon");

		Assert.Contains("<string>Commented</string>", text);
		Assert.Contains("<string>Nested</string>", text);
		Assert.IsFalse(InfoPlistWriter.HasKey(Sample, "CFBundleIconFile"));
	}

	[TestMethod]
	public void SetString_CrLfLineTerminators_AreKept()
	{
		string plist = Sample.Replace("\n", "\r\n", StringComparison.Ordinal);

		(string text, _) = InfoPlistWriter.SetString(plist, "CFBundleIconFile", "AppIcon");

		Assert.AreEqual(
			plist.Replace(
				"\t</array>\r\n</dict>",
				"\t</array>\r\n\t<key>CFBundleIconFile</key>\r\n\t<string>AppIcon</string>\r\n</dict>",
				StringComparison.Ordinal
			),

			text
		);
	}

	[TestMethod]
	public void SetString_SpacesForIndentation_AreUsedForTheNewEntry()
	{
		string plist = Header + "<dict>\n    <key>A</key>\n    <string>B</string>\n</dict>\n</plist>\n";

		(string text, _) = InfoPlistWriter.SetString(plist, "K", "V");

		Assert.AreEqual(
			Header + "<dict>\n    <key>A</key>\n    <string>B</string>\n    <key>K</key>\n    <string>V</string>\n</dict>\n</plist>\n",
			text
		);
	}

	[TestMethod]
	public void SetString_AnEmptyRootTag_IsExpanded()
	{
		string plist = Header + "<dict/>\n</plist>\n";

		(string text, bool changed) = InfoPlistWriter.SetString(plist, "K", "V");

		Assert.IsTrue(changed);
		Assert.AreEqual(Header + "<dict>\n\t<key>K</key>\n\t<string>V</string>\n</dict>\n</plist>\n", text);
	}

	[TestMethod]
	public void SetString_ARootThatClosesOnTheLineOfItsLastEntry_GetsTheEntryOnNewLines()
	{
		string plist = Header + "<dict><key>A</key><string>B</string></dict>\n</plist>\n";

		(string text, _) = InfoPlistWriter.SetString(plist, "K", "V");

		Assert.AreEqual(Header + "<dict><key>A</key><string>B</string>\n\t<key>K</key>\n\t<string>V</string>\n</dict>\n</plist>\n", text);
	}

	[TestMethod]
	public void SetString_AValueWithMarkupCharacters_IsEscaped()
	{
		(string text, _) = InfoPlistWriter.SetString(Sample, "K", "a<b&c>");
		Assert.Contains("<string>a&lt;b&amp;c&gt;</string>", text);
	}

	[TestMethod]
	public void SetString_AKeyWrittenWithEntities_IsFoundByItsPlainName()
	{
		string plist = Header + "<dict>\n\t<key>A&amp;B</key>\n\t<string>old</string>\n</dict>\n</plist>\n";

		(string text, _) = InfoPlistWriter.SetString(plist, "A&B", "new");

		Assert.Contains("<string>new</string>", text);
	}

	[TestMethod]
	public void SetString_ADocumentTypeWithAnInternalSubset_IsSkipped()
	{
		string plist =
			"<?xml version=\"1.0\"?>\n<!DOCTYPE plist [ <!ENTITY x \"y>z\"> ]>\n<plist>\n<dict>\n\t<key>A</key>\n\t<string>B</string>\n</dict>\n</plist>\n";

		Assert.IsTrue(InfoPlistWriter.HasKey(plist, "A"));
	}

	[TestMethod]
	public void SetString_AnAttributeWithAGreaterThanSign_DoesNotEndTheTag()
	{
		string plist =
			Header.Replace("version=\"1.0\"", "version=\"1.0\" note=\"a>b\"", StringComparison.Ordinal)
			+ "<dict>\n\t<key>A</key>\n\t<string>B</string>\n</dict>\n</plist>\n";

		Assert.IsTrue(InfoPlistWriter.HasKey(plist, "A"));
	}

	[TestMethod]
	[DataRow("not a property list")]
	[DataRow("<plist version=\"1.0\"><array/></plist>")]
	[DataRow("<plist version=\"1.0\"><dict><key>A</key></dict></plist>")]
	[DataRow("<plist version=\"1.0\"><dict><string>x</string></dict></plist>")]
	[DataRow("<plist version=\"1.0\"><dict><key>A</key><string>B</string>")]
	[DataRow("<plist><dict><!-- open")]
	public void SetString_TextThatIsNoUsablePropertyList_ThrowsInvalidData(string plist) =>
		Assert.ThrowsExactly<InvalidDataException>(() => InfoPlistWriter.SetString(plist, "K", "V"));

	[TestMethod]
	[DataRow("<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist/>")]
	[DataRow("<?xml version='1.0' encoding = 'utf-8' ?><plist/>")]
	[DataRow("<?xml version=\"1.0\"?><plist/>")]
	[DataRow("<plist/>")]
	[DataRow("<!-- <?xml encoding=\"ISO-8859-1\"?> --><plist/>")]
	public void DecodeUtf8_UtfEightOrNoDeclaredEncoding_ReturnsTheText(string plist) =>
		Assert.AreEqual(plist, InfoPlistWriter.DecodeUtf8(System.Text.Encoding.UTF8.GetBytes(plist)));

	[TestMethod]
	[DataRow("<?xml version=\"1.0\" encoding=\"UTF-16\"?><plist/>")]
	[DataRow("<?xml version=\"1.0\" encoding='ISO-8859-1'?><plist/>")]
	[DataRow("<?xml encoding=\"MacRoman\" version=\"1.0\"?><plist/>")]
	public void DecodeUtf8_AnotherDeclaredEncoding_ThrowsInvalidData(string plist) =>
		Assert.ThrowsExactly<InvalidDataException>(() => InfoPlistWriter.DecodeUtf8(System.Text.Encoding.ASCII.GetBytes(plist)));

	[TestMethod]
	public void DecodeUtf8_BytesThatAreNoUtf8_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => InfoPlistWriter.DecodeUtf8([(byte)'<', 0xE9, (byte)'>']));

	[TestMethod]
	public void HasKey_TheKeysOfTheRootDictionary_AreFoundAndOthersAreNot()
	{
		Assert.IsTrue(InfoPlistWriter.HasKey(Sample, "NSHighResolutionCapable"));
		Assert.IsTrue(InfoPlistWriter.HasKey(Sample, "CFBundleDocumentTypes"));
		Assert.IsFalse(InfoPlistWriter.HasKey(Sample, "CFBundleIconName"));
	}
}
