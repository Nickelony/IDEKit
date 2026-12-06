using System.Runtime.Versioning;

namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Covers where the lock file lives and who may enter it: a folder of the user that no other user can reach.
/// </summary>
[TestClass]
public sealed class SingleInstanceGateLockTests
{
	private const UnixFileMode OwnerFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
	private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

	private static string UniqueName() => $"t{Guid.NewGuid():N}"[..20];

	private static string RootedFolder(string name) => Path.Combine(Path.GetTempPath(), name);

	[TestMethod]
	public void ResolveLockFolder_WithARuntimeFolder_LivesBelowIt()
	{
		string runtime = RootedFolder("run-user");

		string folder = InstanceLockFolder.Resolve(runtime, RootedFolder("home-data"));

		Assert.AreEqual(Path.Combine(runtime, "Nickelony.Toolkit.SingleInstance"), folder);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("relative/run")]
	public void ResolveLockFolder_WithoutAUsableRuntimeFolder_LivesBelowTheLocalApplicationData(string? runtime)
	{
		string data = RootedFolder("home-data");

		string folder = InstanceLockFolder.Resolve(runtime, data);

		Assert.AreEqual(Path.Combine(data, "Nickelony.Toolkit.SingleInstance"), folder);
	}

	[TestMethod]
	public void ResolveLockFolder_ForAUserWithoutAHomeFolder_Throws()
	{
		UnauthorizedAccessException exception = Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
			InstanceLockFolder.Resolve(null, string.Empty)
		);

		Assert.Contains("per-user folder", exception.Message);
	}

	[TestMethod]
	public void Acquire_ForAFreeName_ReportsTheOwnerWithItsGateAndNoException()
	{
		SingleInstanceAcquireResult result = SingleInstanceGate.Acquire(UniqueName());

		using SingleInstanceGate? gate = result.Gate;

		Assert.AreEqual(SingleInstanceAcquireOutcome.Owner, result.Outcome);
		Assert.IsNotNull(gate);
		Assert.IsNull(result.Exception);
	}

	[TestMethod]
	public void Acquire_ForANameAnotherInstanceOwns_ReportsAlreadyOwnedWithNoGateAndNoException()
	{
		string name = UniqueName();

		using SingleInstanceGate owner = TestGates.Acquire(name);

		SingleInstanceAcquireResult result = SingleInstanceGate.Acquire(name);

		Assert.AreEqual(SingleInstanceAcquireOutcome.AlreadyOwned, result.Outcome);
		Assert.IsNull(result.Gate);
		Assert.IsNull(result.Exception);
	}

	[TestMethod]
	public void Acquire_WhenTheLockFileCannotBeOpened_ReportsUnavailableWithTheFailureAndDoesNotThrow()
	{
		string name = UniqueName();

		using var blocked = new FakeForeignLockFile(name);

		SingleInstanceAcquireResult result = SingleInstanceGate.Acquire(name);

		Assert.AreEqual(SingleInstanceAcquireOutcome.Unavailable, result.Outcome);
		Assert.IsNull(result.Gate);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(result.Exception);
	}

	[TestMethod]
	public void Acquire_WithANullName_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => SingleInstanceGate.Acquire(null!));

	[TestMethod]
	public void Acquire_WithNoOptions_OwnsTheNameAsTheDefaultOptionsDo()
	{
		string name = UniqueName();

		using SingleInstanceGate withNull = TestGates.Acquire(name, options: null);

		SingleInstanceAcquireResult second = SingleInstanceGate.Acquire(name, SingleInstanceGateOptions.Default);

		Assert.AreEqual(SingleInstanceAcquireOutcome.AlreadyOwned, second.Outcome);
		Assert.IsNull(second.Gate);
	}

	[TestMethod]
	public void Default_OfTheGateOptions_SetsNoHook()
	{
		Assert.IsNull(SingleInstanceGateOptions.Default.HandleArguments);
		Assert.IsNull(SingleInstanceGateOptions.Default.Dispatcher);
		Assert.IsNull(SingleInstanceGateOptions.Default.HandleCloseRequestAsync);
		Assert.IsNull(SingleInstanceGateOptions.Default.ReportFault);
	}

	[TestMethod]
	public void Acquire_KeepsTheLockFileInTheFolderOfTheUserAndNotInTheSharedTemporaryFolder()
	{
		string name = UniqueName();

		string folder = InstanceLockFolder.Resolve(
			OperatingSystem.IsWindows() ? null : Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		);

		SingleInstanceGate owner = TestGates.Acquire(name);

		using (owner)
		{
			Assert.HasCount(1, Directory.GetFiles(folder, $"*{name}*.lock"));
			Assert.IsEmpty(Directory.GetFiles(Path.GetTempPath(), $"*{name}*.lock"));
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public void EnsureLockFolder_OnUnix_CreatesTheFolderForItsOwnerAlone()
	{
		using var temp = new TemporaryFolder();
		string folder = Path.Combine(temp.Path, "locks");

		InstanceLockFolder.Ensure(folder);

		Assert.AreEqual(OwnerFolder, File.GetUnixFileMode(folder));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public void EnsureLockFolder_OnUnix_TakesAwayTheAccessOfOthersFromAnExistingFolderOfTheUser()
	{
		using var temp = new TemporaryFolder();
		string folder = Path.Combine(temp.Path, "locks");

		Directory.CreateDirectory(folder);

		File.SetUnixFileMode(
			folder,

			UnixFileMode.UserRead
				| UnixFileMode.UserWrite
				| UnixFileMode.UserExecute
				| UnixFileMode.OtherRead
				| UnixFileMode.OtherWrite
				| UnixFileMode.OtherExecute
		);

		InstanceLockFolder.Ensure(folder);

		Assert.AreEqual(OwnerFolder, File.GetUnixFileMode(folder));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public void Acquire_OnUnix_CreatesTheLockFileForItsOwnerAlone()
	{
		string name = UniqueName();

		string folder = InstanceLockFolder.Resolve(
			Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		);

		SingleInstanceGate owner = TestGates.Acquire(name);

		using (owner)
		{
			string lockFile = Assert.ContainsSingle(Directory.GetFiles(folder, $"*{name}*.lock"));

			Assert.AreEqual(OwnerFile, File.GetUnixFileMode(lockFile));
			Assert.AreEqual(OwnerFolder, File.GetUnixFileMode(folder));
		}
	}
}
