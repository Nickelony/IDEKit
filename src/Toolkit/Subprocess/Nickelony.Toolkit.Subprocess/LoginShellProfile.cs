namespace Nickelony.Toolkit.Subprocess;

/// <summary>What the read of a login shell needs to know about the host and its platform.</summary>
/// <param name="IsUnixLike">Whether the platform has login shells: macOS, Linux and FreeBSD.</param>
/// <param name="IsMacOS">Whether the host runs on macOS.</param>
/// <param name="GetVariable">
/// Reads a variable of the environment of the process, or answers <see langword="null"/> for one that is not set.
/// </param>
/// <param name="FileExists">Tells whether a file exists at a path.</param>
internal sealed record LoginShellProfile(bool IsUnixLike, bool IsMacOS, Func<string, string?> GetVariable, Func<string, bool> FileExists)
{
	internal static LoginShellProfile Current { get; } =
		new(
			IsUnixLike: OperatingSystem.IsMacOS() || OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD(),
			IsMacOS: OperatingSystem.IsMacOS(),
			GetVariable: static name => Environment.GetEnvironmentVariable(name),
			FileExists: static path => File.Exists(path)
		);

	// A host started from a terminal has the environment of that shell already, and a host on a platform without login shells has none to read.
	internal bool IsNeeded => IsUnixLike && GetVariable("TERM") is null;
}
