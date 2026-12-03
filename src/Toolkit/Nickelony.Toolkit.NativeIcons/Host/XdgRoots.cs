namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// The folders of the XDG base directory specification that the icon lookup and the installer read and write.
/// </summary>
/// <param name="Home">The home folder of the user.</param>
/// <param name="DataHome">The user data folder, <c>$XDG_DATA_HOME</c>.</param>
/// <param name="DataDirectories">The system data folders, <c>$XDG_DATA_DIRS</c>, most important first.</param>
/// <param name="ConfigHome">The user configuration folder, <c>$XDG_CONFIG_HOME</c>.</param>
/// <param name="PixmapsFolder">The flat folder of loose icons that the lookup tries last.</param>
internal sealed record XdgRoots(
	string Home,
	string DataHome,
	IReadOnlyList<string> DataDirectories,
	string ConfigHome,
	string PixmapsFolder = "/usr/share/pixmaps"
)
{
	/// <summary>
	/// The folders that hold icon themes, most important first, ending with the flat folder of loose pixmaps.
	/// </summary>
	internal IReadOnlyList<string> IconFolders =>
		[
			Path.Combine(Home, ".icons"),
			Path.Combine(DataHome, "icons"),
			.. DataDirectories.Select(directory => Path.Combine(directory, "icons")),
			PixmapsFolder,
		];

	/// <summary>The folders that hold the shared MIME database, most important first.</summary>
	internal IReadOnlyList<string> MimeFolders =>
		[Path.Combine(DataHome, "mime"), .. DataDirectories.Select(directory => Path.Combine(directory, "mime"))];

	/// <summary>
	/// Reads the folders from the environment variables of the specification, with the defaults it names.
	/// </summary>
	/// <param name="getVariable">Reads an environment variable.</param>
	/// <param name="home">The home folder of the user.</param>
	internal static XdgRoots FromEnvironment(Func<string, string?> getVariable, string home)
	{
		string dataHome = Absolute(getVariable("XDG_DATA_HOME")) ?? Path.Combine(home, ".local", "share");
		string configHome = Absolute(getVariable("XDG_CONFIG_HOME")) ?? Path.Combine(home, ".config");

		string[] dataDirectories = getVariable("XDG_DATA_DIRS") is { Length: > 0 } configured
			? [.. configured.Split(':', StringSplitOptions.RemoveEmptyEntries).Where(Path.IsPathRooted)]
			: ["/usr/local/share", "/usr/share"];

		return new XdgRoots(
			home,
			dataHome,
			DataDirectories: dataDirectories.Length == 0 ? ["/usr/local/share", "/usr/share"] : dataDirectories,
			configHome
		);
	}

	private static string? Absolute(string? path) => path is { Length: > 0 } && Path.IsPathRooted(path) ? path : null;
}
