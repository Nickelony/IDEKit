using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Builds the files of a freedesktop installation in a temporary folder: the MIME database,
/// icon themes and desktop settings.
/// </summary>
internal sealed class DesktopTreeTestHost : IDisposable
{
	private readonly TemporaryFolder _directory = new("icons-desktop-");

	/// <summary>The folder that stands for the home folder of the user.</summary>
	internal string Home => Path.Combine(_directory.Path, "home");

	/// <summary>The folder that stands for a system data folder, such as <c>/usr/share</c>.</summary>
	internal string SystemData => Path.Combine(_directory.Path, "usr-share");

	/// <summary>The folders of the specification, with the user data folder below <see cref="Home"/>.</summary>
	internal XdgRoots Roots => new(Home, DataHome, DataDirectories: [SystemData], ConfigHome);

	internal string DataHome => Path.Combine(Home, ".local", "share");

	internal string ConfigHome => Path.Combine(Home, ".config");

	/// <summary>Writes a file below the temporary folder, creating its folder.</summary>
	internal string Write(string path, string content)
	{
		string full = Path.Combine(_directory.Path, path);

		Directory.CreateDirectory(Path.GetDirectoryName(full)!);
		File.WriteAllText(full, content);

		return full;
	}

	/// <summary>Writes a file of bytes below the temporary folder, creating its folder.</summary>
	internal string WriteBytes(string path, byte[] content)
	{
		string full = Path.Combine(_directory.Path, path);

		Directory.CreateDirectory(Path.GetDirectoryName(full)!);
		File.WriteAllBytes(full, content);

		return full;
	}

	/// <summary>Writes an <c>index.theme</c> below a data folder.</summary>
	/// <param name="dataFolder">The data folder that holds <c>icons</c>.</param>
	/// <param name="theme">The theme name.</param>
	/// <param name="inherits">The inherited themes, comma separated.</param>
	/// <param name="directories">
	/// The size folders as <c>path|type|size</c>, with the minimum and maximum of a scalable folder
	/// as <c>path|Scalable|size|min|max</c>.
	/// </param>
	internal void WriteTheme(string dataFolder, string theme, string inherits, params string[] directories)
	{
		List<string> lines =
		[
			"[Icon Theme]",
			$"Name={theme}",
			$"Inherits={inherits}",
			$"Directories={string.Join(',', directories.Select(entry => entry.Split('|')[0]))}",
			string.Empty,
		];

		foreach (string entry in directories)
		{
			string[] parts = entry.Split('|');

			lines.Add($"[{parts[0]}]");
			lines.Add($"Size={parts[2]}");
			lines.Add($"Type={parts[1]}");

			if (parts.Length > 4)
			{
				lines.Add($"MinSize={parts[3]}");
				lines.Add($"MaxSize={parts[4]}");
			}

			lines.Add(string.Empty);
		}

		Write(Path.Combine(path1: dataFolder, path2: "icons", path3: theme, path4: "index.theme"), string.Join('\n', lines));
	}

	public void Dispose() => _directory.Dispose();
}
