namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>
/// Covers the registry entries of an association, against a registry in memory so the suite runs on every platform.
/// </summary>
[TestClass]
public sealed class WindowsFileAssociationPlatformTests
{
	private readonly FakeFileClassStore _registry = new();

	private WindowsFileAssociationPlatform Platform => new(_registry);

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
		Assert.AreEqual(@"Applications\notepad.exe", result.Detail);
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
		Assert.AreEqual(notified, _registry.NotifyCount);
	}

	[TestMethod]
	public void Set_WhenTheRequestReplacesTheUserChoice_DeletesTheChoiceSoTheAssociationTakesEffect()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", @"Applications\notepad.exe");

		FileAssociationResult result = Platform.Set(FileAssociationTestHelpers.Request(replacesUserChoice: true));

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

		FileAssociationResult same = Platform.Set(FileAssociationTestHelpers.Request(replacesUserChoice: true));

		FileAssociationResult changed = Platform.Set(
			FileAssociationTestHelpers.Request(description: "Another description", replacesUserChoice: true)
		);

		Assert.AreEqual(FileAssociationOutcome.Unchanged, same.Outcome);
		Assert.AreEqual(FileAssociationOutcome.Applied, changed.Outcome);
		Assert.AreEqual("Tomb_Editor.prj2", _registry.GetUserChoice(".prj2"), "A choice that names this association is the user's yes.");
	}

	[TestMethod]
	public void Set_ARegistryThatRefusesTheWrite_ReportsFailedWithTheReason()
	{
		_registry.WriteFailure = new UnauthorizedAccessException("Access to the registry key is denied.");

		FileAssociationResult result = Platform.Set(FileAssociationTestHelpers.Request());

		Assert.AreEqual(FileAssociationOutcome.Failed, result.Outcome);
		Assert.AreEqual("Access to the registry key is denied.", result.Detail);
		Assert.AreEqual(0, _registry.NotifyCount);
	}

	[TestMethod]
	public void Clear_AnAssociation_RemovesTheExtensionTheIdentifierAndTheChoice()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", "Tomb_Editor.prj2");

		FileAssociationResult result = Platform.Clear(".prj2");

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

		FileAssociationResult result = Platform.Clear(".prj2");

		Assert.AreEqual(FileAssociationOutcome.Applied, result.Outcome);
		Assert.AreEqual(@"Applications\notepad.exe", _registry.GetUserChoice(".prj2"));
		Assert.IsNull(_registry.GetValue(".prj2", string.Empty));
	}

	[TestMethod]
	public void Clear_NothingAssociated_ReportsUnchanged()
	{
		FileAssociationResult result = Platform.Clear(".prj2");

		Assert.AreEqual(FileAssociationOutcome.Unchanged, result.Outcome);
		Assert.AreEqual(0, _registry.NotifyCount);
	}

	[TestMethod]
	public void Clear_OneExtension_LeavesTheAssociationOfAnother()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request(".prj2"));
		_ = Platform.Set(FileAssociationTestHelpers.Request(".wad2"));

		_ = Platform.Clear(".prj2");

		Assert.IsNull(_registry.GetValue(".prj2", string.Empty));
		Assert.AreEqual("Tomb_Editor.wad2", _registry.GetValue(".wad2", string.Empty));
	}

	[TestMethod]
	public void GetAssociatedExecutable_AfterASet_ReturnsTheExecutable()
	{
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		Assert.AreEqual(FileAssociationTestHelpers.Executable, Platform.GetAssociatedExecutable(".prj2"));
	}

	[TestMethod]
	public void GetAssociatedExecutable_WhenTheUserChoseAProgram_FollowsTheChoice()
	{
		_registry.SetValue(@"Applications\notepad.exe\shell\open\command", string.Empty, "\"C:\\Windows\\notepad.exe\" %1");
		_ = Platform.Set(FileAssociationTestHelpers.Request());
		_registry.ChooseProgram(".prj2", @"Applications\notepad.exe");

		Assert.AreEqual(@"C:\Windows\notepad.exe", Platform.GetAssociatedExecutable(".prj2"));
	}

	[TestMethod]
	public void GetAssociatedExecutable_NothingAssociated_ReturnsNull() => Assert.IsNull(Platform.GetAssociatedExecutable(".prj2"));

	[TestMethod]
	public void GetAssociatedExecutable_AnIdentifierWithoutACommand_ReturnsNull()
	{
		_registry.SetValue(".prj2", string.Empty, "Orphan");
		Assert.IsNull(Platform.GetAssociatedExecutable(".prj2"));
	}

	[TestMethod]
	public void CanApplyAtRunTime_Windows_IsTrue() => Assert.IsTrue(Platform.CanApplyAtRunTime);
}
