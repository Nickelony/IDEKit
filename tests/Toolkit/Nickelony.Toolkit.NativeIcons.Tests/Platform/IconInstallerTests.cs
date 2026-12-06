using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the installation for the current user: the copy of a staged tree, the cache tool, the shell notification
/// and the touch of a bundle.
/// </summary>
[TestClass]
public sealed class IconInstallerTests : IDisposable
{
	private readonly DesktopTreeTestHost _tree = new();
	private readonly ScriptedProcessRunner _runner = new();

	public required TestContext TestContext { get; set; }

	public void Dispose() => _tree.Dispose();

	private IconInstaller Installer(bool linux = false, bool mac = false, bool windows = false, Action? notify = null, DateTime? now = null)
	{
		return new(
			_tree.Roots,
			_runner,

			new IconInstallPrimitives(
				IsLinux: () => linux,
				IsMacOS: () => mac,
				IsWindows: () => windows,
				NotifyShell: notify ?? (() => { }),
				GetUtcNow: () => now ?? DateTime.UtcNow
			)
		);
	}

	private string Stage()
	{
		string staging = Path.Combine(_tree.Home, "staging");

		_tree.WriteBytes(Path.Combine("home", "staging", "share", "icons", "hicolor", "32x32", "apps", "tool.png"), [1, 2, 3]);
		_tree.WriteBytes(Path.Combine("home", "staging", "share", "icons", "hicolor", "scalable", "apps", "tool.svg"), [4, 5]);

		return staging;
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_AStagedTree_IsCopiedIntoTheIconFolderOfTheUser()
	{
		string staging = Stage();
		string target = Path.Combine(_tree.DataHome, "icons", "hicolor");

		_runner.Succeed($"gtk-update-icon-cache -f -t {target}");

		IconInstallResult result = await Installer(linux: true).InstallLinuxThemeAsync(staging, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconInstallOutcome.Installed, result.Outcome, result.Message);
		Assert.IsTrue(result.Succeeded);
		Assert.IsNull(result.Message);

		Assert.AreSequenceEqual(
			new byte[] { 1, 2, 3 },
			await File.ReadAllBytesAsync(Path.Combine(path1: target, path2: "32x32", path3: "apps", path4: "tool.png"), TestContext.CancellationToken)
		);

		Assert.AreSequenceEqual(
			new byte[] { 4, 5 },

			await File.ReadAllBytesAsync(
				Path.Combine(path1: target, path2: "scalable", path3: "apps", path4: "tool.svg"),
				TestContext.CancellationToken
			)
		);

		Assert.HasCount(2, result.CopiedPaths);
		Assert.AreSequenceEqual([$"gtk-update-icon-cache -f -t {target}"], [.. _runner.CommandLines]);
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_WithoutTheCacheTool_InstallsAndSaysTheCacheWasNotRefreshed()
	{
		IconInstallResult result = await Installer(linux: true).InstallLinuxThemeAsync(Stage(), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconInstallOutcome.Installed, result.Outcome);
		Assert.Contains("not installed", result.Message!);
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_ACacheToolThatFails_InstallsAndSaysSo()
	{
		_runner.Answer($"gtk-update-icon-cache -f -t {Path.Combine(_tree.DataHome, "icons", "hicolor")}", 1);

		IconInstallResult result = await Installer(linux: true).InstallLinuxThemeAsync(Stage(), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconInstallOutcome.Installed, result.Outcome);
		Assert.Contains("not refreshed", result.Message!);
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_AnotherThemeName_CopiesThatTheme()
	{
		string staging = Path.Combine(_tree.Home, "staging");
		_tree.WriteBytes(Path.Combine("home", "staging", "share", "icons", "mytheme", "16x16", "apps", "x.png"), [9]);

		IconInstallResult result = await Installer(linux: true).InstallLinuxThemeAsync(staging, "mytheme", TestContext.CancellationToken);

		Assert.IsTrue(File.Exists(Path.Combine(_tree.DataHome, "icons", "mytheme", "16x16", "apps", "x.png")));
		Assert.HasCount(1, result.CopiedPaths);
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_ANewerCopy_ReplacesTheInstalledFile()
	{
		string staging = Stage();
		string installed = _tree.WriteBytes(Path.Combine("home", ".local", "share", "icons", "hicolor", "32x32", "apps", "tool.png"), [7, 7, 7, 7]);

		await Installer(linux: true).InstallLinuxThemeAsync(staging, cancellationToken: TestContext.CancellationToken);

		Assert.AreSequenceEqual(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(installed, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_NoStagedTheme_HasNothingToInstall()
	{
		IconInstallResult result = await Installer(linux: true)
			.InstallLinuxThemeAsync(Path.Combine(_tree.Home, "empty"), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconInstallOutcome.NothingToInstall, result.Outcome);
		Assert.IsEmpty(_runner.CommandLines);
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_OnAnotherSystem_IsUnsupported()
	{
		IconInstallResult result = await Installer(windows: true).InstallLinuxThemeAsync(Stage(), cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconInstallOutcome.Unsupported, result.Outcome);
		Assert.IsFalse(Directory.Exists(Path.Combine(_tree.DataHome, "icons")));
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_AFileInTheWayOfTheIconFolder_ReportsFailedWithTheException()
	{
		string staging = Stage();

		Directory.CreateDirectory(_tree.DataHome);

		await File.WriteAllTextAsync(Path.Combine(_tree.DataHome, "icons"), "x", TestContext.CancellationToken);

		IconInstallResult result = await Installer(linux: true).InstallLinuxThemeAsync(staging, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(IconInstallOutcome.Failed, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.AreEqual(result.Exception.Message, result.Message);
	}

	[TestMethod]
	public async Task InstallLinuxThemeAsync_ACanceledToken_ReportsCanceled()
	{
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		IconInstallResult result = await Installer(linux: true).InstallLinuxThemeAsync(Stage(), cancellationToken: cancellation.Token);

		Assert.AreEqual(IconInstallOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	[DataRow("a/b")]
	[DataRow("..")]
	[DataRow(".hidden")]
	public async Task InstallLinuxThemeAsync_ANameThatIsNoPlainFolder_ThrowsArgumentException(string theme)
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			Installer(linux: true).InstallLinuxThemeAsync("root", theme, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public void NotifyWindowsShell_OnWindows_CallsTheShell()
	{
		int calls = 0;

		IconInstallResult result = Installer(windows: true, notify: () => calls++).NotifyWindowsShell();

		Assert.AreEqual(IconInstallOutcome.Installed, result.Outcome);
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public void NotifyWindowsShell_OnAnotherSystem_IsUnsupportedAndCallsNothing()
	{
		int calls = 0;

		IconInstallResult result = Installer(linux: true, notify: () => calls++).NotifyWindowsShell();

		Assert.AreEqual(IconInstallOutcome.Unsupported, result.Outcome);
		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void TouchMacOSBundle_OnMacOS_SetsTheModificationTimeOfTheBundle()
	{
		string bundle = Directory.CreateDirectory(Path.Combine(_tree.Home, "Test.app")).FullName;
		var stamp = new DateTime(year: 2030, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc);

		IconInstallResult result = Installer(mac: true, now: stamp).TouchMacOSBundle(bundle);

		Assert.AreEqual(IconInstallOutcome.Installed, result.Outcome);
		Assert.AreEqual(stamp, Directory.GetLastWriteTimeUtc(bundle));
	}

	[TestMethod]
	public void TouchMacOSBundle_AMissingBundle_HasNothingToInstall() =>
		Assert.AreEqual(IconInstallOutcome.NothingToInstall, Installer(mac: true).TouchMacOSBundle(Path.Combine(_tree.Home, "Nope.app")).Outcome);

	[TestMethod]
	public void TouchMacOSBundle_OnAnotherSystem_IsUnsupported() =>
		Assert.AreEqual(IconInstallOutcome.Unsupported, Installer(linux: true).TouchMacOSBundle(_tree.Home).Outcome);
}
