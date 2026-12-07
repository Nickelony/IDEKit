namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileNamePolicyTests
{
	[TestMethod]
	[DataRow("a.txt")]
	[DataRow("a b")]
	[DataRow(".gitignore")]
	[DataRow("Data (1).bin")]
	[DataRow("COM10")]
	[DataRow("conn.txt")]
	[DataRow("\u00E9t\u00E9")]
	public void Windows_AcceptsOrdinaryNames(string name) => Assert.IsNull(FileNamePolicy.Windows.Validate(name));

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow(".")]
	[DataRow("..")]
	[DataRow("a/b")]
	[DataRow("a\\b")]
	[DataRow("a:b")]
	[DataRow("a*b")]
	[DataRow("a?b")]
	[DataRow("a<b")]
	[DataRow("a>b")]
	[DataRow("a|b")]
	[DataRow("a\"b")]
	[DataRow("trailing.")]
	[DataRow("trailing ")]
	[DataRow(" leading")]
	[DataRow("con")]
	[DataRow("CON.txt")]
	[DataRow("con .txt")]
	[DataRow("nul")]
	[DataRow("Prn.tar.gz")]
	[DataRow("COM1")]
	[DataRow("lpt9.txt")]
	[DataRow("COM\u00B9")]
	[DataRow("CONIN$")]
	[DataRow("a\0b")]
	[DataRow("a\u0001b")]
	public void Windows_RejectsWhatTheSystemRefuses(string name)
	{
		FileOperationIssue? issue = FileNamePolicy.Windows.Validate(name);
		Assert.AreEqual(FileOperationSeverity.Error, issue?.Severity, name);
	}

	[TestMethod]
	public void AnUnpairedSurrogate_IsAnErrorInEveryStyle()
	{
		string lone = "lone" + (char)0xD800 + "surrogate";

		foreach (FileNamePolicy policy in new[] { FileNamePolicy.Windows, FileNamePolicy.Linux, FileNamePolicy.MacOS, FileNamePolicy.Portable })
			Assert.AreEqual(FileOperationSeverity.Error, policy.Validate(lone)?.Severity);

		Assert.IsNull(FileNamePolicy.Linux.Validate("pair" + char.ConvertFromUtf32(0x1F600)));
	}

	[TestMethod]
	public void Windows_LimitsANameTo255Characters()
	{
		Assert.IsNull(FileNamePolicy.Windows.Validate(new string('a', 255)));
		Assert.AreEqual(FileOperationSeverity.Error, FileNamePolicy.Windows.Validate(new string('a', 256))?.Severity);
	}

	[TestMethod]
	public void Linux_AcceptsEverythingButTheSeparatorAndNul()
	{
		Assert.IsNull(FileNamePolicy.Linux.Validate("a:b*c?"));
		Assert.IsNull(FileNamePolicy.Linux.Validate("con"));
		Assert.IsNull(FileNamePolicy.Linux.Validate("trailing."));
		Assert.AreEqual(FileOperationSeverity.Error, FileNamePolicy.Linux.Validate("a/b")?.Severity);
		Assert.AreEqual(FileOperationSeverity.Error, FileNamePolicy.Linux.Validate("a\0b")?.Severity);
	}

	[TestMethod]
	public void Linux_CountsTheBytesOfUtf8()
	{
		string ascii = new('a', 255);
		string cjk = new('\u4E2D', 100);

		Assert.IsNull(FileNamePolicy.Linux.Validate(ascii));
		Assert.AreEqual(FileOperationSeverity.Error, FileNamePolicy.Linux.Validate(cjk)?.Severity);
		Assert.IsNull(FileNamePolicy.Windows.Validate(cjk));
	}

	[TestMethod]
	public void ALeadingDotOnUnix_DrawsAWarningThatTheItemIsHidden()
	{
		Assert.AreEqual(FileOperationSeverity.Warning, FileNamePolicy.Linux.Validate(".config")?.Severity);
		Assert.AreEqual(FileOperationSeverity.Warning, FileNamePolicy.MacOS.Validate(".config")?.Severity);
		Assert.IsNull(FileNamePolicy.Windows.Validate(".config"));
	}

	[TestMethod]
	public void AControlCharacterOnUnix_DrawsAWarning() =>
		Assert.AreEqual(FileOperationSeverity.Warning, FileNamePolicy.Linux.Validate("a\u0001b")?.Severity);

	[TestMethod]
	public void TheColonOnMacOs_DrawsAWarningAndInThePortableStyleAnError()
	{
		Assert.AreEqual(FileOperationSeverity.Warning, FileNamePolicy.MacOS.Validate("a:b")?.Severity);
		Assert.AreEqual(FileOperationSeverity.Error, FileNamePolicy.Portable.Validate("a:b")?.Severity);
	}

	[TestMethod]
	public void ThePortableStyle_IsTheStrictestUnion()
	{
		Assert.AreEqual(FileOperationSeverity.Error, FileNamePolicy.Portable.Validate("con")?.Severity);
		Assert.AreEqual(FileOperationSeverity.Error, FileNamePolicy.Portable.Validate(new string('\u4E2D', 100))?.Severity);
		Assert.IsNull(FileNamePolicy.Portable.Validate("readme.md"));
	}

	[TestMethod]
	public void NamesAreEqual_FollowsTheCaseRulesOfTheStyle()
	{
		Assert.IsTrue(FileNamePolicy.Windows.NamesAreEqual("Readme.MD", "readme.md"));
		Assert.IsFalse(FileNamePolicy.Linux.NamesAreEqual("Readme.MD", "readme.md"));
		Assert.IsTrue(FileNamePolicy.MacOS.NamesAreEqual("Readme.MD", "readme.md"));
	}

	[TestMethod]
	public void NamesAreEqual_OnMacOs_TreatsNormalizationFormsAsEqual()
	{
		string composed = "caf\u00E9";
		string decomposed = "cafe\u0301";

		Assert.IsTrue(FileNamePolicy.MacOS.NamesAreEqual(composed, decomposed));
		Assert.IsTrue(FileNamePolicy.Portable.NamesAreEqual(composed, decomposed));
		Assert.IsFalse(FileNamePolicy.Linux.NamesAreEqual(composed, decomposed));
	}

	[TestMethod]
	public void PathComparison_IsCaseSensitiveOnlyOnLinux()
	{
		Assert.IsTrue(FileNamePolicy.Windows.PathComparison.IgnoreCase);
		Assert.IsFalse(FileNamePolicy.Linux.PathComparison.IgnoreCase);
		Assert.IsTrue(FileNamePolicy.MacOS.PathComparison.IgnoreCase);
		Assert.IsTrue(FileNamePolicy.Portable.PathComparison.IgnoreCase);
	}

	[TestMethod]
	public void GetUniqueName_ReturnsTheNameWhenItIsFree() => Assert.AreEqual("a.txt", FileNamePolicy.GetUniqueName("a.txt", _ => false));

	[TestMethod]
	public void GetUniqueName_CountsCopiesBeforeTheExtension()
	{
		HashSet<string> taken = ["a.txt", "a copy.txt", "a copy 2.txt"];

		Assert.AreEqual("a copy 3.txt", FileNamePolicy.GetUniqueName("a.txt", taken.Contains));
		Assert.AreEqual("folder copy", FileNamePolicy.GetUniqueName("folder", new HashSet<string> { "folder" }.Contains));
		Assert.AreEqual(".env copy", FileNamePolicy.GetUniqueName(".env", new HashSet<string> { ".env" }.Contains));
	}

	[TestMethod]
	public void GetUniqueName_OfAFolder_AppendsTheCopyToTheWholeName()
	{
		HashSet<string> taken = ["my.folder", "my.folder copy"];
		Assert.AreEqual("my.folder copy 2", FileNamePolicy.GetUniqueName("my.folder", taken.Contains, isFolder: true));
	}

	// ConfinedPathResolver keeps a private copy of the device-name pattern because Nickelony.Toolkit.ArchiveExtraction does not reference this
	// package, so this test pins both rules to the same answers.
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("CON")]
	[DataRow("con")]
	[DataRow("Aux.txt")]
	[DataRow("COM0")]
	[DataRow("COM1")]
	[DataRow("COM9.log")]
	[DataRow("LPT9")]
	[DataRow("lpt1.tar.gz")]
	[DataRow("COM\u00B9")]
	[DataRow("LPT\u00B2.x")]
	[DataRow("NUL .txt")]
	[DataRow("CONIN$")]
	[DataRow("CONOUT$.x")]
	[DataRow("COM10")]
	[DataRow("CONSOLE.txt")]
	[DataRow("lpt.txt")]
	[DataRow("nul_x")]
	[DataRow("a.CON")]
	public void ConfinedPathResolver_RefusesTheNamesThatTheWindowsPolicyRefusesAsADeviceName(string name)
	{
		using var temp = new TemporaryFolder();

		bool policyRefuses = FileNamePolicy.Windows.Validate(name) is { Severity: FileOperationSeverity.Error };
		bool resolverRefuses = false;

		try
		{
			ConfinedPathResolver.Resolve(temp.Path, name);
		}
		catch (InvalidDataException)
		{
			resolverRefuses = true;
		}

		Assert.AreEqual(policyRefuses, resolverRefuses, $"The two rules disagree about '{name}'.");
	}

	[TestMethod]
	public void Validate_OfNull_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => FileNamePolicy.Windows.Validate(null!));

	[TestMethod]
	public void ForCurrentPlatform_IsOneOfThePresets()
	{
		FileNamePolicy current = FileNamePolicy.ForCurrentPlatform;
		Assert.IsTrue(current == FileNamePolicy.Windows || current == FileNamePolicy.Linux || current == FileNamePolicy.MacOS);
	}
}
