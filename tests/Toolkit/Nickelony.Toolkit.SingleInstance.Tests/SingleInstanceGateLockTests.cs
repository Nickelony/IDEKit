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
	public void TryAcquire_KeepsTheLockFileInTheFolderOfTheUserAndNotInTheSharedTemporaryFolder()
	{
		string name = UniqueName();

		string folder = InstanceLockFolder.Resolve(
			OperatingSystem.IsWindows() ? null : Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		);

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner));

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
		using var temp = new TemporaryDirectory();
		string folder = Path.Combine(temp.Path, "locks");

		InstanceLockFolder.Ensure(folder);

		Assert.AreEqual(OwnerFolder, File.GetUnixFileMode(folder));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public void EnsureLockFolder_OnUnix_TakesAwayTheAccessOfOthersFromAnExistingFolderOfTheUser()
	{
		using var temp = new TemporaryDirectory();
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
	public void TryAcquire_OnUnix_CreatesTheLockFileForItsOwnerAlone()
	{
		string name = UniqueName();

		string folder = InstanceLockFolder.Resolve(
			Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		);

		Assert.IsTrue(SingleInstanceGate.TryAcquire(name, out SingleInstanceGate? owner));

		using (owner)
		{
			string lockFile = Assert.ContainsSingle(Directory.GetFiles(folder, $"*{name}*.lock"));

			Assert.AreEqual(OwnerFile, File.GetUnixFileMode(lockFile));
			Assert.AreEqual(OwnerFolder, File.GetUnixFileMode(folder));
		}
	}
}
