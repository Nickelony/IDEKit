namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>
/// Covers the facade over each platform: the macOS and unsupported outcomes, the argument checks
/// and the path comparison.
/// </summary>
[TestClass]
public sealed class FileAssociationServiceTests
{
	private static FileAssociationService Windows(FakeFileClassStore registry) => new(new WindowsFileAssociationPlatform(registry));

	[TestMethod]
	public void Set_OnMacOs_WritesNothingAndReportsTheDeclarationAtBuildTime()
	{
		var service = new FileAssociationService(new MacOSFileAssociationPlatform());

		Assert.IsFalse(service.CanApplyAtRunTime);
		Assert.AreEqual(FileAssociationOutcome.DeclaredAtBuildTime, service.Set(FileAssociationTestHelpers.Request()).Outcome);
		Assert.AreEqual(FileAssociationOutcome.DeclaredAtBuildTime, service.Clear(".prj2", FileAssociationTestHelpers.Executable).Outcome);
		Assert.IsNull(service.GetAssociatedExecutablePath(".prj2"));
	}

	[TestMethod]
	public void Set_OnAnUnsupportedPlatform_ReportsUnsupported()
	{
		var service = new FileAssociationService(new UnsupportedFileAssociationPlatform());

		Assert.IsFalse(service.CanApplyAtRunTime);
		Assert.AreEqual(FileAssociationOutcome.Unsupported, service.Set(FileAssociationTestHelpers.Request()).Outcome);
		Assert.AreEqual(FileAssociationOutcome.Unsupported, service.Clear(".prj2", FileAssociationTestHelpers.Executable).Outcome);
	}

	[TestMethod]
	public void Constructor_OnThisMachine_ChoosesAPlatformThatCanApplyOnlyWhereTheOperatingSystemHasRunTimeAssociations()
	{
		bool expected = OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD();
		Assert.AreEqual(expected, new FileAssociationService().CanApplyAtRunTime);
	}

	[TestMethod]
	public void IsAssociatedWith_TheAssociatedExecutable_IsTrue()
	{
		FileAssociationService service = Windows(new FakeFileClassStore());
		_ = service.Set(FileAssociationTestHelpers.Request());

		Assert.IsTrue(service.IsAssociatedWith(".prj2", FileAssociationTestHelpers.Executable));
	}

	[TestMethod]
	public void IsAssociatedWith_AnotherExecutable_IsFalse()
	{
		FileAssociationService service = Windows(new FakeFileClassStore());
		_ = service.Set(FileAssociationTestHelpers.Request());

		Assert.IsFalse(service.IsAssociatedWith(".prj2", Path.Combine(Path.GetTempPath(), "other.exe")));
	}

	[TestMethod]
	public void IsAssociatedWith_NothingAssociated_IsFalse() =>
		Assert.IsFalse(Windows(new FakeFileClassStore()).IsAssociatedWith(".prj2", FileAssociationTestHelpers.Executable));

	// The registry holds an open command whose program is a bare file name, as the Exec key of a Linux desktop entry often is.
	private static FileAssociationService WithBareProgram(string program, Func<string, string?> findOnPath)
	{
		var registry = new FakeFileClassStore();

		registry.SetValue(".prj2", string.Empty, "Bare.prj2");
		registry.SetValue(@"Bare.prj2\shell\open\command", string.Empty, $"{program} \"%1\"");

		return new FileAssociationService(new WindowsFileAssociationPlatform(registry), findOnPath);
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_ABareProgram_ReturnsItAsWritten()
	{
		FileAssociationService service = WithBareProgram("code", static _ => null);

		Assert.AreEqual("code", service.GetAssociatedExecutablePath(".prj2"));
	}

	[TestMethod]
	public void IsAssociatedWith_ABareProgramThatPathResolves_ComparesTheResolvedFullPath()
	{
		string resolved = Path.Combine(Path.GetTempPath(), "bin", "code");
		FileAssociationService service = WithBareProgram("code", name => name == "code" ? resolved : null);

		Assert.IsTrue(service.IsAssociatedWith(".prj2", resolved));
		Assert.IsFalse(service.IsAssociatedWith(".prj2", Path.Combine(Path.GetTempPath(), "apps", "code")));
	}

	[TestMethod]
	public void IsAssociatedWith_ABareProgramThatPathDoesNotHold_ComparesTheFileNameAndNotTheWorkingDirectory()
	{
		FileAssociationService service = WithBareProgram("code", static _ => null);

		Assert.IsTrue(service.IsAssociatedWith(".prj2", Path.Combine(Path.GetTempPath(), "apps", "code")));
		Assert.IsFalse(service.IsAssociatedWith(".prj2", Path.Combine(Path.GetTempPath(), "apps", "other")));
	}

	[TestMethod]
	public void Clear_AnInvalidExtension_ThrowsBeforeTheRegistryIsTouched()
	{
		var registry = new FakeFileClassStore();

		Assert.ThrowsExactly<ArgumentException>(() => Windows(registry).Clear("prj2", FileAssociationTestHelpers.Executable));
		Assert.AreEqual(0, registry.NotifyCount);
	}

	[TestMethod]
	public void Clear_AnInvalidExecutableOrIdentifier_ThrowsBeforeTheRegistryIsTouched()
	{
		var registry = new FakeFileClassStore();
		FileAssociationService service = Windows(registry);

		Assert.ThrowsExactly<ArgumentException>(() => service.Clear(".prj2", "Tomb Editor.exe"));
		Assert.ThrowsExactly<ArgumentException>(() => service.Clear(".prj2", FileAssociationTestHelpers.Executable, "not valid"));
		Assert.ThrowsExactly<ArgumentNullException>(() => service.Clear(".prj2", null!));
		Assert.AreEqual(0, registry.NotifyCount);
	}

	[TestMethod]
	public void Clear_TheExecutableOfASet_RemovesTheAssociationTheSetDerived()
	{
		var registry = new FakeFileClassStore();
		FileAssociationService service = Windows(registry);
		_ = service.Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Applied, service.Clear(".prj2", FileAssociationTestHelpers.Executable).Outcome);
		Assert.AreEqual(0, registry.KeyCount);
	}

