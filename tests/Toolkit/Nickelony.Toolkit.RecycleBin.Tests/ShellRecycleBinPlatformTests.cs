namespace Nickelony.Toolkit.RecycleBin.Tests;

/// <summary>
/// Covers the answer of the package on a system that is not Windows, and the platform guard of a host: the class is not marked
/// for Windows, so the project compiles only while a call that <see cref="ShellRecycleBin.CanRecycle"/> guards raises no CA1416.
/// </summary>
[TestClass]
public sealed class ShellRecycleBinPlatformTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	// The pattern of the readme and the guide. It is never run on Windows, because it would recycle; there the compiler is the test.
	private static async Task GuardedRecycle(string path, CancellationToken cancellationToken)
	{
		if (ShellRecycleBin.CanRecycle(path))
			_ = await ShellRecycleBin.RecycleAsync(path, cancellationToken);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public async Task CanRecycle_OffWindows_IsFalseAndTheGuardedPatternDoesNothing()
	{
		Assert.IsFalse(ShellRecycleBin.CanRecycle(Path.GetTempPath()));

		await GuardedRecycle(Path.Combine(Path.GetTempPath(), "never-touched"), Token);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Recycle_OffWindows_ThrowsPlatformNotSupportedBeforeLookingAtTheItem()
	{
		string existing = Path.GetTempPath();
		string missing = Path.Combine(existing, "missing-" + Guid.NewGuid().ToString("N"));

#pragma warning disable CA1416 // The call is made off Windows on purpose: that is what the test pins.
		Assert.ThrowsExactly<PlatformNotSupportedException>(() => ShellRecycleBin.Recycle(existing));
		Assert.ThrowsExactly<PlatformNotSupportedException>(() => ShellRecycleBin.Recycle(missing));
		Assert.ThrowsExactly<PlatformNotSupportedException>(() => ShellRecycleBin.RecycleAsync(existing));
#pragma warning restore CA1416
	}
}
