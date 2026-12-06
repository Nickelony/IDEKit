namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Puts a folder where the lock file of a name belongs, so that the operating system denies every open of the file,
/// as it does for a lock file that another user owns.
/// </summary>
internal sealed class FakeForeignLockFile : IDisposable
{
	private readonly string _path;

	/// <summary>Blocks the lock file of the name until the instance is disposed.</summary>
	internal FakeForeignLockFile(string appName)
	{
		string folder = InstanceLockFolder.Resolve(
			OperatingSystem.IsWindows() ? null : Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
		);

		InstanceLockFolder.Ensure(folder);

		_path = Path.Combine(folder, $"{SingleInstanceGate.PipeNameOf(appName)}.lock");
		Directory.CreateDirectory(_path);
	}

	public void Dispose() => Directory.Delete(_path);
}
