namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>Covers what a request accepts, because its strings end up in the registry and in files.</summary>
[TestClass]
public sealed class FileAssociationRequestTests
{
	[TestMethod]
	[DataRow("prj2")]
	[DataRow(".")]
	[DataRow(".a b")]
	[DataRow(".a/b")]
	[DataRow(".a*")]
	[DataRow(".é")]
	[DataRow(".123456789012345678901234567890123")]
	public void Extension_ThatIsNotADotAndLettersOrDigits_Throws(string extension) =>
		Assert.ThrowsExactly<ArgumentException>(() => FileAssociationTestHelpers.Request(extension));

	[TestMethod]
	[DataRow(".prj2")]
	[DataRow(".WAD2")]
	[DataRow(".c++")]
	[DataRow(".tar-gz")]
	public void Extension_OfLettersDigitsAndTheAllowedMarks_IsKept(string extension) =>
		Assert.AreEqual(extension, FileAssociationTestHelpers.Request(extension).Extension);

	[TestMethod]
	public void Extension_Null_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => FileAssociationTestHelpers.Request(extension: null!));

	[TestMethod]
	public void ExecutablePath_ARelativePath_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => FileAssociationTestHelpers.Request(executable: "tomb.exe"));

	[TestMethod]
	public void Description_WithANewline_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => FileAssociationTestHelpers.Request(description: "One\nExec=evil"));

	[TestMethod]
	public void Description_Blank_Throws() => Assert.ThrowsExactly<ArgumentException>(() => FileAssociationTestHelpers.Request(description: "  "));

	[TestMethod]
	public void IconPath_ARelativePath_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new FileAssociationRequest
			{
				Extension = ".a",
				ExecutablePath = FileAssociationTestHelpers.Executable,
				Description = "A",
				IconPath = "a.ico",
			}
		);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("my icon")]
	[DataRow("a/b")]
	[DataRow("a\nb")]
	public void IconName_AnInvalidName_Throws(string name)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new FileAssociationRequest
			{
				Extension = ".a",
				ExecutablePath = FileAssociationTestHelpers.Executable,
				Description = "A",
				IconName = name,
			}
		);
	}

	[TestMethod]
	public void IconName_AReverseDomainName_IsAccepted()
	{
		Assert.AreEqual(
			"org.example.App-1_x+y",

			new FileAssociationRequest
			{
				Extension = ".a",
				ExecutablePath = FileAssociationTestHelpers.Executable,
				Description = "A",
				IconName = "org.example.App-1_x+y",
			}.IconName
		);
	}

	[TestMethod]
	public void Identifier_WithASpace_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new FileAssociationRequest
			{
				Extension = ".a",
				ExecutablePath = FileAssociationTestHelpers.Executable,
				Description = "A",
				Identifier = "a b",
			}
		);
	}

	[TestMethod]
	[DataRow(".txt")]
	[DataRow(".")]
	[DataRow("CLSID")]
	[DataRow("clsid")]
	[DataRow("Applications")]
	[DataRow("Directory")]
	public void Identifier_OfAnExtensionKeyOrAReservedKey_Throws(string identifier)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new FileAssociationRequest
			{
				Extension = ".a",
				ExecutablePath = FileAssociationTestHelpers.Executable,
				Description = "A",
				Identifier = identifier,
			}
		);
	}

	[TestMethod]
	public void ResolveIdentifier_OfAnExecutableWhoseNameIsOnlyItsExtension_Throws()
	{
		FileAssociationRequest request = FileAssociationTestHelpers.Request(executable: Path.Combine(Path.GetTempPath(), "apps", ".exe"));
		Assert.ThrowsExactly<ArgumentException>(request.ResolveIdentifier);
	}

	[TestMethod]
	public void ResolveIdentifier_WithoutAnIdentifier_JoinsTheExecutableNameAndTheExtension() =>
		Assert.AreEqual("Tomb_Editor.prj2", FileAssociationTestHelpers.Request().ResolveIdentifier());

	[TestMethod]
	public void ResolveIdentifier_OfAnExtensionWithAPlus_ReplacesThePlus() =>
		Assert.AreEqual("Tomb_Editor.c__", FileAssociationTestHelpers.Request(".c++").ResolveIdentifier());

	[TestMethod]
	public void ResolveIdentifier_WithAnIdentifier_ReturnsIt()
	{
		Assert.AreEqual(
			"my.app",

			new FileAssociationRequest
			{
				Extension = ".a",
				ExecutablePath = FileAssociationTestHelpers.Executable,
				Description = "A",
				Identifier = "my.app",
			}.ResolveIdentifier()
		);
	}

	[TestMethod]
	public void ResolveIdentifier_OfALongExecutableName_KeepsTheEndWithinTheBound()
	{
		FileAssociationRequest request = FileAssociationTestHelpers.Request(
			executable: Path.Combine(Path.GetTempPath(), new string('a', 100) + ".exe")
		);

		Assert.AreEqual(64, request.ResolveIdentifier().Length);
		Assert.EndsWith(".prj2", request.ResolveIdentifier());
	}
}
