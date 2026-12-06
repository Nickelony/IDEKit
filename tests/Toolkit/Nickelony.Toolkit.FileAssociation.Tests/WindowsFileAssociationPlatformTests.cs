namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>
/// Covers the registry entries of an association, against a registry in memory so the suite runs on every platform.
/// </summary>
[TestClass]
public sealed class WindowsFileAssociationPlatformTests
{
	private readonly FakeFileClassStore _registry = new();

	private WindowsFileAssociationPlatform Platform => new(_registry);

	private void RegisterAnotherProgram()
	{
		_registry.SetValue(".lua", string.Empty, "VSCode.lua");
		_registry.SetValue(".txt", string.Empty, "VSCode.lua");
		_registry.SetValue(@".lua\OpenWithProgids", "VSCode.lua", string.Empty);
		_registry.SetValue(@"VSCode.lua\shell\open\command", string.Empty, "\"C:\\Code\\Code.exe\" \"%1\"");
	}

	[TestMethod]
	public void Set_AnEmptyRegistry_WritesTheExtensionTheIdentifierTheIconAndTheCommand()
	{
		FileAssociationResult result = Platform.Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.AreEqual("Tomb_Editor.prj2", _registry.GetValue(".prj2", string.Empty));
		Assert.AreEqual("TombEditor Project File", _registry.GetValue("Tomb_Editor.prj2", string.Empty));
		Assert.AreEqual($"\"{FileAssociationTestHelpers.Icon}\"", _registry.GetValue(@"Tomb_Editor.prj2\DefaultIcon", string.Empty));

		Assert.AreEqual(
			$"\"{FileAssociationTestHelpers.Executable}\" \"%1\"",
			_registry.GetValue(@"Tomb_Editor.prj2\shell\open\command", string.Empty)
		);

		Assert.AreEqual(1, _registry.NotifyCount);
	}

