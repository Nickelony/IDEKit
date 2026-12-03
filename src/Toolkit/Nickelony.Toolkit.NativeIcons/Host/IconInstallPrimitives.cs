namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// The questions and calls of the installer that depend on the operating system, so a test replaces them.
/// </summary>
/// <param name="IsLinux">Whether the host runs on Linux or another system with the freedesktop layout.</param>
/// <param name="IsMacOS">Whether the host runs on macOS.</param>
/// <param name="IsWindows">Whether the host runs on Windows.</param>
/// <param name="NotifyShell">Tells the Windows shell that icons changed.</param>
/// <param name="GetUtcNow">Reads the clock that stamps a touched bundle.</param>
internal sealed record IconInstallPrimitives(
	Func<bool> IsLinux,
	Func<bool> IsMacOS,
	Func<bool> IsWindows,
	Action NotifyShell,
	Func<DateTime> GetUtcNow
)
{
	/// <summary>The primitives of the machine the host runs on.</summary>
	internal static IconInstallPrimitives ForThisMachine()
	{
		return new(
			IsLinux: () => OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD(),
			IsMacOS: OperatingSystem.IsMacOS,
			IsWindows: OperatingSystem.IsWindows,

			NotifyShell: () =>
			{
				if (OperatingSystem.IsWindows())
					ShellIconInterop.NotifyAssociationChanged();
			},

			GetUtcNow: () => DateTime.UtcNow
		);
	}
}
