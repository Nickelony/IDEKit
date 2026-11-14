using Nickelony.Toolkit.NativeIcons.Host;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Covers the folders that the environment variables of the XDG specification name, and the defaults for the variables that are unset.</summary>
[TestClass]
public sealed class XdgRootsTests
{
	[TestMethod]
	public void FromEnvironment_TheVariablesOfTheSpecification_AreRead()
	{
		string home = Path.GetFullPath("home");
		string data = Path.GetFullPath("data");
		string config = Path.GetFullPath("config");

		var variables = new Dictionary<string, string>
		{
			["XDG_DATA_HOME"] = data,
			["XDG_CONFIG_HOME"] = config,
			["XDG_DATA_DIRS"] = "/opt/a:relative:/opt/b",
		};

		XdgRoots roots = XdgRoots.FromEnvironment(name => variables.GetValueOrDefault(name), home);

		Assert.AreEqual(data, roots.DataHome);
		Assert.AreEqual(config, roots.ConfigHome);
		Assert.AreSequenceEqual(new[] { "/opt/a", "/opt/b" }, roots.DataDirectories.ToArray());
		Assert.AreEqual(Path.Combine(home, ".icons"), roots.IconFolders[0]);
		Assert.AreEqual(Path.Combine(data, "icons"), roots.IconFolders[1]);
		Assert.AreEqual(roots.PixmapsFolder, roots.IconFolders[^1]);
		Assert.AreEqual(Path.Combine(data, "mime"), roots.MimeFolders[0]);
		Assert.AreEqual(Path.Combine("/opt/b", "mime"), roots.MimeFolders[^1]);
	}

	[TestMethod]
	public void FromEnvironment_NoVariables_UsesTheDefaultsOfTheSpecification()
	{
		string home = Path.GetFullPath("home");

		XdgRoots roots = XdgRoots.FromEnvironment(_ => null, home);

		Assert.AreEqual(Path.Combine(home, ".local", "share"), roots.DataHome);
		Assert.AreEqual(Path.Combine(home, ".config"), roots.ConfigHome);
		Assert.AreSequenceEqual(new[] { "/usr/local/share", "/usr/share" }, roots.DataDirectories.ToArray());
	}

	[TestMethod]
	public void FromEnvironment_RelativeFolders_AreIgnored()
	{
		string home = Path.GetFullPath("home");
		var variables = new Dictionary<string, string> { ["XDG_DATA_HOME"] = "relative", ["XDG_DATA_DIRS"] = "also/relative" };

		XdgRoots roots = XdgRoots.FromEnvironment(name => variables.GetValueOrDefault(name), home);

		Assert.AreEqual(Path.Combine(home, ".local", "share"), roots.DataHome);
		Assert.AreSequenceEqual(new[] { "/usr/local/share", "/usr/share" }, roots.DataDirectories.ToArray());
	}
}