	[TestMethod]
	public void Set_WithoutAnIconPath_ShowsTheIconOfTheExecutable()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request(withIcon: false));
		Assert.AreEqual($"\"{FileAssociationTestHelpers.Executable}\",0", _registry.GetValue(@"Tomb_Editor.prj2\DefaultIcon", string.Empty));
	}

	[TestMethod]
	public void Set_TheSameRequestAgain_ReportsUnchangedAndDoesNotNotifyTheShell()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());

		FileAssociationResult second = Platform.Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Unchanged, second.Outcome);
		Assert.AreEqual(1, _registry.NotifyCount);
	}

	[TestMethod]
	public void Set_AnotherExecutable_ReplacesTheCommand()
	{
		string other = Path.Combine(Path.GetTempPath(), "apps", "Other.exe");

		_ = Platform.Set(FileAssociationTestHelpers.Request());
		FileAssociationResult result = Platform.Set(FileAssociationTestHelpers.Request(executable: other));

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.AreEqual($"\"{other}\" \"%1\"", _registry.GetValue(@"Other.prj2\shell\open\command", string.Empty));
		Assert.AreEqual("Other.prj2", _registry.GetValue(".prj2", string.Empty));
	}

	[TestMethod]
	public void Set_WhenTheUserChoseAnotherProgram_LeavesTheChoiceAndReportsThatItWins()
	{
		_registry.ChooseProgram(".prj2", @"Applications\notepad.exe");

		FileAssociationResult result = Platform.Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.OverriddenByUserChoice, result.Outcome);
		Assert.AreEqual(@"Applications\notepad.exe", result.UserChoiceIdentifier);
		Assert.AreEqual("The user chose another program ('Applications\\notepad.exe') in the Windows settings, and that choice wins.", result.Message);
		Assert.IsFalse(result.IsInEffect);
		Assert.AreEqual(@"Applications\notepad.exe", _registry.GetUserChoice(".prj2"), "The choice of the user stays.");
		Assert.AreEqual("Tomb_Editor.prj2", _registry.GetValue(".prj2", string.Empty), "The association is registered for the day the choice goes.");
	}

	[TestMethod]
	public void Set_WhenTheUserChoseAnotherProgram_ReportsThatItWinsAgainAndWritesNothingTheSecondTime()
	{
		_registry.ChooseProgram(".prj2", @"Applications\notepad.exe");
		_ = Platform.Set(FileAssociationTestHelpers.Request());

		int notified = _registry.NotifyCount;

		FileAssociationResult second = Platform.Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.OverriddenByUserChoice, second.Outcome);
		Assert.AreEqual(@"Applications\notepad.exe", second.UserChoiceIdentifier);
		Assert.IsNotNull(second.Message);
		Assert.AreEqual(notified, _registry.NotifyCount);
	}

	[TestMethod]
	public void Set_WhenTheRequestReplacesTheUserChoice_DeletesTheChoiceSoTheAssociationTakesEffect()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", @"Applications\notepad.exe");

		FileAssociationResult result = Platform.Set(FileAssociationTestHelpers.Request(replaceUserChoice: true));

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.IsTrue(result.IsInEffect);
		Assert.IsNull(_registry.GetUserChoice(".prj2"));
		Assert.AreEqual(2, _registry.NotifyCount, "The shell is told once more.");
	}

	[TestMethod]
	public void Set_WhenTheUserChoseThisAssociation_KeepsTheChoiceEvenForARequestThatReplacesIt()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", "Tomb_Editor.prj2");

		FileAssociationResult same = Platform.Set(FileAssociationTestHelpers.Request(replaceUserChoice: true));

		FileAssociationResult changed = Platform.Set(
			FileAssociationTestHelpers.Request(description: "Another description", replaceUserChoice: true)
		);

		Assert.AreEqual(FileAssociationOutcome.Unchanged, same.Outcome);
		Assert.AreEqual(FileAssociationOutcome.Applied, changed.Outcome);
		Assert.AreEqual("Tomb_Editor.prj2", _registry.GetUserChoice(".prj2"), "A choice that names this association is the user's yes.");
	}

	[TestMethod]
	public void Set_ARegistryThatRefusesTheWrite_ReportsFailedWithTheMessage()
	{
		_registry.WriteFailure = new UnauthorizedAccessException("Access to the registry key is denied.");

		FileAssociationResult result = Platform.Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Failed, result.Outcome);
		Assert.AreEqual("Access to the registry key is denied.", result.Message);
		Assert.AreSame(_registry.WriteFailure, result.Exception);
		Assert.AreEqual(0, _registry.NotifyCount);
	}

	[TestMethod]
	public void Clear_AnAssociation_RemovesTheExtensionTheIdentifierAndTheChoice()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", "Tomb_Editor.prj2");

		FileAssociationResult result = Platform.Clear(".prj2", FileAssociationTestHelpers.Executable, "Tomb_Editor.prj2");

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.AreEqual(0, _registry.KeyCount);
		Assert.IsNull(_registry.GetUserChoice(".prj2"));
		Assert.AreEqual(2, _registry.NotifyCount);
	}

	[TestMethod]
	public void Clear_WhenTheUserChoseAnotherProgram_KeepsTheChoiceOfTheUser()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", @"Applications\notepad.exe");

		FileAssociationResult result = Platform.Clear(".prj2", FileAssociationTestHelpers.Executable, "Tomb_Editor.prj2");

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.AreEqual(@"Applications\notepad.exe", _registry.GetUserChoice(".prj2"));
		Assert.IsNull(_registry.GetValue(".prj2", string.Empty));
	}

	[TestMethod]
	public void Clear_NothingAssociated_ReportsUnchanged()
	{
		FileAssociationResult result = Platform.Clear(".prj2", FileAssociationTestHelpers.Executable, "Tomb_Editor.prj2");

		Assert.AreEqual(FileAssociationOutcome.Unchanged, result.Outcome);
		Assert.AreEqual(0, _registry.NotifyCount);
	}

	[TestMethod]
	public void Clear_OneExtension_LeavesTheAssociationOfAnother()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request(".prj2"));
		_ = Platform.Set(FileAssociationTestHelpers.Request(".wad2"));

		_ = Platform.Clear(".prj2", FileAssociationTestHelpers.Executable, "Tomb_Editor.prj2");

		Assert.IsNull(_registry.GetValue(".prj2", string.Empty));
		Assert.AreEqual("Tomb_Editor.wad2", _registry.GetValue(".wad2", string.Empty));
	}

	[TestMethod]
	public void Clear_AnExtensionThatNamesAnotherProgram_LeavesItsRegistrationAndEveryOtherExtensionOfIt()
	{
		RegisterAnotherProgram();

		FileAssociationResult result = Platform.Clear(".lua", FileAssociationTestHelpers.Executable, "Tomb_Editor.lua");

		Assert.AreEqual(FileAssociationOutcome.Unchanged, result.Outcome);
		Assert.AreEqual(0, _registry.NotifyCount);
		Assert.AreEqual("VSCode.lua", _registry.GetValue(".lua", string.Empty));
		Assert.AreEqual("VSCode.lua", _registry.GetValue(".txt", string.Empty));
		Assert.AreEqual("\"C:\\Code\\Code.exe\" \"%1\"", _registry.GetValue(@"VSCode.lua\shell\open\command", string.Empty));
		Assert.AreEqual(string.Empty, _registry.GetValue(@".lua\OpenWithProgids", "VSCode.lua"));
	}

	[TestMethod]
	public void Clear_AfterAnotherProgramTookTheExtension_RemovesOnlyTheRegistrationOfThisApplication()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request(".lua"));
		RegisterAnotherProgram();

		FileAssociationResult result = Platform.Clear(".lua", FileAssociationTestHelpers.Executable, "Tomb_Editor.lua");

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.IsNull(_registry.GetValue(@"Tomb_Editor.lua\shell\open\command", string.Empty));
		Assert.AreEqual("VSCode.lua", _registry.GetValue(".lua", string.Empty));
		Assert.AreEqual(string.Empty, _registry.GetValue(@".lua\OpenWithProgids", "VSCode.lua"));
	}

	[TestMethod]
	public void Clear_AnExtensionWithOtherProgramsInItsKey_ResetsTheDefaultAndKeepsTheKey()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request(".lua"));
		_registry.SetValue(@".lua\OpenWithProgids", "VSCode.lua", string.Empty);

		_ = Platform.Clear(".lua", FileAssociationTestHelpers.Executable, "Tomb_Editor.lua");

		Assert.IsNull(_registry.GetValue(".lua", string.Empty));
		Assert.AreEqual(string.Empty, _registry.GetValue(@".lua\OpenWithProgids", "VSCode.lua"));
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_AfterASet_ReturnsTheExecutable()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		Assert.AreEqual(FileAssociationTestHelpers.Executable, Platform.GetAssociatedExecutablePath(".prj2"));
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_WhenTheUserChoseAProgram_FollowsTheChoice()
	{
		_registry.SetValue(@"Applications\notepad.exe\shell\open\command", string.Empty, "\"C:\\Windows\\notepad.exe\" %1");
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", @"Applications\notepad.exe");

		Assert.AreEqual(@"C:\Windows\notepad.exe", Platform.GetAssociatedExecutablePath(".prj2"));
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_NothingAssociated_ReturnsNull() => Assert.IsNull(Platform.GetAssociatedExecutablePath(".prj2"));

	[TestMethod]
	public void GetAssociatedExecutablePath_AnIdentifierWithoutACommand_ReturnsNull()
	{
		_registry.SetValue(".prj2", string.Empty, "Orphan");
		Assert.IsNull(Platform.GetAssociatedExecutablePath(".prj2"));
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_WhenTheRegistryCannotBeRead_ReturnsNull()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());

		Exception[] failures = [new UnauthorizedAccessException(), new System.Security.SecurityException(), new IOException()];

		foreach (Exception failure in failures)
		{
			_registry.ReadFailure = failure;

			Assert.IsNull(Platform.GetAssociatedExecutablePath(".prj2"), failure.GetType().Name);
		}
	}

	[TestMethod]
	public void GetAssociatedExecutablePath_AnExceptionThatIsNoRegistryFailure_Propagates()
	{
		_registry.ReadFailure = new InvalidOperationException("A bug, not a registry failure.");

		Assert.ThrowsExactly<InvalidOperationException>(() => Platform.GetAssociatedExecutablePath(".prj2"));
	}

	[TestMethod]
	public void CanApplyAtRunTime_Windows_IsTrue() => Assert.IsTrue(Platform.CanApplyAtRunTime);
}