	[TestMethod]
	public void Clear_AnExplicitIdentifier_RemovesTheAssociationOfThatIdentifierAndNoOther()
	{
		var registry = new FakeFileClassStore();
		FileAssociationService service = Windows(registry);

		_ = service.Set(FileAssociationTestHelpers.Request() with { Identifier = "TombEditor.Project" });

		Assert.AreEqual(FileAssociationOutcome.Unchanged, service.Clear(".prj2", FileAssociationTestHelpers.Executable).Outcome);
		Assert.AreEqual(FileAssociationOutcome.Applied, service.Clear(".prj2", FileAssociationTestHelpers.Executable, "TombEditor.Project").Outcome);
		Assert.AreEqual(0, registry.KeyCount);
	}

	[TestMethod]
	public void Clear_AnotherCopyOfTheExecutableThatResolvesTheSameIdentifier_LeavesTheRegistrationOfTheFirstCopy()
	{
		var registry = new FakeFileClassStore();
		FileAssociationService service = Windows(registry);

		string portable = Path.Combine(Path.GetTempPath(), "portable", "Tomb Editor.exe");

		_ = service.Set(FileAssociationTestHelpers.Request());
		registry.ChooseProgram(".prj2", "Tomb_Editor.prj2");

		FileAssociationResult result = service.Clear(".prj2", portable);

		Assert.AreEqual(FileAssociationOutcome.Unchanged, result.Outcome);
		Assert.AreEqual(0, registry.NotifyCount - 1, "Only the Set told the shell.");
		Assert.AreEqual("Tomb_Editor.prj2", registry.GetValue(".prj2", string.Empty));
		Assert.AreEqual("Tomb_Editor.prj2", registry.GetUserChoice(".prj2"));

		Assert.AreEqual(
			$"\"{FileAssociationTestHelpers.Executable}\" \"%1\"",
			registry.GetValue(@"Tomb_Editor.prj2\shell\open\command", string.Empty)
		);
	}

	[TestMethod]
	public void Clear_AReservedKeyAsTheIdentifier_ThrowsBeforeTheRegistryIsTouched()
	{
		var registry = new FakeFileClassStore();
		FileAssociationService service = Windows(registry);

		Assert.ThrowsExactly<ArgumentException>(() => service.Clear(".prj2", FileAssociationTestHelpers.Executable, ".txt"));
		Assert.ThrowsExactly<ArgumentException>(() => service.Clear(".prj2", FileAssociationTestHelpers.Executable, "CLSID"));
		Assert.AreEqual(0, registry.NotifyCount);
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_AnInvalidExtension_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => Windows(new FakeFileClassStore()).GetAssociatedExecutablePath(".a b"));

	[TestMethod]
	public void Set_ANullRequest_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => Windows(new FakeFileClassStore()).Set(null!));

	[TestMethod]
	public void IsInEffect_OfTheOutcomes_IsTrueForAppliedAndUnchangedOnly()
	{
		Assert.IsTrue(new FileAssociationResult(FileAssociationOutcome.Applied).IsInEffect);
		Assert.IsTrue(new FileAssociationResult(FileAssociationOutcome.Unchanged).IsInEffect);
		Assert.IsFalse(new FileAssociationResult(FileAssociationOutcome.DeclaredAtBuildTime).IsInEffect);
		Assert.IsFalse(new FileAssociationResult(FileAssociationOutcome.Failed, "x").IsInEffect);
	}

	[TestMethod]
	[DataRow("\"C:\\Program Files\\Tomb Editor\\TombEditor.exe\" \"%1\"", "C:\\Program Files\\Tomb Editor\\TombEditor.exe")]
	[DataRow("C:\\tools\\viewer.exe %1", "C:\\tools\\viewer.exe")]
	[DataRow("   ", null)]
	[DataRow("\"\" %1", null)]
	public void ExtractExecutable_OfACommandLine_ReturnsTheFirstToken(string commandLine, string? expected) =>
		Assert.AreEqual(expected, ExecutableCommandLine.ExtractExecutable(commandLine));
}
