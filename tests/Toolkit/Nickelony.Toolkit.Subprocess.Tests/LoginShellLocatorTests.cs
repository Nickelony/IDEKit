namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>Verifies the choice of the shell whose environment a read asks for.</summary>
[TestClass]
public sealed class LoginShellLocatorTests
{
	private static Func<string, bool> Existing(params string[] paths) => path => paths.Contains(path);

	[TestMethod]
	public void Resolve_OfANamedShellThatExists_TakesIt() =>
		Assert.AreEqual("/usr/local/bin/fish", LoginShellLocator.Resolve("/usr/local/bin/fish", Existing("/usr/local/bin/fish"), isMacOS: true));

	[TestMethod]
	public void Resolve_OfANamedShellThatDoesNotExistOnMacOS_FallsBackToZsh() =>
		Assert.AreEqual("/bin/zsh", LoginShellLocator.Resolve("/gone/shell", Existing(), isMacOS: true));

	[TestMethod]
	public void Resolve_WithoutANameOnMacOS_UsesZsh() => Assert.AreEqual("/bin/zsh", LoginShellLocator.Resolve(null, Existing(), isMacOS: true));

	[TestMethod]
	public void Resolve_WithoutANameOnLinuxWhereBashExists_UsesBash() =>
		Assert.AreEqual("/bin/bash", LoginShellLocator.Resolve(string.Empty, Existing("/bin/bash"), isMacOS: false));

	[TestMethod]
	public void Resolve_WithoutANameOnLinuxWithoutBash_UsesSh() =>
		Assert.AreEqual("/bin/sh", LoginShellLocator.Resolve(null, Existing(), isMacOS: false));
}
